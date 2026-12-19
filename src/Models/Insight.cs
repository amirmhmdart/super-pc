using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using SuperPC.Core;

// "Why is my PC like this?" — reads Windows' own event logs (no admin needed, nothing is changed) and explains them.

namespace SuperPC.Models
{
    internal static class Events
    {
        /// <summary>Matching events, newest first. An unreadable log gives an empty list.</summary>
        public static List<(DateTime when, int id, XElement xml)> Read(string log, string provider, int[] ids, int days, int max = 2000)
        {
            var list = new List<(DateTime, int, XElement)>();
            try
            {
                var idq = string.Join(" or ", ids.Select(i => "EventID=" + i));
                var q = new EventLogQuery(log, PathType.LogName,
                    $"*[System[Provider[@Name='{provider}'] and ({idq}) and TimeCreated[timediff(@SystemTime) <= {days * 86400000L}]]]") { ReverseDirection = true };
                using var r = new EventLogReader(q);
                while (list.Count < max)
                {
                    using var e = r.ReadEvent();
                    if (e == null) break;
                    try { list.Add((e.TimeCreated ?? DateTime.MinValue, e.Id, XElement.Parse(e.ToXml()))); } catch { }
                }
            }
            catch { }
            return list;
        }

        public static List<string> Data(XElement e) => e.Descendants().Where(x => x.Name.LocalName == "Data").Select(x => x.Value).ToList();
        public static string Named(XElement e, string name) => e.Descendants().FirstOrDefault(x => x.Name.LocalName == "Data" && (string)x.Attribute("Name") == name)?.Value ?? "";
        public static string At(List<string> d, int i) => i < d.Count ? d[i] ?? "" : "";
    }

    // ======================= crash doctor =======================
    public enum CrashKind { BlueScreen, PowerLoss, ForcedOff, App, Hang }

    public sealed class CrashItem
    {
        public CrashKind Kind;
        public string Title, What, Next, Code, Module, Path;
        public List<DateTime> Times = new List<DateTime>();
        public List<string> Notes = new List<string>();
        public string Link, LinkLabel;
        public DateTime Last => Times.Max();
        public DateTime First => Times.Min();
        public bool Serious => Kind == CrashKind.BlueScreen || (Kind == CrashKind.PowerLoss && Times.Count >= 3);
    }

