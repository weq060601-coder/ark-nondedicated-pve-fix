using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

internal static class SteamLocator
{
    private static string Reg(RegistryHive hive, RegistryView view, string name)
    {
        using (var root = RegistryKey.OpenBaseKey(hive, view))
        using (var key = root.OpenSubKey(@"Software\Valve\Steam"))
            return key == null ? null : key.GetValue(name) as string;
    }
    internal static IEnumerable<string> Find(string overrideRoot)
    {
        string[] roots = overrideRoot != null ? new[] { overrideRoot } : new[] {
            Reg(RegistryHive.CurrentUser, RegistryView.Default, "SteamPath"),
            Reg(RegistryHive.LocalMachine, RegistryView.Registry32, "InstallPath"),
            Reg(RegistryHive.LocalMachine, RegistryView.Registry64, "InstallPath"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
        };
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots.Where(x => !String.IsNullOrWhiteSpace(x) && Directory.Exists(Setup.Fs(x))))
        {
            libraries.Add(Path.GetFullPath(root));
            string path = Path.Combine(root, @"steamapps\libraryfolders.vdf");
            if (!File.Exists(Setup.Fs(path))) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(Setup.Fs(path)), @"(?m)^\s*""path""[\t ]+""([^""\r\n]+)"""))
            {
                string lib = m.Groups[1].Value.Replace(@"\\", @"\");
                if (Path.IsPathRooted(lib) && Directory.Exists(Setup.Fs(lib))) libraries.Add(Path.GetFullPath(lib));
            }
        }
        var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string lib in libraries)
        {
            string manifest = Path.Combine(lib, @"steamapps\appmanifest_2399830.acf");
            if (!File.Exists(Setup.Fs(manifest))) continue;
            string text = File.ReadAllText(Setup.Fs(manifest));
            if (!Regex.IsMatch(text, @"(?m)^\s*""appid""[\t ]+""2399830""")) continue;
            var m = Regex.Match(text, @"(?m)^\s*""installdir""[\t ]+""([^""\r\n]+)""");
            if (!m.Success) continue;
            string name = m.Groups[1].Value;
            if (name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
            string game = Path.GetFullPath(Path.Combine(lib, @"steamapps\common", name));
            if (File.Exists(Setup.Fs(Path.Combine(game, @"ShooterGame\Binaries\Win64\ArkAscended.exe")))) games.Add(game);
        }
        return games;
    }
}
