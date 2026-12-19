using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SuperPC.Core;

namespace SuperPC.Models
{
    // ======================= sleeping apps =======================
    public sealed class SleepCandidate { public string Process, Name, Path; public long Memory; public bool Chosen, Asleep; }

    /// <summary>Puts background apps you picked into Windows' own Efficiency mode (EcoQoS + idle priority) and takes them out
    /// the moment you switch to them. Nothing is closed, paused or disabled, and quitting Super PC puts everything back.</summary>
    public static class Sleeper
    {
        [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version, Control, State; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessInformation(IntPtr h, int cls, ref Throttle info, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessInformation(IntPtr h, int cls, ref Throttle info, int size);
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        delegate bool EnumProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        sealed class Was { public DateTime Start; public ProcessPriorityClass Priority; public Throttle Throttle; }
        static readonly Dictionary<int, Was> Asleep = new Dictionary<int, Was>();
        static readonly object Gate = new object();
        static WinEventProc _proc; // kept alive for the hook

        public static int Count { get { lock (Gate) return Asleep.Count; } }

        /// <summary>Call once from the UI thread: wakes an app as soon as it comes to the front.</summary>
        public static void Start()
        {
            if (_proc != null) return;
            _proc = (h, ev, hwnd, o, c, t, tm) => { if (Prefs.Shared.SleepApps.Count > 0) System.Threading.Tasks.Task.Run(() => WakeFront(hwnd)); };
            SetWinEventHook(3, 3, IntPtr.Zero, _proc, 0, 0, 2); // EVENT_SYSTEM_FOREGROUND, skip our own windows
        }

        static string FrontName(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            GetWindowThreadProcessId(hwnd, out var pid);
            var name = NameOf(pid);
            if (!string.Equals(name, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return name;
            // Store apps live inside a host window: the real app owns a child window.
            string inner = null;
            EnumChildWindows(hwnd, (h, p) => { GetWindowThreadProcessId(h, out var c); if (c != pid) { inner = NameOf(c); return false; } return true; }, IntPtr.Zero);
            return inner ?? name;
        }
        static string NameOf(int pid) { try { using var p = Process.GetProcessById(pid); return p.ProcessName; } catch { return null; } }

        static void WakeFront(IntPtr hwnd) { var n = FrontName(hwnd); if (n != null) Wake(n); }

        /// <summary>Every 30 s: puts the chosen apps to sleep, except the one in front.</summary>
        public static void Sweep()
        {
            var names = Prefs.Shared.SleepApps.ToList();
            if (names.Count == 0 && Count == 0) return;
            var front = FrontName(GetForegroundWindow());
            foreach (var n in names)
                if (!string.Equals(n, front, StringComparison.OrdinalIgnoreCase)) Sleep(n);
            lock (Gate)
                foreach (var id in Asleep.Keys.ToList()) { try { using var p = Process.GetProcessById(id); if (p.StartTime != Asleep[id].Start) Asleep.Remove(id); } catch { Asleep.Remove(id); } }
        }

        public static int Sleep(string name)
        {
            int n = 0;
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    lock (Gate)
                    {
                        if (Asleep.TryGetValue(p.Id, out var w) && w.Start == p.StartTime) { n++; continue; }
                        var was = new Was { Start = p.StartTime, Priority = p.PriorityClass, Throttle = new Throttle { Version = 1 } };
                        GetProcessInformation(p.Handle, 4, ref was.Throttle, 12);
                        was.Throttle.Version = 1;
                        // Already exactly how we leave things: a previous Super PC ended without cleaning up. Normal is the right state to go back to.
                        if (was.Priority == ProcessPriorityClass.Idle && (was.Throttle.State & 1) != 0) { was.Priority = ProcessPriorityClass.Normal; was.Throttle.Control = was.Throttle.State = 0; }
                        var eco = new Throttle { Version = 1, Control = 1, State = 1 };
                        if (!SetProcessInformation(p.Handle, 4, ref eco, 12)) continue;
                        Asleep[p.Id] = was;
                        p.PriorityClass = ProcessPriorityClass.Idle;
                        n++;
                    }
                }
                catch { } // runs as admin or has just closed
                finally { p.Dispose(); }
            }
            return n;
        }

        public static void Wake(string name)
        {
            lock (Gate) if (Asleep.Count == 0) return;
            foreach (var p in Process.GetProcessesByName(name)) { Restore(p); p.Dispose(); }
        }

        static void Restore(Process p)
        {
            lock (Gate)
            {
                try
                {
                    if (!Asleep.TryGetValue(p.Id, out var w)) return;
                    Asleep.Remove(p.Id);
                    if (w.Start != p.StartTime) return;
                    SetProcessInformation(p.Handle, 4, ref w.Throttle, 12);
                    p.PriorityClass = w.Priority;
                }
                catch { }
            }
        }

        public static void WakeAll()
        {
            List<int> ids; lock (Gate) ids = Asleep.Keys.ToList();
            foreach (var id in ids) { try { using var p = Process.GetProcessById(id); Restore(p); } catch { } }
            lock (Gate) Asleep.Clear();
        }

        public static void Choose(string name, bool on)
        {
            var P = Prefs.Shared;
            P.SleepApps = P.SleepApps.Where(x => !x.Equals(name, StringComparison.OrdinalIgnoreCase)).Concat(on ? new[] { name } : new string[0]).ToList();
            P.Save();
            if (on) Sweep(); else Wake(name);
        }

        /// <summary>Apps of yours running right now that are safe to slow down: never Windows itself, security software or Super PC.</summary>
        public static List<SleepCandidate> Candidates()
        {
            var map = new Dictionary<string, SleepCandidate>(StringComparer.OrdinalIgnoreCase);
            int session = Process.GetCurrentProcess().SessionId, me = Process.GetCurrentProcess().Id;
            var chosen = new HashSet<string>(Prefs.Shared.SleepApps, StringComparer.OrdinalIgnoreCase);
            HashSet<int> asleep; lock (Gate) asleep = new HashSet<int>(Asleep.Keys);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.SessionId != session || p.Id == me || p.Id <= 4) continue;
                    if (!map.TryGetValue(p.ProcessName, out var c))
                    {
                        var path = p.MainModule?.FileName; // throws for admin and protected processes: leave those alone
                        if (string.IsNullOrEmpty(path) || Fs.IsInside(path, Fs.Windows)) continue;
                        var v = p.MainModule.FileVersionInfo;
                        if (ThirdParty.IsSecurity(p.ProcessName + " " + v.CompanyName + " " + v.FileDescription)) continue;
                        map[p.ProcessName] = c = new SleepCandidate { Process = p.ProcessName, Path = path, Name = string.IsNullOrWhiteSpace(v.FileDescription) ? p.ProcessName : v.FileDescription.Trim(), Chosen = chosen.Contains(p.ProcessName) };
                    }
                    c.Memory += p.PrivateMemorySize64; c.Asleep |= asleep.Contains(p.Id);
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (var n in chosen) if (!map.ContainsKey(n)) map[n] = new SleepCandidate { Process = n, Name = n, Chosen = true };
            return map.Values.Where(c => c.Chosen || c.Memory > 40_000_000).OrderByDescending(c => c.Chosen).ThenByDescending(c => c.Memory).Take(30).ToList();
        }
    }

