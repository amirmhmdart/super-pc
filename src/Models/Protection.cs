using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using Microsoft.Win32;
using SuperPC.Core;

namespace SuperPC.Models
{
    public sealed class Threat
    {
        public string Title;
        public string Detail;
        public string Reason;
        public bool Selected;
        public bool Known;           // matches a known PUP/adware name
        public StartupItem Startup;  // startup entry, or
        public string TaskPath;      // scheduled task path
    }

    public sealed class PrivacyGroup
    {
        public string App, Kind, Glyph, Process;
        public List<string> Files = new List<string>();
        public List<(string key, string value)> RegValues = new List<(string, string)>(); // HKCU key, value name (null = all values)
        public long Size;
        public bool Selected;
        public bool IsRunning;
        public Risk Risk => Special == "dns" ? Risk.Safe : App == "Windows" ? Risk.Final : Risk.Care;
        public string After => Special == "dns" ? "Windows looks the addresses up again. You won't notice." : Special == "clipboard" ? "Whatever you copied last is gone."
            : App == "Windows" ? "The lists start empty again. Your files aren't touched." : Kind.StartsWith("Cookies") ? "You'll have to sign in to your websites again. Saved passwords stay." : "The list of sites you visited starts empty. Passwords and bookmarks stay.";
        public string Special; // "clipboard", "dns"
    }

    public sealed class DefenderStatus
    {
        public bool Available, AntivirusOn, RealTimeOn;
        public int SignatureAgeDays = -1, QuickScanAgeDays = -1;
        public string Product = "Microsoft Defender";
    }

    public static class ProtectionScanner
    {
        /// <summary>Names of well-known adware, browser hijackers and "PC optimizer" PUPs. Matched at a word start, so
        /// "conduit" doesn't hit "conduitive-thing" in the middle of a word.</summary>
        public static readonly string[] Signatures =
        {
            "conduit", "babylon", "mywebsearch", "mindspark", "ask toolbar", "asktoolbar", "sweetpacks", "delta-homes", "deltahomes", "snap.do",
            "wajam", "crossrider", "superfish", "opencandy", "installcore", "segurazo", "safer-web", "saferweb", "shieldapps", "pc optimizer pro",
            "pcoptimizerpro", "reimage", "restoro", "mypcbackup", "searchprotect", "search protect", "browsefox", "multiplug", "bundlore", "pirrit",
            "dealply", "eorezo", "linkury", "smartbar", "yontoo", "iminent", "quickpcfixer", "pc speed maximizer", "regclean pro", "driver support",
            "driversupport", "advanced pc cleanup", "auslogics browsercare", "webcompanion", "web companion", "awesomehp", "qvo6", "v9 search",
            "trovi", "searchqu", "elex", "wincrashreport", "onelaunch", "wavebrowser", "wave browser", "shift browser", "shiftbrowser", "pdf maker pro",
            "pcappstore", "pc app store", "chromium-v", "mysearchdial", "baidu antivirus", "hao123", "kuaizip", "dragonboost", "byte fence", "bytefence",
            "spyhunter", "total av", "totalav", "reason core", "segurazo",
        };

        public static string Signature(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var s = text.ToLowerInvariant();
            foreach (var sig in Signatures)
            {
                int from = 0;
                while (true)
                {
                    int i = s.IndexOf(sig, from, StringComparison.Ordinal);
                    if (i < 0) break;
                    if (i == 0 || !char.IsLetterOrDigit(s[i - 1])) return sig;
                    from = i + 1;
                }
            }
            return null;
        }

        static bool InTemp(string p) =>
            Fs.IsInside(p, Fs.Temp) || Fs.IsInside(p, Path.Combine(Fs.Windows, "Temp")) || p.IndexOf(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase) >= 0;

        static bool InUserData(string p) => Fs.IsInside(p, Fs.AppData) || Fs.IsInside(p, Fs.LocalAppData) || Fs.IsInside(p, Fs.ProgramData);

        static bool Hidden(string p)
        {
            try { return p.Split('\\').Any(seg => seg.Length > 1 && seg.StartsWith(".")) || (File.GetAttributes(Path.GetDirectoryName(p)) & FileAttributes.Hidden) != 0; }
            catch { return false; }
        }

