using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SuperPC.Core
{
    /// <summary>
    /// Admin work runs in a second copy of SuperPC.exe started through Windows' own UAC prompt.
    /// The request travels on the command line (which nothing can change after launch), and the elevated copy
    /// only runs a fixed list of tasks and re-checks every path and key itself. It never runs a command string it was given.
    /// </summary>
    public static class Elevated
    {
        public const string Flag = "--elevated";

        public static string LogPath => Path.Combine(Prefs.Dir, "elevated.log");

        /// <summary>Asks for admin rights and runs the task. Returns the exit code, or -2 if the user said no.</summary>
        public static Task<int> RunAsync(string task, params string[] args)
        {
            return Task.Run(() =>
            {
                var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n", args ?? new string[0])));
                var exe = Process.GetCurrentProcess().MainModule.FileName;
                try
                {
                    var psi = new ProcessStartInfo(exe, $"{Flag} {task} {payload}") { UseShellExecute = true, Verb = Sys.IsAdmin ? "open" : "runas", WindowStyle = ProcessWindowStyle.Hidden };
                    using var p = Process.Start(psi);
                    p.WaitForExit();
                    return p.ExitCode;
                }
                catch (System.ComponentModel.Win32Exception) { return -2; } // UAC cancelled
                catch { return -1; }
            });
        }

        /// <summary>Splits long path lists so each command line stays well under Windows' 32K limit.</summary>
        public static async Task<int> RunBatchedAsync(string task, IList<string> items)
        {
            int worst = 0; var batch = new List<string>(); int len = 0;
            foreach (var i in items)
            {
                if (len + i.Length > 20000 && batch.Count > 0) { var r = await RunAsync(task, batch.ToArray()); if (r == -2) return r; worst = Math.Max(worst, r); batch.Clear(); len = 0; }
                batch.Add(i); len += i.Length + 4;
            }
            if (batch.Count > 0) { var r = await RunAsync(task, batch.ToArray()); if (r == -2) return r; worst = Math.Max(worst, r); }
            return worst;
        }

        // ================= elevated side =================

        static void Log(string s)
        {
            try { Directory.CreateDirectory(Prefs.Dir); File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {s}\r\n"); } catch { }
        }

        public static int Main(string[] argv)
        {
            if (argv.Length < 2) return 64;
            string task = argv[1];
            string[] args = new string[0];
            if (argv.Length >= 3)
            {
                try { args = Encoding.UTF8.GetString(Convert.FromBase64String(argv[2])).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); }
                catch { return 64; }
            }
            Log($"task {task} ({args.Length} args)");
            try
            {
                switch (task)
                {
                    case "clean-system": return CleanSystem(args);
                    case "recycle": return RecycleChecked(args);
                    case "reg-delete": return RegDelete(args);
                    case "run-value": return RunValueDelete(args);
                    case "startup-approve": return StartupApprove(args);
                    case "tweak": return Tweak(args);
                    case "tweaks-on": foreach (var id in args) PrivacyTweaks.All.FirstOrDefault(x => x.Id == id && x.Machine)?.Apply(); return 0;
                    case "maint": return Maint(args);
                    case "sec": return Sec(args);
                    case "dns": return args.Length == 1 ? Models.Dns.Apply(args[0]) : 64;
                    case "service": return Models.Services.Apply(args);
                    case "task-toggle": return Models.SchedTasks.Apply(args);
                    case "boot-time": return Models.Proof.PackBootTimes();
                    case "reg-import": return RegImport(args);
                    default: Log("unknown task"); return 64;
                }
            }
            catch (Exception e) { Log("error: " + e.Message); return 1; }
        }

        // ---- system junk ----
        /// <summary>Recent crash dumps stay: they're the evidence when something is wrong with the PC.</summary>
        public const int DumpKeepDays = 14;
        public static IEnumerable<(string id, string dir, int minAgeDays)> SystemJunkDirs()
        {
            var w = Fs.Windows;
            yield return ("wintemp", Path.Combine(w, "Temp"), 1);
            yield return ("wu", Path.Combine(w, @"SoftwareDistribution\Download"), 0);
            yield return ("do", Path.Combine(w, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"), 0);
            yield return ("wer", Path.Combine(Fs.ProgramData, @"Microsoft\Windows\WER\ReportArchive"), 0);
            yield return ("wer", Path.Combine(Fs.ProgramData, @"Microsoft\Windows\WER\ReportQueue"), 0);
            yield return ("dumps", Path.Combine(w, "Minidump"), DumpKeepDays);
            yield return ("dumps", Path.Combine(w, "LiveKernelReports"), DumpKeepDays);
            yield return ("logs", Path.Combine(w, @"Logs\CBS"), 3);
            yield return ("logs", Path.Combine(w, @"Panther"), 30);
        }

        static int CleanSystem(string[] ids)
        {
            var want = new HashSet<string>(ids);
            bool wu = want.Contains("wu");
            if (wu) Sys.Run(Sys.SystemTool("net.exe"), "stop wuauserv", 60000);
            long left = 0;
            foreach (var (id, dir, age) in SystemJunkDirs())
            {
                if (!want.Contains(id) || !Directory.Exists(dir)) continue;
                var cutoff = DateTime.Now.AddDays(-age);
                foreach (var e in Fs.Children(dir))
                {
                    if (age > 0 && e.Modified > cutoff) continue;
                    if (id == "logs" && !e.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) && !e.Name.EndsWith(".cab", StringComparison.OrdinalIgnoreCase)) continue;
                    left += Fs.DeleteTree(e.Path);
                }
            }
            if (want.Contains("dumps"))
            {
                var mem = Path.Combine(Fs.Windows, "MEMORY.DMP");
                if (File.Exists(mem) && File.GetLastWriteTime(mem) < DateTime.Now.AddDays(-DumpKeepDays)) left += Fs.DeleteTree(mem);
            }
            if (wu) Sys.Run(Sys.SystemTool("net.exe"), "start wuauserv", 60000);
            Log($"clean-system done, {left} bytes left behind");
            return 0;
        }

        // ---- recycle (leftovers in protected places) ----
        static readonly string[] Deny =
        {
            Fs.Windows, Path.Combine(Fs.ProgramFiles, "WindowsApps"), Path.Combine(Fs.ProgramFiles, "Common Files"),
            Path.Combine(Fs.ProgramFilesX86 ?? "", "Common Files"), Path.Combine(Fs.ProgramData, "Microsoft"),
            Path.Combine(Fs.ProgramFiles, "Windows Defender"), Path.Combine(Fs.ProgramFiles, "Windows NT"),
            Path.Combine(Fs.ProgramFiles, "Microsoft"), Path.Combine(Fs.ProgramData, "Packages"),
        };

        public static bool AllowedLeftover(string p)
        {
            if (string.IsNullOrWhiteSpace(p) || !Path.IsPathRooted(p) || p.Contains("..")) return false;
            var startup = Path.Combine(Fs.ProgramData, @"Microsoft\Windows\Start Menu\Programs");
            var roots = new[] { Fs.ProgramFiles, Fs.ProgramFilesX86, Fs.ProgramData, startup }.Where(r => !string.IsNullOrEmpty(r));
            if (!roots.Any(r => Fs.IsInside(p, r))) return false;
            // Start-menu shortcuts are fine, the rest of ProgramData\Microsoft is not.
            if (Fs.IsInside(p, startup)) return true;
            if (Deny.Any(d => !string.IsNullOrEmpty(d) && (Fs.Norm(p) == Fs.Norm(d) || Fs.IsInside(p, d)))) return false;
            try { if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return false; } catch { return false; }
            return true;
        }

        static int RecycleChecked(string[] paths)
        {
            var ok = paths.Where(AllowedLeftover).ToList();
            foreach (var p in paths.Except(ok)) Log("refused path: " + p);
            var failed = Fs.Recycle(ok);
            return failed.Count == 0 && ok.Count == paths.Length ? 0 : 3;
        }

        // ---- registry ----
        static readonly string[] RegDeny = { @"software\microsoft", @"software\classes", @"software\policies", @"software\wow6432node\microsoft",
                                             @"software\wow6432node\classes", @"software\wow6432node\policies", @"software\clients", @"software\registeredapplications" };

        public static bool AllowedRegKey(string key)
        {
            // HKLM\SOFTWARE\<Vendor>\<App>[\...] or HKLM\SOFTWARE\<App> with a distinctive name; never Microsoft/Classes/Policies.
            if (string.IsNullOrWhiteSpace(key)) return false;
            var k = key.Trim('\\').ToLowerInvariant();
            if (!k.StartsWith(@"software\")) return false;
            var parts = k.Split('\\');
            if (parts.Length < 2 || parts.Any(string.IsNullOrWhiteSpace)) return false;
            if (parts.Length == 2 && parts[1] == "wow6432node") return false;
            if (RegDeny.Any(d => k == d || k.StartsWith(d + "\\"))) return false;
            return true;
        }

        public static string BackupDir => Path.Combine(Prefs.Dir, "Backups");

        public static void ExportKey(string fullKey)
        {
            try
            {
                Directory.CreateDirectory(BackupDir);
                var file = Path.Combine(BackupDir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 6)}.reg");
                Sys.Run(Sys.SystemTool("reg.exe"), $"export \"{fullKey}\" \"{file}\" /y", 30000);
            }
            catch { }
        }

        static int RegDelete(string[] keys)
        {
            int bad = 0;
            foreach (var key in keys)
            {
                if (!AllowedRegKey(key)) { Log("refused key " + key); bad++; continue; }
                ExportKey(@"HKLM\" + key);
                try { Registry.LocalMachine.DeleteSubKeyTree(key, false); } catch (Exception e) { Log(e.Message); bad++; }
            }
            return bad == 0 ? 0 : 3;
        }

        static int RunValueDelete(string[] args)
        {
            // args: location id, value name
            if (args.Length < 2) return 64;
            var loc = Startup.Locations.FirstOrDefault(l => l.Id == args[0] && l.Machine && l.Kind == StartupKind.RegistryRun);
            if (loc == null) return 64;
            ExportKey(@"HKLM\" + loc.Key);
            using var k = Registry.LocalMachine.OpenSubKey(loc.Key, true);
            if (k == null) return 1;
            k.DeleteValue(args[1], false);
            return 0;
        }

        static int StartupApprove(string[] args)
        {
            // args: location id, name, "1"/"0"
            if (args.Length < 3) return 64;
            var loc = Startup.Locations.FirstOrDefault(l => l.Id == args[0] && l.Machine);
            if (loc == null) return 64;
            Startup.SetApproved(loc, args[1], args[2] == "1");
            return 0;
        }

        static int Tweak(string[] args)
        {
            if (args.Length < 2) return 64;
            var t = PrivacyTweaks.All.FirstOrDefault(x => x.Id == args[0] && x.Machine);
            if (t == null) return 64;
            if (args[1] == "on") t.Apply(); else if (args[1] == "off") t.Revert(args.Length > 2 && args[2] == "1", args.Length > 3 && int.TryParse(args[3], out var v) ? v : 0);
            return 0;
        }

        static int Maint(string[] ids)
        {
            int worst = 0;
            foreach (var id in ids)
            {
                (int code, string output) r = (0, "");
                switch (id)
                {
                    case "dism": r = Sys.Run(Sys.SystemTool("Dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup", 3600000); break;
                    case "sfc": r = Sys.Run(Sys.SystemTool("sfc.exe"), "/scannow", 3600000); break;
                    case "defrag": r = Sys.Run(Sys.SystemTool("defrag.exe"), $"{Sys.SystemDrive.TrimEnd('\\')} /O /U", 3600000); break;
                    case "winsock": r = Sys.Run(Sys.SystemTool("netsh.exe"), "winsock reset", 60000); break;
                    case "chkdsk": r = Sys.Run(Sys.SystemTool("chkdsk.exe"), $"{Sys.SystemDrive.TrimEnd('\\')} /scan", 3600000); break;
                    case "dism-repair": r = Sys.Run(Sys.SystemTool("Dism.exe"), "/Online /Cleanup-Image /RestoreHealth", 3600000); break;
                    case "wu-reset":
                        foreach (var s in new[] { "wuauserv", "bits", "cryptsvc" }) Sys.Run(Sys.SystemTool("net.exe"), "stop " + s, 120000);
                        foreach (var e in Fs.Children(Path.Combine(Fs.Windows, @"SoftwareDistribution\Download"))) Fs.DeleteTree(e.Path);
                        foreach (var s in new[] { "cryptsvc", "bits", "wuauserv" }) r = Sys.Run(Sys.SystemTool("net.exe"), "start " + s, 120000);
                        r.code = 0; break;
                    case "spooler":
                        Sys.Run(Sys.SystemTool("net.exe"), "stop spooler", 120000);
                        foreach (var e in Fs.Children(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"spool\PRINTERS"))) Fs.DeleteTree(e.Path);
                        r = Sys.Run(Sys.SystemTool("net.exe"), "start spooler", 120000); break;
                    case "purge":
                        Native.EnablePrivilege("SeProfileSingleProcessPrivilege");
                        Native.EnablePrivilege("SeIncreaseQuotaPrivilege");
                        int cmd = Native.MemoryEmptyWorkingSets; Native.NtSetSystemInformation(Native.SystemMemoryListInformation, ref cmd, 4);
                        cmd = Native.MemoryPurgeStandbyList; r.code = Native.NtSetSystemInformation(Native.SystemMemoryListInformation, ref cmd, 4) == 0 ? 0 : 1;
                        break;
                    case "restore":
                        r = Sys.Run(Sys.SystemTool(@"WindowsPowerShell\v1.0\powershell.exe"),
                            "-NoProfile -NonInteractive -Command \"Enable-ComputerRestore -Drive '" + Sys.SystemDrive + "' -ErrorAction SilentlyContinue; Checkpoint-Computer -Description 'Super PC' -RestorePointType MODIFY_SETTINGS\"", 300000);
                        break;
                    default: continue;
                }
                Log($"maint {id}: exit {r.code}\r\n{Trim(r.output)}");
                if (r.code != 0) worst = Math.Max(worst, 1);
            }
            return worst;
        }

        static string Trim(string s) { s = (s ?? "").Replace("\0", ""); return s.Length > 3000 ? s.Substring(s.Length - 3000) : s; }

        // ---- security fixes (fixed list; no values come from the caller) ----
        static int Sec(string[] ids)
        {
            int worst = 0;
            foreach (var id in ids)
            {
                (int code, string output) r = (0, "");
                switch (id)
                {
                    case "firewall-on": r = Sys.Run(Sys.SystemTool("netsh.exe"), "advfirewall set allprofiles state on", 60000); break;
                    case "uac-on":
                        using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
                        { k.SetValue("EnableLUA", 1, RegistryValueKind.DWord); k.SetValue("ConsentPromptBehaviorAdmin", 5, RegistryValueKind.DWord); k.SetValue("PromptOnSecureDesktop", 1, RegistryValueKind.DWord); }
                        break;
                    case "pua-on": r = Sys.Run(Sys.SystemTool(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"Set-MpPreference -PUAProtection Enabled\"", 120000); break;
                    case "smb1-off":
                        r = Sys.Run(Sys.SystemTool("Dism.exe"), "/Online /Disable-Feature /FeatureName:SMB1Protocol /NoRestart", 600000);
                        if (r.code == 3010) r.code = 0; // done, restart pending
                        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", true)) k?.SetValue("SMB1", 0, RegistryValueKind.DWord);
                        break;
                    case "rdp-off":
                        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server", true)) k?.SetValue("fDenyTSConnections", 1, RegistryValueKind.DWord);
                        break;
                    default: Log("unknown sec " + id); continue;
                }
                Log($"sec {id}: exit {r.code}\r\n{Trim(r.output)}");
                if (r.code != 0) worst = 1;
            }
            return worst;
        }

        // ---- rescue center: import one of our own .reg backups ----
        static int RegImport(string[] files)
        {
            int bad = 0;
            foreach (var f in files)
            {
                if (!Models.Rescue.Valid(f, out _)) { Log("refused backup " + f); bad++; continue; }
                var r = Sys.Run(Sys.SystemTool("reg.exe"), $"import \"{f}\"", 60000);
                Log($"reg-import {f}: exit {r.code}");
                if (r.code != 0) bad++;
            }
            return bad == 0 ? 0 : 3;
        }
    }
}
