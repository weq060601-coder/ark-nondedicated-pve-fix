using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;

internal sealed class Window : Form
{
    private static readonly Color Ink = Color.FromArgb(23, 41, 62);
    private static readonly Color Muted = Color.FromArgb(66, 86, 110);
    private static readonly Color Green = Color.FromArgb(5, 117, 106);
    private readonly ComboBox games = new ComboBox();
    private readonly Label status, digest;
    private readonly Button pick, check, change;
    private Setup.Result current;
    private bool busy;

    private Label Caption(string text, int left, int top, int width, int height, float size, Color color, bool bold)
    {
        var label = new Label { Text = text, Left = left, Top = top, Width = width, Height = height,
            ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
            Font = new Font("Microsoft YaHei UI", size * 1.4f, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel) };
        Controls.Add(label);
        return label;
    }

    private Button ActionButton(string label, int left, int top, int width, int height, bool primary)
    {
        var button = new Button { Text = label, Left = left, Top = top, Width = width, Height = height,
            ForeColor = primary ? Color.White : Ink, BackColor = primary ? Green : Color.FromArgb(231, 240, 246),
            FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        Controls.Add(button);
        return button;
    }

    internal Window(string target)
    {
        Text = "方舟 · 非专用主机 PvE 抓取修复";
        Font = new Font("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(672, 421);
        BackColor = Color.White;
        Caption("非专用主机  /  PvE 抓取修复", 24, 15, 468, 42, 17, Ink, true);
        Caption("正式版   " + Setup.Version, 480, 20, 180, 32, 9, Green, true);
        Caption("仅限 Steam Windows 房主使用。请先退出游戏并暂停游戏更新。", 25, 58, 626, 28, 10, Muted, false);
        Caption("游戏目录或 ArkAscended.exe", 25, 101, 555, 24, 10, Ink, true);
        games.SetBounds(27, 132, 513, 32);
        games.DropDownWidth = 790;
        Controls.Add(games);
        pick = ActionButton("浏览…", 550, 128, 94, 34, false);
        status = Caption("等待检测", 25, 173, 620, 35, 12, Green, true);
        digest = Caption("", 25, 209, 630, 26, 9, Muted, false);
        digest.Font = new Font("Consolas", 13, FontStyle.Regular, GraphicsUnit.Pixel);
        Caption("请先开启 PvE 和飞行生物抓取。工具只修正主机启动参数，不改存档或 Mod。"
              + "\r\n修改会影响原程序的数字签名。使用受保护的联机模式前请先还原。"
              + "\r\n作者在私人非专用房间实测抓取已恢复。原版物种和负重限制仍然适用。",
              25, 243, 625, 95, 10, Muted, false);
        check = ActionButton("重新检测", 27, 350, 132, 44, false);
        change = ActionButton("安装修复", 456, 350, 188, 44, true);
        change.Enabled = false;
        games.TextChanged += delegate {
            current = null;
            change.Enabled = false;
            digest.Text = "";
            status.Text = "选好路径后请点「重新检测」";
        };
        games.SelectionChangeCommitted += delegate { BeginInvoke(new Action(() => Run(null))); };
        pick.Click += delegate {
            using (var dlg = new OpenFileDialog { Title = "选择游戏主程序", Filter = "方舟主程序|ArkAscended.exe" })
                if (dlg.ShowDialog(this) == DialogResult.OK) { games.Text = dlg.FileName; Run(null); }
        };
        check.Click += delegate { Run(null); };
        change.Click += delegate {
            if (current == null || current.Profile == null || busy) return;
            bool install = !current.Patched;
            string prompt = install ? "将替换游戏主程序，修改后原数字签名将无法正常验证。仅用于私人非专用房间，请不要在受保护的联机模式下使用。"
                                    : "将把当前已识别的修补版还原为对应原版。";
            if (MessageBox.Show(this, prompt + "\r\n\r\n" + current.Path + "\r\n\r\n确认继续？", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                Run(install);
        };
        FormClosing += delegate(object sender, FormClosingEventArgs args) { if (busy) args.Cancel = true; };
        using (var g = CreateGraphics())
        {
            float scale = Math.Max(1f, Math.Min(g.DpiX / 96f, Screen.FromControl(this).WorkingArea.Height / 500f));
            if (scale > 1.05f)
            {
                Scale(new SizeF(scale, scale));
                foreach (Control item in Controls)
                {
                    var f = item.Font;
                    item.Font = new Font(f.FontFamily, f.Size * scale, f.Style, GraphicsUnit.Pixel);
                }
            }
        }
        Shown += delegate {
            if (!String.IsNullOrWhiteSpace(target)) { games.Text = target; Run(null); return; }
            try { foreach (var game in SteamLocator.Find(null)) games.Items.Add(game); }
            catch (Exception ex) { status.Text = "自动检测失败，请浏览选择。"; digest.Text = ex.Message; return; }
            if (games.Items.Count == 1) { games.SelectedIndex = 0; Run(null); }
            else status.Text = games.Items.Count == 0 ? "请点「浏览」选择 ArkAscended.exe" : "检测到多份游戏，请从列表选择";
        };
    }

    private async void Run(bool? install)
    {
        if (busy) return;
        var selected = current;
        var target = games.Text;
        busy = true;
        change.Enabled = games.Enabled = pick.Enabled = check.Enabled = false;
        status.ForeColor = Muted;
        status.Text = install.HasValue ? "正在处理并校验，请勿启动游戏…" : "正在检查文件版本…";
        digest.Text = "";
        try
        {
            current = await Task.Run(() => install.HasValue ? Setup.Change(selected, install.Value) : Setup.Inspect(target));
            bool ok = current.Profile != null;
            status.ForeColor = ok ? Green : Color.Firebrick;
            status.Text = (install.HasValue ? "校验通过   ·   " : "") + current.Status;
            digest.Text = "SHA-256  " + current.Hash;
            change.Text = !ok ? "暂不支持" : current.Patched ? "还原原版" : "安装修复";
            change.Enabled = ok;
        }
        catch (Exception ex)
        {
            current = null;
            status.ForeColor = Color.Firebrick;
            status.Text = "操作未完成，请检查游戏目录和文件状态";
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { busy = false; games.Enabled = pick.Enabled = check.Enabled = true; }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        // The only command line operation is read-only. Never patch on launch.
        if (args.Length == 2 && args[0] == "--check")
        {
            try { return Setup.Inspect(args[1]).Profile == null ? 2 : 0; }
            catch { return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Window(args.Length == 1 ? args[0] : null));
        return 0;
    }
}