        /// <summary>Malware likes paths like AppData\Roaming\a8f3k2x9\svc.exe or an exe dropped straight into AppData.
        /// Real apps (even unsigned hobby ones) live in a named folder, so those aren't flagged.</summary>
        static bool RandomLooking(string exe)
        {
            if (exe.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            var dir = Path.GetDirectoryName(exe) ?? "";
            if (Fs.Norm(dir) == Fs.Norm(Fs.AppData) || Fs.Norm(dir) == Fs.Norm(Fs.LocalAppData) || Fs.Norm(dir) == Fs.Norm(Fs.ProgramData)) return true;
            var name = Path.GetFileName(dir);
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^\{?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-")) return true;
            return name.Length >= 8 && System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z0-9]+$")
                && name.Count(char.IsDigit) >= 2 && name.Count(char.IsLetter) >= 2;
        }

        public static List<Threat> ScanThreats()
        {
            var outp = new List<Threat>();
            foreach (var s in Startup.Scan())
            {
                string reason = null; bool known = false;
                var sig = Signature(s.Name) ?? Signature(s.Target) ?? Signature(s.Company);
                if (sig != null) { reason = $"Matches known adware / PUP ({sig})"; known = true; }
                else if (!string.IsNullOrEmpty(s.Target) && !s.TargetExists && Path.IsPathRooted(s.Target) && !s.Target.StartsWith(@"\\")) reason = "Broken: points to a program that no longer exists";
                else if (s.TargetExists && InTemp(s.Target)) reason = "Runs a program from a temporary folder";
                else if (s.TargetExists && !s.Signed && Hidden(s.Target)) reason = "Unsigned program in a hidden folder";
                else if (s.TargetExists && !s.Signed && InUserData(s.Target) && string.IsNullOrWhiteSpace(s.Company) && RandomLooking(s.Target))
                    reason = "Unsigned program in a randomly named AppData folder";
                if (reason == null) continue;
                outp.Add(new Threat
                {
                    Title = s.Display, Detail = string.IsNullOrEmpty(s.Target) ? s.Command : s.Target, Reason = reason,
                    Known = known, Selected = known || reason.StartsWith("Broken"), Startup = s,
                });
            }
            outp.AddRange(ScanTasks());
            return outp;
        }

        /// <summary>Scheduled tasks are adware's favourite way back in. Looks only at non-Microsoft tasks.</summary>
        static List<Threat> ScanTasks()
        {
            var outp = new List<Threat>();
            try
            {
                var t = Type.GetTypeFromProgID("Schedule.Service");
                dynamic svc = Activator.CreateInstance(t);
                svc.Connect();
                var stack = new Stack<dynamic>(); stack.Push(svc.GetFolder("\\"));
                int guard = 0;
                while (stack.Count > 0 && guard++ < 400)
                {
                    dynamic f = stack.Pop();
                    string fpath = f.Path;
                    if (fpath.StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase)) continue;
                    try { foreach (dynamic sub in f.GetFolders(0)) stack.Push(sub); } catch { }
                    dynamic tasks;
                    try { tasks = f.GetTasks(1); } catch { continue; }
                    foreach (dynamic task in tasks)
                    {
                        try
                        {
                            string name = task.Name, path = task.Path;
                            if (!task.Enabled) continue;
                            string exe = "";
                            foreach (dynamic a in task.Definition.Actions) { try { if ((int)a.Type == 0) { exe = Environment.ExpandEnvironmentVariables(((string)a.Path).Trim('"')); break; } } catch { } }
                            if (string.IsNullOrEmpty(exe)) continue;
                            string reason = null; bool known = false;
                            var sig = Signature(name) ?? Signature(exe);
                            bool exists = File.Exists(exe);
                            if (sig != null) { reason = $"Matches known adware / PUP ({sig})"; known = true; }
                            else if (Path.IsPathRooted(exe) && !exists && !exe.Contains("%")) reason = "Broken: points to a program that no longer exists";
                            else if (exists && InTemp(exe)) reason = "Runs a program from a temporary folder";
                            else if (exists && !Native.IsSigned(exe) && Hidden(exe)) reason = "Unsigned program in a hidden folder";
                            if (reason == null) continue;
                            outp.Add(new Threat { Title = "Scheduled task: " + name, Detail = exe, Reason = reason, Known = known, Selected = known, TaskPath = path });
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return outp;
        }

        /// <summary>Removes a threat: Run values and startup files are backed up / recycled, tasks are disabled (not deleted).</summary>
        public static async System.Threading.Tasks.Task<bool> Fix(Threat t)
        {
            if (t.TaskPath != null)
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(t.TaskPath, @"^\\[^""\r\n]+$")) return false;
                var r = Sys.Run(Sys.SystemTool("schtasks.exe"), $"/Change /TN \"{t.TaskPath}\" /DISABLE", 30000);
                return r.code == 0;
            }
            var s = t.Startup; if (s == null) return false;
            if (s.Location.Kind == StartupKind.Folder)
            {
                var file = Path.Combine(s.Location.Folder, s.Name);
                if (!s.Location.Machine) return Fs.Recycle(new[] { file }).Count == 0;
                return await Elevated.RunAsync("recycle", file) == 0;
            }
            if (s.Location.Machine) return await Elevated.RunAsync("run-value", s.Location.Id, s.Name) == 0;
            Elevated.ExportKey(@"HKCU\" + s.Location.Key);
            try { using var k = Registry.CurrentUser.OpenSubKey(s.Location.Key, true); k?.DeleteValue(s.Name, false); return true; } catch { return false; }
        }

        // ---------------- privacy ----------------
        static readonly (string name, string dir, string proc)[] Chromium =
        {
            ("Google Chrome", @"Google\Chrome\User Data", "chrome"),
            ("Microsoft Edge", @"Microsoft\Edge\User Data", "msedge"),
            ("Brave", @"BraveSoftware\Brave-Browser\User Data", "brave"),
            ("Vivaldi", @"Vivaldi\User Data", "vivaldi"),
            ("Opera", @"..\Roaming\Opera Software\Opera Stable", "opera"),
        };

        public static List<PrivacyGroup> ScanPrivacy(HashSet<string> running)
        {
            var outp = new List<PrivacyGroup>();
            foreach (var (name, dir, proc) in Chromium)
            {
                var root = Path.GetFullPath(Path.Combine(Fs.LocalAppData, dir));
                if (!Directory.Exists(root)) continue;
                IEnumerable<string> profiles = name == "Opera" ? new[] { root }
                    : Fs.Children(root).Where(e => e.IsDir && (e.Name == "Default" || e.Name.StartsWith("Profile "))).Select(e => e.Path);
                var hist = new List<string>(); var cookies = new List<string>();
                foreach (var p in profiles)
                {
                    foreach (var n in new[] { "History", "History-journal", "Visited Links", "Top Sites", "Top Sites-journal", "Shortcuts", "Shortcuts-journal" })
                    { var u = Path.Combine(p, n); if (File.Exists(u)) hist.Add(u); }
                    foreach (var n in new[] { "Cookies", "Cookies-journal", @"Network\Cookies", @"Network\Cookies-journal" })
                    { var u = Path.Combine(p, n); if (File.Exists(u)) cookies.Add(u); }
                }
                bool run = running.Contains(proc);
                if (hist.Count > 0) outp.Add(new PrivacyGroup { App = name, Kind = "Browsing & download history", Glyph = "", Process = proc, Files = hist, Size = hist.Sum(f => Fs.Size(f)), IsRunning = run });
                if (cookies.Count > 0) outp.Add(new PrivacyGroup { App = name, Kind = "Cookies (signs you out of websites)", Glyph = "", Process = proc, Files = cookies, Size = cookies.Sum(f => Fs.Size(f)), IsRunning = run });
            }
            var ff = Path.Combine(Fs.AppData, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff))
            {
                var cookies = new List<string>(); var forms = new List<string>();
                foreach (var p in Fs.Children(ff).Where(e => e.IsDir))
                {
                    foreach (var n in new[] { "cookies.sqlite", "cookies.sqlite-wal" }) { var u = Path.Combine(p.Path, n); if (File.Exists(u)) cookies.Add(u); }
                    foreach (var n in new[] { "formhistory.sqlite", "sessionstore.jsonlz4" }) { var u = Path.Combine(p.Path, n); if (File.Exists(u)) forms.Add(u); }
                }
                bool run = running.Contains("firefox");
                if (cookies.Count > 0) outp.Add(new PrivacyGroup { App = "Firefox", Kind = "Cookies (signs you out of websites)", Glyph = "", Process = "firefox", Files = cookies, Size = cookies.Sum(f => Fs.Size(f)), IsRunning = run });
                if (forms.Count > 0) outp.Add(new PrivacyGroup { App = "Firefox", Kind = "Form history & last session", Glyph = "", Process = "firefox", Files = forms, Size = forms.Sum(f => Fs.Size(f)), IsRunning = run });
            }

            // Windows: recent files, jump lists
            var recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            var rec = new List<string>();
            if (Directory.Exists(recent))
            {
                rec.AddRange(Directory.GetFiles(recent, "*.lnk"));
                foreach (var sub in new[] { "AutomaticDestinations", "CustomDestinations" })
                { var d = Path.Combine(recent, sub); if (Directory.Exists(d)) rec.AddRange(Directory.GetFiles(d)); }
            }
            if (rec.Count > 0) outp.Add(new PrivacyGroup { App = "Windows", Kind = "Recent files & jump lists", Glyph = "", Files = rec, Size = rec.Sum(f => Fs.Size(f)), Selected = true });

            var regs = new List<(string, string)>();
            foreach (var k in new[] { @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths",
                                      @"Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery" })
            {
                try { using var key = Registry.CurrentUser.OpenSubKey(k); if (key != null && key.ValueCount > 0) regs.Add((k, null)); } catch { }
            }
            if (regs.Count > 0) outp.Add(new PrivacyGroup { App = "Windows", Kind = "Run box, address bar & Explorer search history", Glyph = "", RegValues = regs, Selected = true });

            outp.Add(new PrivacyGroup { App = "Windows", Kind = "Clipboard contents", Glyph = "", Special = "clipboard", Selected = false });
            outp.Add(new PrivacyGroup { App = "Windows", Kind = "DNS cache (sites you looked up)", Glyph = "", Special = "dns", Selected = true });
            return outp;
        }

        /// <summary>Clears a privacy group. Browser files go to the Recycle Bin (the browser recreates them empty).</summary>
        public static bool Clear(PrivacyGroup g)
        {
            try
            {
                if (g.Special == "dns") return Native.DnsFlushResolverCache() != 0;
                if (g.Special == "clipboard")
                {
                    bool ok = false;
                    var th = new System.Threading.Thread(() => { try { System.Windows.Forms.Clipboard.Clear(); ok = true; } catch { } });
                    th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join(3000);
                    return ok;
                }
                bool all = true;
                foreach (var (k, v) in g.RegValues)
                {
                    using var key = Registry.CurrentUser.OpenSubKey(k, true);
                    if (key == null) continue;
                    foreach (var n in key.GetValueNames()) { try { key.DeleteValue(n, false); } catch { all = false; } }
                }
                if (g.Files.Count > 0)
                {
                    // Recent items are tiny shortcuts: delete them outright; browser databases go to the Recycle Bin.
                    if (g.App == "Windows") foreach (var f in g.Files) { try { File.Delete(f); } catch { all = false; } }
                    else all &= Fs.Recycle(g.Files).Count == 0;
                }
                return all;
            }
            catch { return false; }
        }

        // ---------------- defender ----------------
        public static DefenderStatus Defender()
        {
            var st = new DefenderStatus();
            try
            {
                using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Defender", "SELECT AntivirusEnabled, RealTimeProtectionEnabled, AntivirusSignatureAge, QuickScanAge FROM MSFT_MpComputerStatus");
                foreach (ManagementObject o in s.Get())
                {
                    st.Available = true;
                    st.AntivirusOn = o["AntivirusEnabled"] is bool a && a;
                    st.RealTimeOn = o["RealTimeProtectionEnabled"] is bool r && r;
                    st.SignatureAgeDays = Convert.ToInt32(o["AntivirusSignatureAge"] ?? -1);
                    st.QuickScanAgeDays = Convert.ToInt32(o["QuickScanAge"] ?? -1);
                    if (st.QuickScanAgeDays > 10000) st.QuickScanAgeDays = -1;
                }
            }
            catch { }
            if (!st.AntivirusOn)
            {
                // Another antivirus may be registered with Windows Security Center.
                try
                {
                    using var s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName FROM AntiVirusProduct");
                    foreach (ManagementObject o in s.Get())
                    {
                        var n = o["displayName"] as string;
                        if (!string.IsNullOrEmpty(n) && !n.Contains("Defender")) { st.Product = n; st.Available = true; st.AntivirusOn = true; st.RealTimeOn = true; break; }
                    }
                }
                catch { }
            }
            return st;
        }

        public static string MpCmdRun
        {
            get
            {
                var platform = Path.Combine(Fs.ProgramData, @"Microsoft\Windows Defender\Platform");
                try
                {
                    var latest = Directory.Exists(platform) ? Directory.GetDirectories(platform).OrderByDescending(d => d).Select(d => Path.Combine(d, "MpCmdRun.exe")).FirstOrDefault(File.Exists) : null;
                    if (latest != null) return latest;
                }
                catch { }
                return Path.Combine(Fs.ProgramFiles, @"Windows Defender\MpCmdRun.exe");
            }
        }

        /// <summary>Runs a Microsoft Defender quick scan. Returns (finished, threatsFound).</summary>
        public static (bool ok, bool found, string output) DefenderQuickScan()
        {
            var exe = MpCmdRun;
            if (!File.Exists(exe)) return (false, false, "Microsoft Defender isn't available.");
            Sys.Run(exe, "-SignatureUpdate", 300000);
            var r = Sys.Run(exe, "-Scan -ScanType 1", 3600000);
            // MpCmdRun exit code 2 = threats found
            return (r.code == 0 || r.code == 2, r.code == 2, r.output);
        }
    }
}
