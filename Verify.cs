using System;
using System.IO;
using System.Linq;

internal static class Verify
{
    private static void Assert(bool test, string label)
    {
        if (!test) throw new Exception(label);
        Console.WriteLine("PASS  " + label);
    }
    private static bool Refused(Action op)
    {
        try { op(); return false; }
        catch (IOException) { return true; }
    }
    public static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetType().Name + " " + ex.Message);
            return 1;
        }
    }
    private static void Run(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Specify a clean supported game root.");
        var source = Setup.Inspect(args[0]);
        Assert(source.Profile != null && !source.Patched, "supported original, read only");
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-" + Guid.NewGuid().ToString("N"));
        string library = Path.Combine(root, "Steam Library 测试");
        string game = Path.Combine(library, @"steamapps\common\ARK Survival Ascended");
        string exe = Path.Combine(game, Setup.Relative);
        Directory.CreateDirectory(Path.GetDirectoryName(exe));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "steamapps"));
            File.WriteAllText(Path.Combine(root, @"steamapps\libraryfolders.vdf"),
                "\"path\" \"" + library.Replace("\\", "\\\\") + "\"");
            File.WriteAllText(Path.Combine(library, @"steamapps\appmanifest_2399830.acf"),
                "\"appid\" \"2399830\"\r\n\"installdir\" \"ARK Survival Ascended\"");
            File.Copy(source.Path, exe);
            File.SetAttributes(exe, FileAttributes.Normal);
            Assert(SteamLocator.Find(root).Single() == game, "automatic discovery, Unicode and spaces");
            var clean = Setup.Inspect(game);
            Assert(clean.Hash == source.Hash, "copy hash");
            File.SetAttributes(exe, FileAttributes.ReadOnly);
            try { Assert(Refused(() => Setup.Change(clean, true)), "read-only file refused"); }
            finally { File.SetAttributes(exe, FileAttributes.Normal); }
            using (var held = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert(Refused(() => Setup.Change(clean, true)), "locked file refused");
            }
            Assert(Setup.Inspect(game).Hash == clean.Hash, "locked original preserved");
            var patched = Setup.Change(clean, true);
            Assert(patched.Patched && patched.Profile == clean.Profile, "install verified");
            Assert(Setup.Change(patched, true).Hash == patched.Hash, "reinstall no-op");
            Assert(Refused(() => Setup.Change(clean, true)), "stale inspection rejected");
            var restored = Setup.Change(patched, false);
            Assert(restored.Hash == clean.Hash, "restore original SHA-256");
            Assert(Setup.Change(restored, false).Hash == clean.Hash, "repeat restore no-op");
            using (var left = File.OpenRead(source.Path))
            using (var right = File.OpenRead(exe))
            {
                var a = new byte[65536]; var b = new byte[a.Length];
                int n;
                while ((n = left.Read(a, 0, a.Length)) > 0)
                    if (n != right.Read(b, 0, b.Length) || !a.SequenceEqual(b)) throw new Exception("byte mismatch");
                Assert(right.Position == right.Length, "byte-for-byte match");
            }
            File.AppendAllText(exe, "test");
            var unknown = Setup.Inspect(exe);
            Assert(unknown.Profile == null && Refused(() => Setup.Change(unknown, true)), "unknown build refused");
            Assert(Setup.Inspect(exe).Hash == unknown.Hash, "unknown file unchanged");
            Assert(Directory.GetFiles(Path.GetDirectoryName(exe)).Length == 1, "no leftover temporary copies");
            Assert(Setup.Inspect(args[0]).Hash == source.Hash, "input game unchanged");
        }
        finally
        {
            // Only the fresh, isolated test tree, never the input directory.
            Directory.Delete(root, true);
        }
    }
}
