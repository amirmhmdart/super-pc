using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace SuperPC.Core
{
    public enum StartupKind { RegistryRun, Folder }

    public sealed class StartupLocation
    {
        public string Id;
        public bool Machine;
        public StartupKind Kind;
        public string Key;          // registry Run key (relative to hive)
        public string Folder;       // startup folder
        public string ApprovedKey;  // ...\Explorer\StartupApproved\<Run|Run32|StartupFolder>
        public RegistryKey Hive => Machine ? Registry.LocalMachine : Registry.CurrentUser;
    }

    public sealed class StartupItem
    {
        public StartupLocation Location;
        public string Name;
        public string Command;
        public string Target;
        public bool Enabled;
        public bool TargetExists;
        public bool Signed;
        public string Company = "";
        public string Display => string.IsNullOrEmpty(Name) ? "?" : (Location.Kind == StartupKind.Folder ? Path.GetFileNameWithoutExtension(Name) : Name);
    }

    /// <summary>Startup apps the way Task Manager sees them: Run keys + Startup folders, switched on/off through the
    /// StartupApproved keys (so Windows and Task Manager agree with Super PC, and nothing is deleted).</summary>
    public static class Startup
    {
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        public static readonly StartupLocation[] Locations =
        {
            new StartupLocation { Id = "hkcu-run", Machine = false, Kind = StartupKind.RegistryRun, Key = @"Software\Microsoft\Windows\CurrentVersion\Run", ApprovedKey = Approved + "Run" },
            new StartupLocation { Id = "hklm-run", Machine = true, Kind = StartupKind.RegistryRun, Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", ApprovedKey = Approved + "Run" },
            new StartupLocation { Id = "hklm-run32", Machine = true, Kind = StartupKind.RegistryRun, Key = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", ApprovedKey = Approved + "Run32" },
            new StartupLocation { Id = "hkcu-folder", Machine = false, Kind = StartupKind.Folder, Folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup), ApprovedKey = Approved + "StartupFolder" },
            new StartupLocation { Id = "hklm-folder", Machine = true, Kind = StartupKind.Folder, Folder = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), ApprovedKey = Approved + "StartupFolder" },
        };

        public static List<StartupItem> Scan()
        {
            var list = new List<StartupItem>();
            foreach (var loc in Locations)
            {
                try
                {
                    if (loc.Kind == StartupKind.RegistryRun)
                    {
                        using var k = loc.Hive.OpenSubKey(loc.Key);
                        if (k == null) continue;
                        foreach (var n in k.GetValueNames())
                        {
                            if (string.IsNullOrEmpty(n)) continue;
                            var cmd = k.GetValue(n) as string ?? "";
                            list.Add(Make(loc, n, cmd, ExeFromCommand(cmd)));
                        }
                    }
                    else if (Directory.Exists(loc.Folder))
                    {
                        foreach (var f in Directory.GetFiles(loc.Folder))
                        {
                            var name = Path.GetFileName(f);
                            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                            var target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget(f) : f;
                            list.Add(Make(loc, name, f, string.IsNullOrEmpty(target) ? f : target));
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        static StartupItem Make(StartupLocation loc, string name, string cmd, string target)
        {
            var it = new StartupItem { Location = loc, Name = name, Command = cmd, Target = target, Enabled = IsApproved(loc, name) };
            it.TargetExists = !string.IsNullOrEmpty(target) && File.Exists(target);
            if (it.TargetExists)
            {
                try { it.Company = System.Diagnostics.FileVersionInfo.GetVersionInfo(target).CompanyName ?? ""; } catch { }
                it.Signed = Native.IsSigned(target);
            }
            return it;
        }

        public static bool IsApproved(StartupLocation loc, string name)
        {
            try
            {
                using var k = loc.Hive.OpenSubKey(loc.ApprovedKey);
                if (k?.GetValue(name) is byte[] b && b.Length > 0) return (b[0] & 1) == 0; // 02/06 = on, 03/07 = off
            }
            catch { }
            return true;
        }

        /// <summary>Writes the StartupApproved flag. HKLM entries must run in the elevated helper.</summary>
        public static void SetApproved(StartupLocation loc, string name, bool on)
        {
            using var k = loc.Hive.CreateSubKey(loc.ApprovedKey);
            var b = new byte[12];
            b[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(b, 4);
            k.SetValue(name, b, RegistryValueKind.Binary);
        }

        /// <summary>Pulls the program path out of a command line like "C:\x\a.exe" --flag or C:\x\a.exe /flag, expanding %vars%.</summary>
        public static string ExeFromCommand(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return "";
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            string p;
            if (cmd.StartsWith("\""))
            {
                int e = cmd.IndexOf('"', 1);
                p = e > 1 ? cmd.Substring(1, e - 1) : cmd.Trim('"');
            }
            else
            {
                int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                p = i > 0 ? cmd.Substring(0, i + 4) : cmd.Split(' ')[0];
            }
            if (!Path.IsPathRooted(p))
            {
                var sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), p);
                if (File.Exists(sys)) return sys;
                var win = Path.Combine(Fs.Windows, p);
                if (File.Exists(win)) return win;
            }
            return p;
        }

        public static string ShortcutTarget(string lnk)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(t);
                dynamic sc = shell.CreateShortcut(lnk);
                string target = sc.TargetPath;
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
                return target ?? "";
            }
            catch { return ""; }
        }
    }
}