    // ======================= services and scheduled tasks =======================
    public static class ThirdParty
    {
        public static bool IsSecurity(string s) => Regex.IsMatch(s ?? "", @"avast|avg\b|avira|kaspersky|bitdefender|\beset\b|norton|symantec|mcafee|malwarebytes|sophos|trend micro|crowdstrike|sentinelone|f-secure|webroot|comodo|antivirus|defender|firewall", RegexOptions.IgnoreCase);
        public static bool IsMicrosoft(string company) => (company ?? "").IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
        /// <summary>Helpers that graphics cards and controllers need. Some carry the driver kit's company name instead of their own.</summary>
        public static bool IsDriverHelper(string s) => Regex.IsMatch(s ?? "", @"nvidia|nvcontainer|advanced micro devices|amd external|intel corporation|realtek|DDK provider|WDK", RegexOptions.IgnoreCase);
        public static string Company(string exe) { try { return FileVersionInfo.GetVersionInfo(exe).CompanyName?.Trim() ?? ""; } catch { return ""; } }
    }

    public sealed class ServiceItem { public string Name, Display, Path, Company; public bool Auto, Delayed, Running; }

    /// <summary>Other companies' services that start with Windows. "Off" means Manual, not Disabled, so the app can still start its own service when it needs it.</summary>
    public static class Services
    {
        const string Root = @"SYSTEM\CurrentControlSet\Services\";

