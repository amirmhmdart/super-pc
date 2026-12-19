using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SuperPC.Core;

namespace SuperPC.Models
{
    /// <summary>One pop-up. Go is the page its button opens. Id decides when the same news may be told again.</summary>
    public sealed class Notice
    {
        public string Id, Kind, Title, Text, Button, Go, Url;
        public double RestHours = 72;
        public bool Urgent, Example;
        public bool Stats; public int Score, Cpu, Mem; public double DiskUsed; public long DiskFree;
    }

    public sealed class NoticeKind { public string Id, Glyph, Title, Detail; public string[] Colors; }

    /// <summary>Decides what is worth a pop-up and when. Quiet by design: a daily limit, quiet hours, nothing during games or
    /// full-screen apps, nothing while Super PC's own window is in front, and the same news is never repeated straight away.</summary>
    public static class Notifier
    {
        public static readonly NoticeKind[] Kinds =
        {
            new NoticeKind { Id = "stats", Glyph = "\uE9D9", Colors = new[] { "#8B5CF6", "#EC4899" }, Title = "PC summary", Detail = "Your health score, disk, memory and CPU at a glance." },
            new NoticeKind { Id = "care", Glyph = "\uE787", Colors = new[] { "#A78BFA", "#8B5CF6" }, Title = "Scan reminders", Detail = "When your last full scan was more than a week ago." },
            new NoticeKind { Id = "crash", Glyph = "\uEBE8", Colors = new[] { "#F43F5E", "#FB7185" }, Title = "Crashes and power loss", Detail = "After a blue screen or a sudden shutdown, with the likely reason." },
            new NoticeKind { Id = "security", Glyph = "\uEA18", Colors = new[] { "#10B981", "#3B82F6" }, Title = "Security switched off", Detail = "When your antivirus, firewall or User Account Control is off." },
            new NoticeKind { Id = "disk", Glyph = "\uEDA2", Colors = new[] { "#22D3EE", "#3B82F6" }, Title = "Low space or a failing drive", Detail = "Below 10% free, filling up within 30 days, or a drive that isn't healthy." },
            new NoticeKind { Id = "memory", Glyph = "\uE950", Colors = new[] { "#8B5CF6", "#EC4899" }, Title = "Memory almost full", Detail = "When memory stays above 90%, and which app uses the most." },
            new NoticeKind { Id = "cpu", Glyph = "\uEC4A", Colors = new[] { "#F59E0B", "#F97362" }, Title = "An app keeping the CPU busy", Detail = "When the processor stays above 90% for five minutes." },
            new NoticeKind { Id = "heat", Glyph = "\uE9CA", Colors = new[] { "#F97362", "#F43F5E" }, Title = "A drive is too hot", Detail = "When a drive passes the limit its maker set." },
            new NoticeKind { Id = "startup", Glyph = "\uE7E8", Colors = new[] { "#F59E0B", "#F97362" }, Title = "New startup apps", Detail = "When an app adds itself to Windows startup." },
            new NoticeKind { Id = "tidy", Glyph = "\uE74D", Colors = new[] { "#14B8A6", "#10B981" }, Title = "Things to tidy", Detail = "A Recycle Bin over 5 GB or a Downloads folder over 10 GB." },
            new NoticeKind { Id = "update", Glyph = "\uE896", Colors = new[] { "#10B981", "#14B8A6" }, Title = "Super PC updates", Detail = "When a new version of Super PC is out." },
        };

        static Prefs P => Prefs.Shared;
        public static NoticeKind Kind(string id) => Kinds.FirstOrDefault(k => k.Id == id) ?? Kinds[0];
        public static bool Wants(string kind) => P.NotifyOn && !P.NotifyOff.Contains(kind);
        public static void Choose(string kind, bool on) { P.NotifyOff = P.NotifyOff.Where(k => k != kind).Concat(on ? new string[0] : new[] { kind }).ToList(); P.Save(); }

        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

        public static bool InQuietHours(int hour, int from, int to) => from != to && (from < to ? hour >= from && hour < to : hour >= from || hour < to);

