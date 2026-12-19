using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SuperPC.Core;

// The Advanced SystemCare-style features, done the Windows way: every change is either reversible (Recycle Bin,
// .reg backup, remembered setting) or a Windows tool run with its own safety checks.
namespace SuperPC.Models
{
    // ======================= broken shortcuts =======================
    public sealed class BrokenShortcut { public string Path, Name, Target; public bool Machine; public bool Selected = true; }

    public static class Shortcuts
    {
        public static IEnumerable<(string dir, bool machine)> Places()
        {
            yield return (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false);
            yield return (Environment.GetFolderPath(Environment.SpecialFolder.Programs), false);
            yield return (Path.Combine(Fs.ProgramData, @"Microsoft\Windows\Start Menu\Programs"), true);
            yield return (Path.Combine(Fs.AppData, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"), false);
        }

        /// <summary>A shortcut is broken only when its target is on a local fixed drive that exists, and the target is gone.
        /// Network, removable and empty (advertised/MSI) targets are never reported.</summary>
        public static List<BrokenShortcut> Scan()
        {
            var list = new List<BrokenShortcut>();
            foreach (var (dir, machine) in Places())
            {
                if (!Directory.Exists(dir)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories).Take(3000).ToList(); } catch { continue; }
                foreach (var f in files)
                {
                    if (Prefs.Shared.IsExcluded(f)) continue;
                    var t = Startup.ShortcutTarget(f);
                    if (!IsBroken(t)) continue;
                    list.Add(new BrokenShortcut { Path = f, Name = Path.GetFileNameWithoutExtension(f), Target = t, Machine = machine });
                }
            }
            return list;
        }

        public static bool IsBroken(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            target = Environment.ExpandEnvironmentVariables(target);
            if (target.Contains("%") || target.StartsWith(@"\\") || !Path.IsPathRooted(target)) return false;
            try
            {
                var root = Path.GetPathRoot(target);
                var d = new DriveInfo(root);
                if (d.DriveType != DriveType.Fixed || !d.IsReady) return false;
                return !File.Exists(target) && !Directory.Exists(target);
            }
            catch { return false; }
        }
    }

    // ======================= registry tidy =======================
    public sealed class RegIssue
    {
        public string Category, Key, Value, Title, Detail; // Key is under HKCU. Value null = the whole key.
        public bool Selected = true;
    }

    /// <summary>
    /// A deliberately small registry check: only entries in your own user hive (HKCU) that point to a program file that no longer exists.
    /// Microsoft's position is that registry cleaning isn't needed for speed — so this is about tidiness, with a .reg backup of every key first.
    /// </summary>
    public static class RegTidy
    {
        static bool Gone(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (!Path.IsPathRooted(path) || path.StartsWith(@"\\") || path.Contains("%")) return false;
            try
            {
                var d = new DriveInfo(Path.GetPathRoot(path));
                if (d.DriveType != DriveType.Fixed || !d.IsReady) return false;
            }
            catch { return false; }
            return !File.Exists(path) && !Directory.Exists(path);
        }

        static string ExePart(string name)
        {
            int i = name.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return i > 0 ? name.Substring(0, i + 4) : null;
        }