        /// <summary>Reads one service and returns it only if Super PC may change it. The admin helper uses this same check.</summary>
        public static ServiceItem Get(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '"', '\\', '/', '\r', '\n' }) >= 0) return null;
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(Root + name);
                if (k == null || !(k.GetValue("Type") is int type) || (type & 0x30) == 0 || !(k.GetValue("Start") is int start) || (start != 2 && start != 3)) return null;
                var exe = Startup.ExeFromCommand(k.GetValue("ImagePath") as string);
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe) || Fs.IsInside(exe, Fs.Windows)) return null; // Windows itself, and drivers such as graphics
                var company = ThirdParty.Company(exe);
                if (ThirdParty.IsMicrosoft(company) || ThirdParty.IsSecurity(name + " " + company + " " + exe) || ThirdParty.IsDriverHelper(name + " " + company + " " + exe)) return null;
                return new ServiceItem { Name = name, Display = name, Path = exe, Company = company, Auto = start == 2, Delayed = k.GetValue("DelayedAutostart") is int d && d == 1 };
            }
            catch { return null; }
        }

        public static List<ServiceItem> Scan()
        {
            var list = new List<ServiceItem>();
            var ours = new HashSet<string>(Prefs.Shared.ServiceBackups.Select(b => b.Name), StringComparer.OrdinalIgnoreCase);
            ServiceController[] all; try { all = ServiceController.GetServices(); } catch { return list; }
            foreach (var sc in all)
            {
                using (sc)
                {
                    var s = Get(sc.ServiceName);
                    if (s == null || (!s.Auto && !ours.Contains(s.Name))) continue; // started on demand: nothing to gain
                    try { s.Display = sc.DisplayName; s.Running = sc.Status == ServiceControllerStatus.Running; } catch { }
                    list.Add(s);
                }
            }
            return list.OrderBy(s => s.Display).ToList();
        }

        /// <summary>Asks for admin and changes how the service starts. The old setting is remembered.</summary>
        public static async System.Threading.Tasks.Task<int> Set(ServiceItem s, bool on)
        {
            var P = Prefs.Shared;
            var saved = P.ServiceBackups.FirstOrDefault(b => b.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase));
            var mode = !on ? "manual" : (saved?.Delayed ?? s.Delayed) ? "delayed" : "auto";
            var r = await Elevated.RunAsync("service", s.Name, mode);
            if (r != 0) return r;
            if (!on && saved == null) P.ServiceBackups.Add(new ServiceBackup { Name = s.Name, Delayed = s.Delayed });
            if (on && saved != null) P.ServiceBackups.Remove(saved);
            P.Save();
            return 0;
        }

        /// <summary>Admin helper side. Checks the service again and accepts three fixed modes.</summary>
        public static int Apply(string[] a)
        {
            if (a.Length != 2) return 64;
            var mode = a[1] == "manual" ? "demand" : a[1] == "auto" ? "auto" : a[1] == "delayed" ? "delayed-auto" : null;
            if (mode == null || Get(a[0]) == null) return 64;
            return Sys.Run(Sys.SystemTool("sc.exe"), $"config \"{a[0]}\" start= {mode}", 30000).code == 0 ? 0 : 1;
        }
    }

    public sealed class TaskItem { public string Path, Name, Exe, Company, When; public bool Enabled, Updater, Promo; }

    /// <summary>Other companies' scheduled tasks. Everything under \Microsoft\ and Super PC's own task are left out.</summary>
    public static class SchedTasks
    {
        public static bool Allowed(string path) => path != null && Regex.IsMatch(path, @"^\\[^""\r\n]+$") && !path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)
                                                   && !path.StartsWith(@"\Super PC\", StringComparison.OrdinalIgnoreCase) && !path.EndsWith("\\");

        public static List<TaskItem> Scan()
        {
            var list = new List<TaskItem>();
            object svc = null;
            try
            {
                svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                dynamic s = svc; s.Connect();
                Walk(s.GetFolder("\\"), list);
            }
            catch { }
            finally { if (svc != null) Marshal.FinalReleaseComObject(svc); }
            return list.OrderByDescending(t => t.Enabled).ThenBy(t => t.Name).ToList();
        }

        static void Walk(dynamic folder, List<TaskItem> list)
        {
            foreach (dynamic t in folder.GetTasks(0))
            {
                try
                {
                    string path = t.Path;
                    if (!Allowed(path)) continue;
                    string exe = null;
                    foreach (dynamic a in t.Definition.Actions) if ((int)a.Type == 0) { exe = Startup.ExeFromCommand("\"" + ((string)a.Path ?? "").Trim('"') + "\""); break; }
                    if (string.IsNullOrEmpty(exe)) continue;
                    var company = ThirdParty.Company(exe);
                    if (ThirdParty.IsSecurity(path + " " + company)) continue;
                    var when = "On a schedule";
                    foreach (dynamic tr in t.Definition.Triggers) { int ty = (int)tr.Type; if (ty == 9) { when = "At sign-in"; break; } if (ty == 8) when = "When Windows starts"; }
                    var name = Regex.Replace((string)t.Name, @"[-_ ]?\{?[0-9A-Fa-f]{8}-[0-9A-Fa-f-]{27}\}?|[-_ ]?S-1-5-21-[\d-]+", "").Trim();
                    list.Add(new TaskItem { Path = path, Name = name == "" ? (string)t.Name : name, Exe = exe, Company = company, When = when, Enabled = t.Enabled, Updater = Regex.IsMatch(path, "updat", RegexOptions.IgnoreCase), Promo = Regex.IsMatch((string)t.Name, @"\d{4}sale|\bsale\b|\bpromo|black ?friday|special ?offer", RegexOptions.IgnoreCase) });
                }
                catch { }
            }
            foreach (dynamic f in folder.GetFolders(0)) { if ((string)f.Path != @"\Microsoft") Walk(f, list); }
        }

        static int Change(string path, bool on) => Sys.Run(Sys.SystemTool("schtasks.exe"), $"/Change /TN \"{path}\" /{(on ? "ENABLE" : "DISABLE")}", 30000).code;

        /// <summary>Tries as you first, because your own tasks don't need admin. Then asks for admin.</summary>
        public static async System.Threading.Tasks.Task<int> Set(TaskItem t, bool on)
        {
            if (!Allowed(t.Path)) return 64;
            if (await System.Threading.Tasks.Task.Run(() => Change(t.Path, on)) == 0) return 0;
            return await Elevated.RunAsync("task-toggle", t.Path, on ? "1" : "0");
        }

        /// <summary>Admin helper side: the task must exist and pass the same rules.</summary>
        public static int Apply(string[] a)
        {
            if (a.Length != 2 || (a[1] != "0" && a[1] != "1") || !Allowed(a[0])) return 64;
            if (!Scan().Any(t => t.Path == a[0])) return 64;
            return Change(a[0], a[1] == "1") == 0 ? 0 : 1;
        }
    }
}