        /// <summary>False while the PC is locked, and (if chosen) during quiet hours, games, full-screen video and presentations.</summary>
        public static bool GoodMoment()
        {
            if (P.QuietOn && InQuietHours(DateTime.Now.Hour, P.QuietFrom, P.QuietTo)) return false;
            try { if (SHQueryUserNotificationState(out var s) == 0) { if (s == 1) return false; if (P.QuietGames && s >= 2 && s <= 4) return false; } } catch { }
            return true;
        }

        static bool Resting(string id) => P.NoticeLog.Any(n => n.Id == id && n.Until > DateTime.Now);

        /// <summary>Remembers that this was shown, so the same news waits before coming back.</summary>
        public static void Shown(Notice n, double? hours = null, bool count = true)
        {
            if (n.Example || n.Id == null) return;
            P.NoticeLog = P.NoticeLog.Where(x => x.Id != n.Id && x.Until > DateTime.Now).Concat(new[] { new HiddenAdvice { Id = n.Id, Until = DateTime.Now.AddHours(hours ?? n.RestHours) } }).ToList();
            if (count) { if (P.NoticeDay != DateTime.Today) { P.NoticeDay = DateTime.Today; P.NoticeCount = 0; } P.NoticeCount++; }
            P.Save();
        }

        static bool RoomToday(Notice n) => n.Urgent || P.NotifyMax <= 0 || P.NoticeDay != DateTime.Today || P.NoticeCount < P.NotifyMax;

        // ---------------- watching ----------------
        static int _minute, _memHigh, _cpuHigh; static bool _busy; static List<Notice> _slow = new List<Notice>();
        static readonly DateTime _started = DateTime.Now;

        /// <summary>Called once a minute while Super PC is running. Returns the one thing worth showing now, or null.</summary>
        public static async Task<Notice> Next(string newVersion, string newUrl)
        {
            if (_busy || !P.NotifyOn) return null; _busy = true;
            try
            {
                _minute++;
                var (_, _, mem) = Sys.Memory(); int cpu = Sys.Cpu();
                _memHigh = mem > 90 ? _memHigh + 1 : 0; _cpuHigh = cpu > 90 ? _cpuHigh + 1 : 0;
                if (!GoodMoment()) return null;
                var list = new List<Notice>();
                if ((_memHigh >= 3 && Wants("memory") && !Resting("memory")) || (_cpuHigh >= 5 && Wants("cpu") && !Resting("cpu")))
                    list.AddRange(await Task.Run(() => Heavy(mem)));
                if (_minute % 5 == 0 && Wants("heat") && !Resting("heat")) list.AddRange(await Task.Run(() => Heat().ToList()));
                if (_minute % 30 == 2) _slow = await Task.Run(() => Slow());
                list.AddRange(_slow);
                if (newVersion != null)
                    list.Add(new Notice { Id = "update:" + newVersion, Kind = "update", Title = $"Super PC {newVersion} is available", Text = "See what's new and download it.", Button = "Open", Url = newUrl, RestHours = 24 * 7 });
                return list.Where(n => Wants(n.Kind) && !Resting(n.Id) && RoomToday(n)).OrderByDescending(n => n.Urgent).FirstOrDefault();
            }
            catch { return null; }
            finally { _busy = false; }
        }

        static List<Notice> Heavy(int mem)
        {
            var l = new List<Notice>(); var apps = Perf.Heavy();
            if (_memHigh >= 3)
            {
                var top = apps.OrderByDescending(a => a.Memory).FirstOrDefault();
                l.Add(new Notice { Id = "memory", Kind = "memory", Title = $"Memory is {mem}% full", Text = top == null ? "Close a few apps and things will speed up." : $"{top.Name} uses the most: {Fmt.Bytes(top.Memory)}.", Button = "See apps", Go = "heavy", RestHours = 4 });
            }
            if (_cpuHigh >= 5)
            {
                var top = apps.OrderByDescending(a => a.Cpu).FirstOrDefault();
                if (top != null && top.Cpu >= 20) l.Add(new Notice { Id = "cpu", Kind = "cpu", Title = $"{top.Name} is keeping your PC busy", Text = $"It's using about {Math.Round(top.Cpu)}% of the processor.", Button = "See apps", Go = "heavy", RestHours = 4 });
            }
            return l;
        }