        public static List<RegIssue> Scan()
        {
            var list = new List<RegIssue>();
            // 1. MUI cache: remembered names of programs you ran
            ScanValues(list, @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", "Program name cache", ExePart);
            // 2. Program Compatibility Assistant memory
            ScanValues(list, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", "Compatibility records", n => n);
            ScanValues(list, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", "Compatibility settings", n => n);
            // 3. App Paths registered for your account
            ScanKeys(list, @"Software\Microsoft\Windows\CurrentVersion\App Paths", "App paths", k => Startup.ExeFromCommand(k.GetValue("") as string));
            // 4. "Open with" programs
            ScanKeys(list, @"Software\Classes\Applications", "Open-with programs", k =>
            {
                using var c = k.OpenSubKey(@"shell\open\command");
                return c == null ? null : Startup.ExeFromCommand(c.GetValue("") as string);
            });
            // 5. Uninstall entries (your account) whose uninstaller and folder are both gone
            using (var u = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                if (u != null)
                    foreach (var n in u.GetSubKeyNames())
                    {
                        try
                        {
                            using var k = u.OpenSubKey(n);
                            var name = k?.GetValue("DisplayName") as string;
                            var un = Startup.ExeFromCommand(k?.GetValue("UninstallString") as string);
                            var loc = k?.GetValue("InstallLocation") as string;
                            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(un) || un.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            if (Gone(un) && (string.IsNullOrWhiteSpace(loc) || Gone(loc)))
                                list.Add(new RegIssue { Category = "Uninstall entries", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + n, Title = name, Detail = "Uninstaller missing: " + un });
                        }
                        catch { }
                    }
            return list;
        }

        static void ScanValues(List<RegIssue> list, string key, string cat, Func<string, string> pathOf)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(key);
                if (k == null) return;
                foreach (var n in k.GetValueNames())
                {
                    var p = pathOf(n);
                    if (p != null && Gone(p)) list.Add(new RegIssue { Category = cat, Key = key, Value = n, Title = Path.GetFileName(p), Detail = p });
                }
            }
            catch { }
        }

        static void ScanKeys(List<RegIssue> list, string key, string cat, Func<RegistryKey, string> pathOf)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(key);
                if (k == null) return;
                foreach (var n in k.GetSubKeyNames())
                {
                    try
                    {
                        using var s = k.OpenSubKey(n);
                        var p = s == null ? null : pathOf(s);
                        if (!string.IsNullOrEmpty(p) && Gone(p)) list.Add(new RegIssue { Category = cat, Key = key + "\\" + n, Title = n, Detail = p });
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// <summary>Backs up each affected key to a .reg file (Settings › Rescue Center can import it back), then removes the entries.</summary>
        public static int Fix(IEnumerable<RegIssue> issues)
        {
            int done = 0;
            foreach (var g in issues.GroupBy(i => i.Key))
            {
                // Only the hive-relative locations this class itself scans.
                if (!g.Key.StartsWith(@"Software\", StringComparison.OrdinalIgnoreCase)) continue;
                Elevated.ExportKey(@"HKCU\" + g.Key);
                try
                {
                    if (g.Any(i => i.Value == null)) { Registry.CurrentUser.DeleteSubKeyTree(g.Key, false); done += g.Count(); continue; }
                    using var k = Registry.CurrentUser.OpenSubKey(g.Key, true);
                    if (k == null) continue;
                    foreach (var i in g) { try { k.DeleteValue(i.Value, false); done++; } catch { } }
                }
                catch { }
            }
            return done;
        }
    }

    // ======================= security checkup =======================
    public sealed class SecItem
    {
        public string Id, Title, Detail, Glyph, FixLabel, Link;
        public bool Ok, Tip;          // Tip = a recommendation, not counted as a problem
        public string AdminTask;      // fixed via the elevated "sec" task
        public Action Fix;            // fixed in-process (your own settings)
        public string Confirm;        // ask first, with this text
    }

    public static class Security
    {
        static object HKLM(string key, string name) { try { using var k = Registry.LocalMachine.OpenSubKey(key); return k?.GetValue(name); } catch { return null; } }
        static object HKCU(string key, string name) { try { using var k = Registry.CurrentUser.OpenSubKey(key); return k?.GetValue(name); } catch { return null; } }

        static (bool ok, int pua, int cfa) MpPrefs()
        {
            try
            {
                using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Defender", "SELECT PUAProtection, EnableControlledFolderAccess FROM MSFT_MpPreference");
                foreach (ManagementObject o in s.Get()) return (true, Convert.ToInt32(o["PUAProtection"] ?? 0), Convert.ToInt32(o["EnableControlledFolderAccess"] ?? 0));
            }
            catch { }
            return (false, 0, 0);
        }

        public static List<SecItem> Scan()
        {
            var list = new List<SecItem>();
            var d = ProtectionScanner.Defender();

            list.Add(new SecItem
            {
                Id = "av", Glyph = "", Ok = d.AntivirusOn && d.RealTimeOn,
                Title = d.AntivirusOn && d.RealTimeOn ? $"{(string.IsNullOrEmpty(d.Product) ? "Microsoft Defender" : d.Product)} is protecting you" : "Real-time antivirus protection is off",
                Detail = "Real-time protection stops malware before it runs.", FixLabel = "Open", Link = "windowsdefender://threat",
            });

            // Firewall — all three profiles
            string fw = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
            var offProfiles = new[] { ("DomainProfile", "domain"), ("StandardProfile", "private"), ("PublicProfile", "public") }
                .Where(p => HKLM(fw + p.Item1, "EnableFirewall") is int v && v == 0).Select(p => p.Item2).ToList();
            list.Add(new SecItem
            {
                Id = "firewall", Glyph = "", Ok = offProfiles.Count == 0,
                Title = offProfiles.Count == 0 ? "Windows Firewall is on" : "Windows Firewall is off for " + string.Join(", ", offProfiles) + " networks",
                Detail = "The firewall blocks unwanted incoming connections.", FixLabel = "Turn on", AdminTask = "firewall-on",
            });

            // UAC
            bool lua = !(HKLM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA") is int l) || l == 1;
            bool prompt = !(HKLM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") is int c) || c != 0;
            list.Add(new SecItem
            {
                Id = "uac", Glyph = "", Ok = lua && prompt,
                Title = lua && prompt ? "User Account Control is on" : "User Account Control is off",
                Detail = "Asks before apps make changes to your PC. Turning it back on needs a restart.", FixLabel = "Turn on", AdminTask = "uac-on",
            });

            // SmartScreen (apps & files)
            var ss = HKLM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled") as string;
            bool ssPolicyOff = HKLM(@"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen") is int sp && sp == 0;
            bool ssOk = !ssPolicyOff && !string.Equals(ss, "Off", StringComparison.OrdinalIgnoreCase);
            list.Add(new SecItem
            {
                Id = "smartscreen", Glyph = "", Ok = ssOk,
                Title = ssOk ? "SmartScreen checks downloaded apps" : "SmartScreen is off",
                Detail = "Warns before you run unrecognized apps and files from the internet.", FixLabel = "Open settings", Link = "windowsdefender://appbrowser",
            });

            // Defender preferences (only meaningful when Defender is the active antivirus)
            var (mpOk, pua, cfa) = MpPrefs();
            if (mpOk && d.Product == "Microsoft Defender")
            {
                list.Add(new SecItem
                {
                    Id = "pua", Glyph = "", Ok = pua == 1,
                    Title = pua == 1 ? "Blocking potentially unwanted apps" : pua == 2 ? "Unwanted apps are detected but not blocked" : "Potentially unwanted app blocking is off",
                    Detail = "Defender can block adware, bundled toolbars and other junk installers — Windows' built-in anti-adware.", FixLabel = "Turn on", AdminTask = "pua-on",
                });
                list.Add(new SecItem
                {
                    Id = "cfa", Glyph = "", Ok = cfa == 1, Tip = true,
                    Title = cfa == 1 ? "Ransomware protection is on" : "Ransomware protection is available",
                    Detail = "Controlled folder access stops unknown apps changing Documents, Pictures and Desktop. Some apps may need to be allowed.", FixLabel = "Set up", Link = "windowsdefender://ransomwareprotection",
                });
            }

            // SMBv1 — the old file-sharing protocol WannaCry used
            bool smb1 = false;
            using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\mrxsmb10")) smb1 |= k != null && !(k.GetValue("Start") is int st && st == 4);
            if (HKLM(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB1") is int s1 && s1 == 1) smb1 = true;
            list.Add(new SecItem
            {
                Id = "smb1", Glyph = "", Ok = !smb1,
                Title = smb1 ? "SMBv1 is turned on" : "SMBv1 is off",
                Detail = "An outdated file-sharing protocol used by ransomware like WannaCry. Modern Windows doesn't need it.", FixLabel = "Turn off", AdminTask = "smb1-off",
                Confirm = "Very old network drives or printers that only speak SMBv1 will stop working. A restart finishes the change.",
            });

            // Remote Desktop
            bool rdp = HKLM(@"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") is int t && t == 0;
            list.Add(new SecItem
            {
                Id = "rdp", Glyph = "", Ok = !rdp, Tip = !rdp ? false : true,
                Title = rdp ? "Remote Desktop is on" : "Remote Desktop is off",
                Detail = "Lets other computers sign in to this one. Leave it on only if you use it.", FixLabel = "Turn off", AdminTask = "rdp-off",
                Confirm = "Nobody will be able to connect to this PC with Remote Desktop until you turn it back on in Settings › System › Remote Desktop.",
            });

            // File extensions hidden — "invoice.pdf.exe" trick
            bool hideExt = !(HKCU(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") is int he) || he == 1;
            list.Add(new SecItem
            {
                Id = "ext", Glyph = "", Ok = !hideExt, Tip = true,
                Title = hideExt ? "File extensions are hidden" : "File extensions are shown",
                Detail = "Seeing .exe at the end of a name makes fake documents like invoice.pdf.exe easy to spot.", FixLabel = "Show them",
                Fix = () => { using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"); k.SetValue("HideFileExt", 0, RegistryValueKind.DWord); Native.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); },
            });

            // AutoPlay
            bool autoplay = !(HKCU(@"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay") is int ap) || ap == 0;
            list.Add(new SecItem
            {
                Id = "autoplay", Glyph = "", Ok = !autoplay, Tip = true,
                Title = autoplay ? "AutoPlay is on for USB drives and discs" : "AutoPlay is off",
                Detail = "Turning it off stops Windows offering to open whatever is on a USB stick the moment it's plugged in.", FixLabel = "Turn off",
                Fix = () => { using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers"); k.SetValue("DisableAutoplay", 1, RegistryValueKind.DWord); },
            });

            // Windows Update
            bool reboot;
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) reboot = k != null;
            var pauseUntil = HKLM(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesExpiryTime") as string;
            bool paused = DateTime.TryParse(pauseUntil, out var pu) && pu > DateTime.Now;
            list.Add(new SecItem
            {
                Id = "wu", Glyph = "", Ok = !paused && !reboot, Tip = !paused && reboot,
                Title = paused ? $"Windows updates are paused until {pu.Show("d MMM")}" : reboot ? "Restart to finish installing updates" : "Windows Update is on",
                Detail = "Security fixes and driver updates come from Windows Update.", FixLabel = "Open Windows Update", Link = "ms-settings:windowsupdate",
            });

            // Memory integrity (core isolation)
            bool hvci = HKLM(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") is int hv && hv == 1;
            list.Add(new SecItem
            {
                Id = "hvci", Glyph = "", Ok = hvci, Tip = true,
                Title = hvci ? "Memory integrity is on" : "Memory integrity is off",
                Detail = "Core isolation keeps malicious code out of the most sensitive parts of Windows. Some old drivers block it.", FixLabel = "Open", Link = "windowsdefender://coreisolation",
            });
            return list;
        }

        public static int Problems(IEnumerable<SecItem> items) => items.Count(i => !i.Ok && !i.Tip);
    }

    // ======================= internet boost (DNS) =======================
    public sealed class DnsChoice { public string Id, Name, Note, Primary, Secondary; public double? Ms; public bool Current; }

    public static class Dns
    {
        public static readonly DnsChoice[] Presets =
        {
            new DnsChoice { Id = "cloudflare", Name = "Cloudflare", Note = "Fast and private (1.1.1.1)", Primary = "1.1.1.1", Secondary = "1.0.0.1" },
            new DnsChoice { Id = "google", Name = "Google Public DNS", Note = "Reliable everywhere (8.8.8.8)", Primary = "8.8.8.8", Secondary = "8.8.4.4" },
            new DnsChoice { Id = "quad9", Name = "Quad9", Note = "Blocks known malware sites (9.9.9.9)", Primary = "9.9.9.9", Secondary = "149.112.112.112" },
            new DnsChoice { Id = "adguard", Name = "AdGuard DNS", Note = "Blocks ads and trackers on every app", Primary = "94.140.14.14", Secondary = "94.140.15.15" },
        };

        public static IEnumerable<NetworkInterface> ActiveAdapters() =>
            NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)));

        public static List<string> CurrentServers() =>
            ActiveAdapters().SelectMany(n => n.GetIPProperties().DnsAddresses).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).Distinct().ToList();

        /// <summary>Times a real DNS lookup (UDP, port 53) against a server. Median of 3, null if it doesn't answer.</summary>
        public static double? Measure(string server)
        {
            var times = new List<double>();
            foreach (var host in new[] { "www.microsoft.com", "www.wikipedia.org", "github.com" })
            {
                try
                {
                    using var u = new UdpClient();
                    u.Client.ReceiveTimeout = 1500;
                    var q = Query(host);
                    var sw = Stopwatch.StartNew();
                    u.Send(q, q.Length, new IPEndPoint(IPAddress.Parse(server), 53));
                    IPEndPoint from = null;
                    var r = u.Receive(ref from);
                    sw.Stop();
                    if (r.Length > 3 && r[0] == q[0] && r[1] == q[1]) times.Add(sw.Elapsed.TotalMilliseconds);
                }
                catch { }
            }
            if (times.Count == 0) return null;
            times.Sort();
            return times[times.Count / 2];
        }

        static readonly Random Rng = new Random();
        static byte[] Query(string host)
        {
            var b = new List<byte>();
            lock (Rng) { b.Add((byte)Rng.Next(256)); b.Add((byte)Rng.Next(256)); }
            b.AddRange(new byte[] { 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 });
            foreach (var part in host.Split('.')) { b.Add((byte)part.Length); b.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
            b.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            return b.ToArray();
        }

        /// <summary>Elevated side: sets DNS on every connected adapter to a preset, or back to automatic (DHCP). Never takes addresses from the caller.</summary>
        public static int Apply(string id)
        {
            var preset = Presets.FirstOrDefault(p => p.Id == id);
            if (preset == null && id != "auto") return 64;
            int worst = 0;
            foreach (var n in ActiveAdapters())
            {
                var name = n.Name;
                if (name.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0) continue;
                var netsh = Sys.SystemTool("netsh.exe");
                if (preset == null) worst |= Sys.Run(netsh, $"interface ipv4 set dnsservers name=\"{name}\" source=dhcp", 30000).code;
                else
                {
                    worst |= Sys.Run(netsh, $"interface ipv4 set dnsservers name=\"{name}\" static {preset.Primary} primary validate=no", 30000).code;
                    Sys.Run(netsh, $"interface ipv4 add dnsservers name=\"{name}\" {preset.Secondary} index=2 validate=no", 30000);
                }
            }
            Native.DnsFlushResolverCache();
            return worst == 0 ? 0 : 1;
        }
    }

    // ======================= turbo boost =======================
    public sealed class BgApp { public string Process, Name, Path; public bool Selected; }

    /// <summary>Like ASC's Turbo Boost, but only with things Windows lets a normal user undo: power plan, Game Mode,
    /// trimming memory and closing background apps you picked — which Super PC reopens when Turbo goes off.</summary>
    public static class Turbo
    {
        // Common apps that sit in the background and are safe to close and reopen.
        static readonly (string proc, string name)[] Known =
        {
            ("OneDrive", "OneDrive"), ("ms-teams", "Microsoft Teams"), ("Teams", "Microsoft Teams (classic)"), ("Discord", "Discord"), ("Steam", "Steam"),
            ("Spotify", "Spotify"), ("Dropbox", "Dropbox"), ("EpicGamesLauncher", "Epic Games Launcher"), ("GoogleDriveFS", "Google Drive"),
            ("Creative Cloud", "Adobe Creative Cloud"), ("EADesktop", "EA app"), ("upc", "Ubisoft Connect"), ("Battle.net", "Battle.net"),
            ("Telegram", "Telegram"), ("WhatsApp", "WhatsApp"), ("Skype", "Skype"), ("PhoneExperienceHost", "Phone Link"), ("Widgets", "Widgets"),
            ("IDMan", "Internet Download Manager"), ("MuMuPlayer", "MuMu Player"), ("NVIDIA app", "NVIDIA app"), ("Zoom", "Zoom"), ("Slack", "Slack"),
        };

        public static List<BgApp> Running()
        {
            var chosen = new HashSet<string>(Prefs.Shared.TurboApps, StringComparer.OrdinalIgnoreCase);
            var list = new List<BgApp>();
            foreach (var (proc, name) in Known)
            {
                var ps = Process.GetProcessesByName(proc);
                try
                {
                    if (ps.Length == 0) continue;
                    string path = null; try { path = ps[0].MainModule?.FileName; } catch { }
                    list.Add(new BgApp { Process = proc, Name = name, Path = path, Selected = chosen.Contains(proc) });
                }
                finally { foreach (var p in ps) p.Dispose(); }
            }
            return list;
        }

        public static string On(List<BgApp> close)
        {
            var P = Prefs.Shared;
            var active = Perf.Plans().FirstOrDefault(p => p.Active);
            P.TurboPrevPlan = active?.Guid ?? Perf.Balanced;
            P.TurboApps = close.Select(c => c.Process).ToList();
            P.TurboClosed = new List<string>();
            Perf.SetPlan(Perf.High);
            Perf.GameMode = true;
            foreach (var a in close)
            {
                foreach (var p in Process.GetProcessesByName(a.Process))
                {
                    try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); else p.Kill(); } catch { }
                    finally { p.Dispose(); }
                }
                if (!string.IsNullOrEmpty(a.Path) && !P.TurboClosed.Contains(a.Path)) P.TurboClosed.Add(a.Path);
            }
            var freed = Perf.FreeRam();
            P.TurboOn = true; P.Save();
            return $"High performance power plan, Game Mode on, {Fmt.Plural(close.Count, "background app")} closed, {Fmt.Bytes(freed)} of memory freed.";
        }

        public static void Off()
        {
            var P = Prefs.Shared;
            if (!string.IsNullOrEmpty(P.TurboPrevPlan)) Perf.SetPlan(P.TurboPrevPlan);
            foreach (var path in P.TurboClosed ?? new List<string>())
            {
                // Reopen only real program files that still exist.
                try { if (File.Exists(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) }); } catch { }
            }
            P.TurboClosed = new List<string>(); P.TurboOn = false; P.Save();
        }
    }

    // ======================= background helpers: Smart RAM + Auto boost =======================
    public static class BgCare
    {
        public static long RamFreedToday; static DateTime _day = DateTime.Today, _lastRam;
        static bool _busy;

        /// <summary>Called every 30 s by the app while it runs (window or tray).</summary>
        public static void Tick()
        {
            if (_busy) return;
            var P = Prefs.Shared;
            if (!P.SmartRam && !P.AutoBoost) return;
            _busy = true;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (_day != DateTime.Today) { _day = DateTime.Today; RamFreedToday = 0; }
                    if (P.SmartRam && Sys.Memory().percent >= P.SmartRamPct && (DateTime.Now - _lastRam).TotalMinutes >= 5)
                    {
                        _lastRam = DateTime.Now;
                        RamFreedToday += Perf.FreeRam();
                    }
                    if (P.AutoBoost) Perf.Restrain(Native.ForegroundPid());
                }
                catch { }
                finally { _busy = false; }
            });
        }
    }

    // ======================= system info, disks, boot =======================
    public sealed class DiskHealth { public string Name, Media, Bus, Health; public long Size; public bool Ok; }

    public static class SysInfo
    {
        static string Q(string ns, string wql, params string[] props)
        {
            try
            {
                using var s = new ManagementObjectSearcher(ns, wql);
                foreach (ManagementObject o in s.Get()) return string.Join(" ", props.Select(p => Convert.ToString(o[p])?.Trim()).Where(x => !string.IsNullOrEmpty(x)));
            }
            catch { }
            return "";
        }

        public static List<(string label, string value)> Collect()
        {
            var l = new List<(string, string)>();
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                var prod = k?.GetValue("ProductName") as string ?? "Windows";
                var build = k?.GetValue("CurrentBuildNumber") as string ?? "";
                if (int.TryParse(build, out var b) && b >= 22000) prod = prod.Replace("Windows 10", "Windows 11");
                l.Add(("Windows", $"{prod} {k?.GetValue("DisplayVersion")} (build {build}.{k?.GetValue("UBR")})"));
            }
            l.Add(("Computer", Q(@"root\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem", "Manufacturer", "Model")));
            l.Add(("Motherboard", Q(@"root\cimv2", "SELECT Manufacturer, Product FROM Win32_BaseBoard", "Manufacturer", "Product")));
            l.Add(("Processor", Q(@"root\cimv2", "SELECT Name FROM Win32_Processor", "Name") + $" · {Environment.ProcessorCount} threads"));
            try
            {
                using var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name, DriverVersion FROM Win32_VideoController");
                foreach (ManagementObject o in s.Get()) l.Add(("Graphics", $"{o["Name"]} · driver {o["DriverVersion"]}"));
            }
            catch { }
            try
            {
                long total = 0; int sticks = 0; uint speed = 0;
                using var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT Capacity, Speed FROM Win32_PhysicalMemory");
                foreach (ManagementObject o in s.Get()) { total += Convert.ToInt64(o["Capacity"] ?? 0L); sticks++; speed = Math.Max(speed, Convert.ToUInt32(o["Speed"] ?? 0u)); }
                l.Add(("Memory", $"{Math.Round(total / 1073741824.0)} GB · {Fmt.Plural(sticks, "module")}" + (speed > 0 ? $" · {speed} MT/s" : "")));
            }
            catch { }
            l.Add(("BIOS", Q(@"root\cimv2", "SELECT Manufacturer, SMBIOSBIOSVersion FROM Win32_BIOS", "Manufacturer", "SMBIOSBIOSVersion")));
            var boot = LastBoot();
            if (boot.HasValue) l.Add(("Up since", $"{boot.Value.Show("g")} ({L.Plain(Uptime())})"));
            return l.Where(x => !string.IsNullOrWhiteSpace(x.Item2)).ToList();
        }

        public static DateTime? LastBoot()
        {
            try { return DateTime.Now - TimeSpan.FromMilliseconds(Native.GetTickCount64()); } catch { return null; }
        }

        public static string Uptime()
        {
            var t = TimeSpan.FromMilliseconds(Native.GetTickCount64());
            return t.TotalDays >= 1 ? $"{(int)t.TotalDays} d {t.Hours} h" : $"{t.Hours} h {t.Minutes} min";
        }

        /// <summary>How long the last few startups took, from Windows' own boot performance log (event 100). Needs the log to be readable.</summary>
        public static List<(DateTime when, double seconds)> BootTimes()
        {
            var list = new List<(DateTime, double)>();
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational",
                    System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[(EventID=100)]]") { ReverseDirection = true };
                using var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q);
                for (int i = 0; i < 6; i++)
                {
                    using var e = r.ReadEvent();
                    if (e == null) break;
                    var m = Regex.Match(e.ToXml(), "<Data Name='BootTime'>(\\d+)</Data>");
                    if (m.Success) list.Add((e.TimeCreated ?? DateTime.MinValue, long.Parse(m.Groups[1].Value) / 1000.0));
                }
            }
            catch { }
            return list;
        }

        public static List<DiskHealth> Disks()
        {
            var list = new List<DiskHealth>();
            try
            {
                using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, HealthStatus, Size FROM MSFT_PhysicalDisk");
                foreach (ManagementObject o in s.Get())
                {
                    int media = Convert.ToInt32(o["MediaType"] ?? 0), bus = Convert.ToInt32(o["BusType"] ?? 0), health = Convert.ToInt32(o["HealthStatus"] ?? 5);
                    list.Add(new DiskHealth
                    {
                        Name = Convert.ToString(o["FriendlyName"]), Size = Convert.ToInt64(o["Size"] ?? 0L),
                        Media = media == 4 ? (bus == 17 ? "NVMe SSD" : "SSD") : media == 3 ? "Hard drive" : bus == 7 ? "USB drive" : "Drive",
                        Bus = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : "",
                        Health = health == 0 ? "Healthy" : health == 1 ? "Warning" : health == 2 ? "Unhealthy" : "Unknown",
                        Ok = health == 0,
                    });
                }
            }
            catch { }
            return list;
        }
    }

    // ======================= rescue center =======================
    public sealed class Backup { public string File, Key; public DateTime Date; public long Size; public bool Machine; }

    public static class Rescue
    {
        public static List<Backup> List()
        {
            var list = new List<Backup>();
            if (!Directory.Exists(Elevated.BackupDir)) return list;
            foreach (var f in Directory.GetFiles(Elevated.BackupDir, "*.reg").OrderByDescending(x => x))
            {
                try
                {
                    string key = "";
                    using (var r = new StreamReader(f, true))
                        for (int i = 0; i < 6 && key == ""; i++) { var line = r.ReadLine(); if (line == null) break; if (line.StartsWith("[")) key = line.Trim('[', ']'); }
                    list.Add(new Backup { File = f, Key = key, Date = File.GetLastWriteTime(f), Size = new FileInfo(f).Length, Machine = key.StartsWith("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase) });
                }
                catch { }
            }
            return list;
        }

        /// <summary>Checks a backup before it's imported: it must be one of ours, and only touch keys Super PC is allowed to change.</summary>
        public static bool Valid(string file, out bool machine)
        {
            machine = false;
            try
            {
                if (!Fs.IsInside(file, Elevated.BackupDir) || !file.EndsWith(".reg", StringComparison.OrdinalIgnoreCase)) return false;
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return false;
                var lines = File.ReadAllLines(file);
                if (lines.Length == 0 || !lines[0].Contains("Windows Registry Editor Version 5.00")) return false;
                var startupKeys = Startup.Locations.Where(l => l.Machine).Select(l => l.Key.ToLowerInvariant()).ToList();
                foreach (var l in lines.Where(x => x.StartsWith("[")))
                {
                    var k = l.Trim('[', ']', '-').Trim();
                    if (k.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!k.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase)) return false;
                    machine = true;
                    var rel = k.Substring(@"HKEY_LOCAL_MACHINE\".Length);
                    if (!Elevated.AllowedRegKey(rel) && !startupKeys.Any(s => rel.ToLowerInvariant() == s)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        public static bool ImportUser(string file)
        {
            if (!Valid(file, out var machine) || machine) return false;
            return Sys.Run(Sys.SystemTool("reg.exe"), $"import \"{file}\"", 60000).code == 0;
        }
    }

    // ======================= win fix =======================
    public sealed class WinFix { public string Id, Title, Detail, Glyph; public bool Admin; public Risk Risk; public string After; }

    public static class Fixes
    {
        public static readonly WinFix[] All =
        {
            new WinFix { Id = "explorer", Title = "Restart File Explorer", Detail = "Fixes a frozen taskbar, Start menu or desktop.", Glyph = "", Risk = Risk.Care, After = "Your open folder windows close. Your files and apps aren't touched." },
            new WinFix { Id = "icons", Title = "Rebuild icon cache", Detail = "Fixes blank or wrong icons.", Glyph = "" },
            new WinFix { Id = "store", Title = "Reset Microsoft Store cache", Detail = "Fixes Store apps that won't download or update.", Glyph = "" },
            new WinFix { Id = "dns", Title = "Flush DNS cache", Detail = "Fixes sites that won't load after a network change.", Glyph = "" },
            new WinFix { Id = "chkdsk", Title = "Check disk for errors", Detail = "Scans the system drive without a restart (admin).", Glyph = "", Admin = true },
            new WinFix { Id = "dism-repair", Title = "Repair the Windows image", Detail = "DISM downloads healthy copies of damaged system files (admin, slow).", Glyph = "", Admin = true },
            new WinFix { Id = "sfc", Title = "Repair system files", Detail = "System File Checker restores protected Windows files (admin, slow).", Glyph = "", Admin = true },
            new WinFix { Id = "wu-reset", Title = "Fix Windows Update", Detail = "Stops update services, clears the download cache, starts them again (admin).", Glyph = "", Admin = true, Risk = Risk.Care, After = "Updates that were half downloaded start again from zero." },
            new WinFix { Id = "spooler", Title = "Clear stuck print jobs", Detail = "Empties the print queue and restarts the print spooler (admin).", Glyph = "", Admin = true, Risk = Risk.Final, After = "Documents waiting to print are removed. Print them again afterwards." },
            new WinFix { Id = "winsock", Title = "Reset network stack", Detail = "Fixes stubborn connection problems. Restart needed (admin).", Glyph = "", Admin = true, Risk = Risk.Care, After = "VPNs and special network software may need setting up again. Restart needed." },
        };

        public static void RestartExplorer()
        {
            var me = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcessesByName("explorer")) { try { if (p.SessionId == me) p.Kill(); } catch { } finally { p.Dispose(); } }
            System.Threading.Thread.Sleep(1500);
            if (Process.GetProcessesByName("explorer").Length == 0) Process.Start(Path.Combine(Fs.Windows, "explorer.exe"));
        }

        public static void ResetStore()
        {
            try { Process.Start(new ProcessStartInfo(Sys.SystemTool("wsreset.exe")) { UseShellExecute = true }); } catch { }
        }

        // ---- auto shutdown ----
        public static DateTime? ShutdownAt;
        public static bool ScheduleShutdown(int minutes)
        {
            var ok = Sys.Run(Sys.SystemTool("shutdown.exe"), $"/s /t {minutes * 60} /c \"Super PC scheduled shutdown\"", 15000).code == 0;
            ShutdownAt = ok ? DateTime.Now.AddMinutes(minutes) : (DateTime?)null;
            return ok;
        }
        public static void CancelShutdown() { Sys.Run(Sys.SystemTool("shutdown.exe"), "/a", 15000); ShutdownAt = null; }
    }
}