    public static class CrashDoctor
    {
        static readonly Dictionary<uint, (string name, string what, string next)> Stops = new Dictionary<uint, (string, string, string)>
        {
            [0x0A] = ("IRQL_NOT_LESS_OR_EQUAL", "A driver touched memory it shouldn't have.", "Update your drivers from Windows Update › Optional updates, starting with graphics and network."),
            [0xD1] = ("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "A driver touched memory it shouldn't have, often a network driver.", "Update your network and graphics drivers, or remove the newest driver."),
            [0x1A] = ("MEMORY_MANAGEMENT", "Windows found damaged data in memory. Faulty RAM or an unstable memory overclock can cause it.", "Run Windows Memory Diagnostic, and turn off any XMP or EXPO memory profile to test."),
            [0x1E] = ("KMODE_EXCEPTION_NOT_HANDLED", "A driver or Windows component hit an error it couldn't handle.", "Update your drivers, and undo whatever was installed just before it started."),
            [0x3B] = ("SYSTEM_SERVICE_EXCEPTION", "A driver or Windows component failed, often graphics related.", "Update your graphics driver, then install pending Windows updates."),
            [0x50] = ("PAGE_FAULT_IN_NONPAGED_AREA", "Windows looked for data in memory that wasn't there. Drivers, security software or faulty RAM can cause it.", "Run Windows Memory Diagnostic, then update your drivers."),
            [0x7A] = ("KERNEL_DATA_INPAGE_ERROR", "Windows couldn't read its own data from the disk.", "Back up your files first. Then check the disk in Toolbox › System info and Win Fix › Check disk."),
            [0x7B] = ("INACCESSIBLE_BOOT_DEVICE", "Windows couldn't reach the disk it starts from.", "Back up your files, then check the disk and its cable."),
            [0x7E] = ("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "A driver hit an error it couldn't handle.", "Update or remove the newest driver."),
            [0x9F] = ("DRIVER_POWER_STATE_FAILURE", "A device didn't wake up or go to sleep properly.", "Update the drivers for graphics, Wi-Fi and USB devices. Unplug USB devices you don't need to test."),
            [0xA0] = ("INTERNAL_POWER_ERROR", "Windows failed while changing power state.", "Install Windows updates and your PC maker's firmware updates."),
            [0xC2] = ("BAD_POOL_CALLER", "A driver used memory the wrong way.", "Update your drivers, starting with the newest one."),
            [0xC5] = ("DRIVER_CORRUPTED_EXPOOL", "A driver damaged Windows' memory.", "Update your drivers, starting with the newest one."),
            [0xEF] = ("CRITICAL_PROCESS_DIED", "A program Windows can't run without stopped.", "Run Win Fix › Repair the Windows image, then Repair system files."),
            [0xF4] = ("CRITICAL_OBJECT_TERMINATION", "A program Windows can't run without stopped, sometimes because the disk dropped out.", "Back up your files, then check the disk in Toolbox › System info."),
            [0x101] = ("CLOCK_WATCHDOG_TIMEOUT", "A processor core stopped responding. Overclocking or unstable voltage is a common cause.", "Return the BIOS to default settings and update it."),
            [0x116] = ("VIDEO_TDR_FAILURE", "The graphics card stopped responding and couldn't recover.", "Update or reinstall the graphics driver, remove any GPU overclock and check for overheating."),
            [0x117] = ("VIDEO_TDR_TIMEOUT_DETECTED", "The graphics card stopped responding for a moment.", "Update or reinstall the graphics driver."),
            [0x119] = ("VIDEO_SCHEDULER_INTERNAL_ERROR", "The graphics driver failed.", "Update or reinstall the graphics driver."),
            [0x124] = ("WHEA_UNCORRECTABLE_ERROR", "The hardware itself reported an error, usually the processor, memory or power.", "Return the BIOS to default settings, then check cooling and the power supply."),
            [0x133] = ("DPC_WATCHDOG_VIOLATION", "A driver took too long, often for a disk or SSD.", "Update your SSD firmware, and your storage and graphics drivers."),
            [0x139] = ("KERNEL_SECURITY_CHECK_FAILURE", "Windows found damaged data and stopped to protect itself.", "Update your drivers, then run Windows Memory Diagnostic."),
            [0x154] = ("UNEXPECTED_STORE_EXCEPTION", "Windows had trouble with stored memory, often because of the disk.", "Back up your files, then check the disk in Toolbox › System info."),
        };

        static readonly Dictionary<string, string> AppCodes = new Dictionary<string, string>
        {
            ["c0000005"] = "It tried to use memory it wasn't allowed to: usually a bug in the app or one of its add-ons.",
            ["c0000409"] = "It found its own data damaged and stopped itself for safety.",
            ["c0000374"] = "It damaged its own memory: usually a bug in the app.",
            ["c0000420"] = "It failed one of its own internal checks.",
            ["80000003"] = "It stopped itself on purpose after an internal check failed.",
            ["e0434352"] = "It hit an error it didn't handle (a .NET app).",
            ["c06d007e"] = "A file it needs is missing.", ["c0000135"] = "A file it needs is missing.",
            ["c00000fd"] = "It ran out of working space because of a bug.",
            ["c0000006"] = "Windows couldn't read the app's files from the disk.",
        };

        static string AppNext(string module, string code, bool system)
        {
            var m = (module ?? "").ToLowerInvariant();
            if (Regex.IsMatch(m, @"^(nv|ati|amd|igd|igc|ig\d)")) return "The graphics driver was involved. Update or reinstall it.";
            if (code == "c0000006") return "Check the disk in Toolbox › System info, and back up your files.";
            if (system) return "Part of Windows. If it keeps happening, run Win Fix › Repair the Windows image, then Repair system files.";
            return "Update the app. If it keeps crashing, uninstall it and install it again.";
        }

        static uint ParseCode(string s)
        {
            var m = Regex.Match(s ?? "", @"0x([0-9a-fA-F]+)");
            return m.Success && uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, null, out var v) ? v : 0;
        }

        public static List<CrashItem> Scan(int days = 60)
        {
            var list = new List<CrashItem>();
            var blue = new List<(DateTime when, uint code)>();
            var power = new List<DateTime>(); var forced = new List<DateTime>();

            // Blue screens, as reported after the restart
            foreach (var (when, _, xml) in Events.Read("System", "Microsoft-Windows-WER-SystemErrorReporting", new[] { 1001 }, days))
            {
                var code = ParseCode(Events.At(Events.Data(xml), 0));
                if (code != 0) blue.Add((when, code));
            }
            // "The system rebooted without cleanly shutting down first"
            foreach (var (when, _, xml) in Events.Read("System", "Microsoft-Windows-Kernel-Power", new[] { 41 }, days))
            {
                uint.TryParse(Events.Named(xml, "BugcheckCode"), out var code);
                if (code != 0) { if (!blue.Any(b => b.code == code && Math.Abs((b.when - when).TotalMinutes) < 15)) blue.Add((when, code)); }
                else if (blue.Any(b => Math.Abs((b.when - when).TotalMinutes) < 15)) { }
                else if ((ulong.TryParse(Events.Named(xml, "PowerButtonTimestamp"), out var pb) && pb != 0) || Events.Named(xml, "LongPowerButtonPressDetected") == "true") forced.Add(when);
                else power.Add(when);
            }

            foreach (var g in blue.GroupBy(b => b.code))
            {
                Stops.TryGetValue(g.Key, out var s);
                bool known = !string.IsNullOrEmpty(s.name);
                list.Add(new CrashItem
                {
                    Kind = CrashKind.BlueScreen, Code = $"0x{g.Key:X}" + (known ? " " + s.name : ""), Title = "Blue screen",
                    What = known ? s.what : "Windows stopped because of a serious error.",
                    Next = known ? s.next : "Install Windows updates and driver updates, and undo whatever was installed just before it started.",
                    Times = g.Select(x => x.when).ToList(), Link = "ms-settings:windowsupdate-optionalupdates", LinkLabel = "Driver updates",
                });
            }

            if (power.Count > 0)
            {
                var it = new CrashItem
                {
                    Kind = CrashKind.PowerLoss, Title = "The PC lost power or froze", Times = power,
                    What = "Windows was cut off without shutting down, and it recorded no error of its own. That points to power rather than an app: a power cut, the switch at the wall or on the power supply, a reset button, or a complete freeze.",
                    Next = "If you switch the PC off at the wall, shut Windows down first. If it happens by itself while you're using it, check for overheating and have the power supply tested.",
                };
                int longGaps = 0;
                // Event 6008 says when Windows was last known to be running.
                foreach (var (when, _, xml) in Events.Read("System", "EventLog", new[] { 6008 }, days))
                {
                    if (!power.Any(p => Math.Abs((p - when).TotalMinutes) < 15)) continue;
                    var d = Events.Data(xml);
                    var text = Regex.Replace(Events.At(d, 1) + " " + Events.At(d, 0), @"[\u200e\u200f\u202a-\u202e]", "");
                    if (!DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var alive) || alive > when) continue;
                    if ((when - alive).TotalHours >= 1) longGaps++;
                    it.Notes.Add($"Last running {alive.Show("d MMM HH:mm")}. Started again {when.Show("d MMM HH:mm")}.");
                }
                // Someone whose PC crashes mid-use switches it straight back on. Hours in between look like the power being cut after use.
                if (it.Notes.Count >= 2 && longGaps * 2 > it.Notes.Count)
                {
                    it.Title = "The PC lost power without shutting down";
                    it.What = $"Windows was cut off without shutting down, and it recorded no error of its own. {(longGaps == power.Count ? "Every time" : "Most times")} the PC then stayed off for an hour or more. That looks like the power being cut, or switched off at the wall, rather than a crash while you were using it.";
                    it.Next = "Shut Windows down from the Start menu before switching off the power. Cutting it can damage files and drives. If nobody switched it off, have the power supply and the wall socket checked.";
                }
                list.Add(it);
            }
            if (forced.Count > 0)
                list.Add(new CrashItem
                {
                    Kind = CrashKind.ForcedOff, Title = "Switched off with the power button", Times = forced,
                    What = "The power button was held down until the PC went off. Windows doesn't get to save anything when that happens.",
                    Next = "If you did it because the PC froze, look at what else happened on those days in PC Timeline.",
                });

            // Apps
            var apps = new List<(DateTime when, bool hang, string exe, string module, string code, string path)>();
            foreach (var (when, _, xml) in Events.Read("Application", "Application Error", new[] { 1000 }, days))
            {
                var d = Events.Data(xml);
                apps.Add((when, false, Events.At(d, 0), Events.At(d, 3), Events.At(d, 6).ToLowerInvariant().Replace("0x", ""), Events.At(d, 10)));
            }
            foreach (var (when, _, xml) in Events.Read("Application", "Application Hang", new[] { 1002 }, days))
            {
                var d = Events.Data(xml);
                apps.Add((when, true, Events.At(d, 0), "", "", Events.At(d, 5)));
            }
            foreach (var g in apps.Where(a => a.exe != "").GroupBy(a => (a.hang, a.exe.ToLowerInvariant())))
            {
                var last = g.OrderByDescending(x => x.when).First();
                var path = System.IO.Path.IsPathRooted(last.path) ? last.path : null;
                bool system = path != null && Fs.IsInside(path, Fs.Windows);
                // "svchost.exe_UserDataSvc" names the service inside the host.
                var name = last.exe.IndexOf(".exe_", StringComparison.OrdinalIgnoreCase) is int i && i > 0 ? last.exe.Substring(i + 5) + " (Windows service)" : FriendlyName(path, last.exe);
                list.Add(new CrashItem
                {
                    Kind = g.Key.hang ? CrashKind.Hang : CrashKind.App, Title = name + (g.Key.hang ? " stopped responding" : " crashed"), Path = path,
                    Module = last.module, Code = last.code,
                    What = g.Key.hang ? "It stopped answering Windows and was closed." : AppCodes.TryGetValue(last.code, out var w) ? w : "It closed because of an error it couldn't handle.",
                    Next = AppNext(last.module, last.code, system), Times = g.Select(x => x.when).ToList(),
                });
            }
            return list.OrderByDescending(c => c.Serious).ThenBy(c => c.Kind == CrashKind.App || c.Kind == CrashKind.Hang).ThenByDescending(c => c.Times.Count).ThenByDescending(c => c.Last).ToList();
        }