        static IEnumerable<Notice> Heat() => DiskTemps.Read().Where(d => d.Hot).Take(1).Select(d => new Notice
        { Id = "heat", Kind = "heat", Title = $"{d.Name} is too hot", Text = $"It's at {d.Temp} °C, and its limit is {d.Warn} °C. Check the fans and the airflow.", Button = "Live Monitor", Go = "monitor", RestHours = 4, Urgent = true });

        /// <summary>Everything that only needs a look now and then.</summary>
        static List<Notice> Slow()
        {
            var l = new List<Notice>(); var advice = Advisor.Check();
            foreach (var a in advice.Where(a => !Advisor.Hidden(a)))
            {
                var kind = a.Id.StartsWith("crash:") ? "crash" : a.Id.StartsWith("sec:") ? "security" : a.Id.StartsWith("drive:") ? "disk" : null;
                // Old crashes and quieter issues stay on the home page. Pop-ups are for news.
                if (kind == null || !a.Serious || (kind == "crash" && a.When < DateTime.Now.AddHours(-24))) continue;
                l.Add(new Notice { Id = a.Id, Kind = kind, Title = a.Title, Text = a.Why, Button = a.Button, Go = a.Go, RestHours = kind == "crash" ? 24 * 60 : 72, Urgent = kind != "crash" });
            }
            if (Wants("startup")) l.AddRange(NewStartup());
            if (Wants("disk"))
            {
                var (total, free) = Sys.Disk(); var days = P.DaysLeft();
                if (total > 0 && (double)free / total < 0.10) l.Add(new Notice { Id = "disk", Kind = "disk", Title = $"Only {Fmt.Bytes(free)} left on your Windows drive", Text = "Windows and its updates need room to work.", Button = "Find big files", Go = "clutter" });
                else if (days is double d && d < 30) l.Add(new Notice { Id = "disk", Kind = "disk", Title = $"Your drive fills up in about {Fmt.Plural((int)Math.Max(1, Math.Round(d)), "day")}", Text = "That's at the speed it has been filling lately.", Button = "Find big files", Go = "clutter" });
            }
            // A fresh install gets its first week in peace.
            var since = P.LastScan > P.FirstRun ? P.LastScan : P.FirstRun;
            if (since < DateTime.Now.AddDays(-7))
                l.Add(new Notice { Id = "care", Kind = "care", Title = "Time for a checkup", Text = P.LastScan == DateTime.MinValue ? "You haven't run a full scan yet. It takes about a minute." : $"Your last full scan was {Fmt.Ago(P.LastScan)}. It takes about a minute.", Button = "Scan now", Go = "scan" });
            if (Wants("tidy") && !Resting("tidy"))
            {
                var (bin, _) = Fs.RecycleBinInfo(); long dl = 0;
                if (bin > 5_000_000_000) l.Add(new Notice { Id = "tidy", Kind = "tidy", Title = $"{Fmt.Bytes(bin)} in the Recycle Bin", Text = "Deleted files still take up space until you empty it.", Button = "Review", Go = "cleanup", RestHours = 24 * 14 });
                else { try { dl = Fs.Size(Fs.Downloads); } catch { } if (dl > 10_000_000_000) l.Add(new Notice { Id = "tidy", Kind = "tidy", Title = $"Downloads holds {Fmt.Bytes(dl)}", Text = "Super PC can find old installers and big files there.", Button = "Review", Go = "clutter", RestHours = 24 * 14 }); }
            }
            // The summary is the least urgent, and waits until the PC has been on for a while.
            if (Wants("stats") && !Resting("stats") && DateTime.Now - _started > TimeSpan.FromMinutes(10)) l.Add(Summary(advice));
            return l;
        }

