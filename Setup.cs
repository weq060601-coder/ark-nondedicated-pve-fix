using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Security.Cryptography;
using System.Reflection;

[assembly: AssemblyTitle("ARK Non-Dedicated PvE Fix")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

internal static class Setup
{
    internal const string Relative = @"ShooterGame\Binaries\Win64\ArkAscended.exe";
    internal const string Version = "v1.0.0";
    internal sealed class Build
    {
        internal readonly string Name, Original, Fixed;
        internal readonly long Position;
        internal Build(string name, long formatStart, string original, string patched)
        {
            Name = name;
            Position = formatStart + 206 - Before.Length;
            Original = original;
            Fixed = patched;
        }
    }

    // Add one URL separator using existing padding. No code sections are changed.
    private static readonly byte[] Before = Encoding.Unicode.GetBytes("%s%s -listenserver\0\0");
    private static readonly byte[] After = Encoding.Unicode.GetBytes("%s%s? -listenserver\0");
    private static readonly Build[] Known = {
        new Build("Steam Build 27411781", 207981920,
            "EC0DE3A6BB534E0858B07F09ABBF1057CA0F0EF620813B0F701EC4744EC013E3",
            "8EE1A406F35A975BE898ACF0A1AFD8FE91F100B5F418C53FD6D7787F2702B2A2"),
        new Build("Steam Build 27347080", 207898000,
            "A3807E630E8A660480B53F3093E70AF4F99365981277F9D2D02754207E73E0E3",
            "9C8A5049C5C73768E472538CD66FB7B938A16FC6B3B9EE2F0CB3DC936FFACDD8"),
        new Build("Steam Build 26821536", 0xC3E0D30,
            "7A243932DD636765E95A1DE870433903ACE5BB9B6CDD02D76A0444E4C4CBF3D0",
            "C51FF02CA6D797A1CE941EEF7285C76A98D607AC1648030C455A71F28A767B87")
    };

    internal sealed class Result
    {
        internal string Path, Hash;
        internal Build Profile;
        internal bool Patched { get { return Profile != null && Hash == Profile.Fixed; } }
        internal string Status { get { return Profile == null ? "未支持此版本，禁止写入" :
            Profile.Name + (Patched ? "   ·   已修复" : "   ·   可安装"); } }
    }

    internal static string Fs(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path.Substring(2) : @"\\?\" + path;
    }

    internal static string Resolve(string input)
    {
        if (String.IsNullOrWhiteSpace(input)) throw new IOException("请选择游戏目录或 ArkAscended.exe。");
        var path = Path.GetFullPath(input.Trim().Trim('"'));
        if (Directory.Exists(Fs(path))) path = Path.Combine(path, Relative);
        if (!path.EndsWith(@"\" + Relative, StringComparison.OrdinalIgnoreCase) || !File.Exists(Fs(path)))
            throw new IOException("请选择游戏根目录，或 ShooterGame 下的 ArkAscended.exe。");
        if ((File.GetAttributes(Fs(path)) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("不处理重定向的程序文件。");
        return path;
    }

    private static string Hash(Stream stream)
    {
        stream.Position = 0;
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    internal static Result Inspect(string input)
    {
        string path = Resolve(input);
        using (var stream = File.OpenRead(Fs(path)))
        {
            string hash = Hash(stream);
            var profile = Known.FirstOrDefault(b => b.Original == hash || b.Fixed == hash);
            if (profile != null)
                CheckText(stream, profile.Position, hash == profile.Fixed ? After : Before);
            return new Result { Path = path, Hash = hash, Profile = profile };
        }
    }

    private static void CheckText(Stream stream, long position, byte[] expected)
    {
        stream.Position = position;
        var bytes = new byte[expected.Length];
        if (stream.Read(bytes, 0, bytes.Length) != bytes.Length || !bytes.SequenceEqual(expected))
            throw new IOException("启动参数与兼容记录不符，已停止。");
    }

    private static void RequireClosed()
    {
        foreach (string name in new[] { "ArkAscended", "ArkAscended_BE" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length != 0) throw new IOException("请完全退出方舟，再安装或还原。");
        }
    }

    internal static Result Change(Result known, bool install)
    {
        if (known == null || known.Profile == null) throw new IOException("游戏版本未验证，已停止。");
        RequireClosed();
        string original = Fs(Resolve(known.Path));
        if ((File.GetAttributes(original) & FileAttributes.ReadOnly) != 0)
            throw new IOException("游戏文件是只读的，已停止。");
        var profile = known.Profile;
        var expected = install ? profile.Fixed : profile.Original;
        string temp = original + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string recovery = temp + ".original";
        bool created = false;
        try
        {
            using (var source = File.OpenRead(original))
            {
                if (Hash(source) != known.Hash) throw new IOException("检查后游戏文件发生了变化，请重新检测。");
                if (known.Hash == expected) return known;
                CheckText(source, profile.Position, install ? Before : After);
                using (var stage = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    created = true;
                    source.Position = 0;
                    source.CopyTo(stage);
                    stage.Position = profile.Position;
                    var replacement = install ? After : Before;
                    stage.Write(replacement, 0, replacement.Length);
                    stage.Flush(true);
                    if (Hash(stage) != expected) throw new IOException("候选文件校验失败，原文件未改动。");
                }
                RequireClosed();
            }
            File.Replace(temp, original, recovery);
            created = false;
            Result result;
            try
            {
                result = Inspect(known.Path);
                if (result.Hash != expected) throw new IOException("替换后校验失败。");
            }
            catch (Exception problem)
            {
                try { File.Replace(recovery, original, null); }
                catch (Exception failure)
                {
                    throw new IOException("还原未完成，请先用 Steam 验证游戏文件。原始副本保留在 " +
                                          recovery + "。 " + failure.Message, problem);
                }
                throw new IOException("最终校验失败，已撤销。", problem);
            }
            try { File.Delete(recovery); }
            catch (IOException) { /* A locked temporary backup can safely remain. */ }
            catch (UnauthorizedAccessException) { }
            return result;
        }
        finally
        {
            if (created && File.Exists(temp)) File.Delete(temp);
        }
    }
}