        static string FriendlyName(string path, string exe)
        {
            try { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(d) && d.Length < 60) return d.Trim(); } catch { }
            return System.IO.Path.GetFileNameWithoutExtension(exe);
        }
    }

    // ======================= timeline =======================
    public enum EventKind { Installed, Removed, Update, UpdateFailed, Driver, Crash, Power, SuperPC }

    public sealed class TimelineItem
    {
        public DateTime When; public bool DateOnly; public EventKind Kind; public string Title, Detail = "";
        public bool Problem => Kind == EventKind.Crash || Kind == EventKind.Power || Kind == EventKind.UpdateFailed;
        public bool Change => Kind == EventKind.Installed || Kind == EventKind.Removed || Kind == EventKind.Update || Kind == EventKind.Driver;
    }

    public static class Timeline
    {
        static string Clean(string title)
        {
            var m = Regex.Match(title, @"^9[A-Z0-9]{11}-(.+)$");
            if (!m.Success) return title;
            var n = m.Groups[1].Value; int dot = n.IndexOf('.');
            return dot > 0 && dot < n.Length - 1 ? n.Substring(dot + 1) : n;
        }
        static bool IsStore(string t) => Regex.IsMatch(t, @"^9[A-Z0-9]{11}-");
        static bool IsDriver(string t) => Regex.IsMatch(t, @" - (Display|Net|System|HIDClass|USB|USBDevice|Bluetooth|SoftwareComponent|Extension|Firmware|MEDIA|AudioProcessingObject|Biometric|Camera|Image|Monitor|Ports|SCSIAdapter|HDC|Printer|Sensor) - ", RegexOptions.IgnoreCase)
                                               || Regex.IsMatch(t, @"driver update", RegexOptions.IgnoreCase);
        static bool IsNoise(string t) => t.IndexOf("KB2267602", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("Security Intelligence", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Everything that changed or went wrong in the last days, newest first.</summary>
        public static List<TimelineItem> Build(List<CrashItem> crashes, int days = 60)
        {
            var list = new List<TimelineItem>();
            var from = DateTime.Now.AddDays(-days);

            var wu = Events.Read("System", "Microsoft-Windows-WindowsUpdateClient", new[] { 19, 20 }, days);
            var store = new List<(DateTime when, string name)>();
            var failed = new List<(DateTime when, string name)>();
            foreach (var (when, id, xml) in wu)
            {
                var title = Events.Named(xml, "updateTitle");
                if (title == "" || IsNoise(title)) continue;
                if (id == 20) { failed.Add((when, Clean(title))); continue; }
                if (IsStore(title)) { store.Add((when, Clean(title))); continue; }
                list.Add(new TimelineItem { When = when, Kind = IsDriver(title) ? EventKind.Driver : EventKind.Update, Title = title });
            }
            foreach (var g in store.GroupBy(s => s.when.Date)) list.Add(Group(g.Select(x => (x.when, x.name)).ToList(), EventKind.Update, "Store app updated", "Store apps updated"));
            foreach (var g in failed.GroupBy(s => s.when.Date)) list.Add(Group(g.Select(x => (x.when, x.name)).ToList(), EventKind.UpdateFailed, "update failed to install", "updates failed to install"));

            // Windows Installer: 1033 installed, 1034 removed (fourth value = result, 0 is success)
            var msi = Events.Read("Application", "MsiInstaller", new[] { 1033, 1034 }, days)
                .Select(e => (e.when, e.id, d: Events.Data(e.xml))).Where(e => Events.At(e.d, 3) == "0" && Events.At(e.d, 0) != "").ToList();
            foreach (var g in msi.GroupBy(e => (e.when.Date, e.when.Hour, e.id)))
            {
                var items = g.Select(x => (x.when, Events.At(x.d, 0))).ToList();
                var kind = g.Key.id == 1033 ? EventKind.Installed : EventKind.Removed;
                if (items.Select(i => i.Item2).Distinct().Count() > 3) list.Add(Group(items, kind, "component", g.Key.id == 1033 ? "components installed" : "components removed"));
                else foreach (var i in items.GroupBy(x => x.Item2)) list.Add(new TimelineItem { When = i.First().when, Kind = kind, Title = i.Key, Detail = kind == EventKind.Installed ? "Installed or updated" : "Removed" });
            }

            // Everything else writes its install date to the registry (a date, no time)
            var msiNames = new HashSet<string>(msi.Select(m => m.when.Date.ToString("yyyyMMdd") + Events.At(m.d, 0)), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (hive, path) in new[] { (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall") })
            {
                try
                {
                    using var root = hive.OpenSubKey(path); if (root == null) continue;
                    foreach (var sub in root.GetSubKeyNames())
                    {
                        using var k = root.OpenSubKey(sub);
                        if (k == null || !(k.GetValue("DisplayName") is string name) || name == "" || (k.GetValue("SystemComponent") is int sc && sc == 1)) continue;
                        if (!DateTime.TryParseExact(Convert.ToString(k.GetValue("InstallDate")), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date < from.Date || date > DateTime.Today) continue;
                        var key = date.ToString("yyyyMMdd") + name;
                        if (msiNames.Contains(key) || !seen.Add(key)) continue;
                        list.Add(new TimelineItem { When = date, DateOnly = true, Kind = EventKind.Installed, Title = name, Detail = "Installed or updated" });
                    }
                }
                catch { }
            }

            foreach (var c in crashes)
            {
                bool app = c.Kind == CrashKind.App || c.Kind == CrashKind.Hang;
                // An app that crashes over and over is one line a day.
                foreach (var g in c.Times.Where(t => t >= from).GroupBy(t => t.Date))
                    list.Add(new TimelineItem { When = g.Max(), Kind = c.Kind == CrashKind.PowerLoss || c.Kind == CrashKind.ForcedOff ? EventKind.Power : EventKind.Crash, Title = c.Title + (g.Count() > 1 ? $" {g.Count()} times" : ""), Detail = app ? "" : c.Code ?? "" });
            }
            foreach (var h in Prefs.Shared.History.Where(h => h.Date >= from))
                list.Add(new TimelineItem { When = h.Date, Kind = EventKind.SuperPC, Title = "Super PC: " + h.Action, Detail = h.Bytes > 0 ? Fmt.Bytes(h.Bytes) : "" });

            return list.OrderByDescending(i => i.When.Date).ThenBy(i => i.DateOnly).ThenByDescending(i => i.When).ToList();
        }

        static TimelineItem Group(List<(DateTime when, string name)> items, EventKind kind, string one, string many)
        {
            var names = items.Select(i => i.name).Distinct().ToList();
            return new TimelineItem { When = items.Max(i => i.when), Kind = kind, Title = Fmt.Plural(names.Count, one, many), Detail = string.Join(", ", names.Take(4)) + (names.Count > 4 ? $" and {names.Count - 4} more" : "") };
        }

        /// <summary>What changed in the three days before something first went wrong. A coincidence is always possible, so the UI says so.</summary>
        public static List<TimelineItem> Before(List<TimelineItem> all, DateTime first) =>
            all.Where(i => i.Change && (i.DateOnly ? i.When.Date >= first.Date.AddDays(-3) && i.When.Date < first.Date : i.When >= first.AddDays(-3) && i.When < first)).ToList();
    }
}