        public static Notice Summary(List<Advice> advice = null)
        {
            advice ??= Advisor.Check(); var (total, free) = Sys.Disk(); var (_, _, mem) = Sys.Memory(); var (score, _) = Advisor.Score(advice);
            var top = advice.FirstOrDefault(a => !Advisor.Hidden(a));
            return new Notice { Id = "stats", Kind = "stats", Stats = true, Score = score, Mem = mem, Cpu = Sys.Cpu(), DiskFree = free, DiskUsed = total > 0 ? 1 - (double)free / total : 0,
                                Title = score >= 90 ? "Your PC is doing great" : score >= 75 ? "Your PC is doing well" : score >= 55 ? "Your PC could use some care" : "Your PC needs attention",
                                Text = top == null ? "Nothing needs doing today." : top.Title + ".", Button = top == null ? "Open Super PC" : "See what to do", Go = "home", RestHours = Math.Max(1, P.StatsDays) * 24 - 4 };
        }

        static List<Notice> NewStartup()
        {
            var now = Startup.Scan().Where(s => s.Enabled).ToList(); string Key(StartupItem s) => s.Location.Id + "|" + s.Name;
            var known = P.KnownStartup;
            var fresh = known == null ? new List<StartupItem>() : now.Where(s => !known.Contains(Key(s)) && s.Name != "Super PC").ToList();
            if (known == null || fresh.Count > 0 || known.Count != now.Count) { P.KnownStartup = now.Select(Key).ToList(); P.Save(); }
            if (fresh.Count == 0) return _slow.Where(n => n.Kind == "startup").ToList(); // still waiting for a good moment
            var names = fresh.Select(s => Friendly.Describe(s.Display, s.Target).name).Distinct().ToList();
            return new List<Notice> { new Notice { Id = "startup:" + string.Join("|", fresh.Select(Key)), Kind = "startup", Title = names.Count == 1 ? $"{names[0]} now starts with Windows" : $"{Fmt.Plural(names.Count, "new app")} start with Windows",
                                        Text = names.Count == 1 ? "If you don't need it every time, you can switch it off." : string.Join(", ", names.Take(3)) + ".", Button = "Review", Go = "startup", RestHours = 24 * 365 } };
        }

        /// <summary>What a kind looks like, for the Preview buttons in Settings. Marked as an example on screen.</summary>
        public static Notice Sample(string kind)
        {
            if (kind == "stats") { var s = Summary(); s.Example = true; return s; }
            var (t, x, b, g) = kind switch
            {
                "care" => ("Time for a checkup", "Your last full scan was 1 wk ago. It takes about a minute.", "Scan now", "home"),
                "crash" => ("Windows crashed with a blue screen", "1 time in 60 days, last 5 min ago. Crash Doctor explains why.", "Explain", "crash"),
                "security" => ("Windows Firewall is off for public networks", "The firewall blocks unwanted incoming connections.", "Fix", "security"),
                "disk" => ("Only 12 GB left on your Windows drive", "Windows and its updates need room to work.", "Find big files", "clutter"),
                "memory" => ("Memory is 93% full", "Google Chrome uses the most: 4.2 GB.", "See apps", "heavy"),
                "cpu" => ("Google Chrome is keeping your PC busy", "It's using about 60% of the processor.", "See apps", "heavy"),
                "heat" => ("Samsung SSD is too hot", "It's at 84 °C, and its limit is 80 °C. Check the fans and the airflow.", "Live Monitor", "monitor"),
                "startup" => ("Discord now starts with Windows", "If you don't need it every time, you can switch it off.", "Review", "startup"),
                "tidy" => ("6.4 GB in the Recycle Bin", "Deleted files still take up space until you empty it.", "Review", "cleanup"),
                _ => ("Super PC 9.0 is available", "See what's new and download it.", "Open", "home"),
            };
            return new Notice { Kind = kind, Example = true, Title = t, Text = x, Button = b, Go = g };
        }

        // ---------------- keep running ----------------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartsWithWindows
        {
            get { try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Super PC") != null; } catch { return false; } }
        }
        /// <summary>The same Run entry Setup offers, so there is only ever one.</summary>
        public static bool SetStartsWithWindows(bool on)
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
                if (on) k.SetValue("Super PC", "\"" + System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName + "\" --minimized"); else k.DeleteValue("Super PC", false);
                return true;
            }
            catch { return false; }
        }
    }
}
