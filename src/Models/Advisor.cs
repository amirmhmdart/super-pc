using System;
using System.Collections.Generic;
using System.Linq;
using SuperPC.Core;

namespace SuperPC.Models
{
    /// <summary>One thing worth doing: what's wrong, why it matters, what it costs the health score, and where to fix it.</summary>
    public sealed class Advice { public string Id, Glyph, Title, Why, Button, Go; public int Points; public bool Serious, InRun; public DateTime When; }

    /// <summary>Checks the PC in about a second, without changing anything. The health score is 100 minus the points of what it finds,
    /// so the score can always be explained.</summary>
    public static class Advisor
    {
        /// <summary>Made-up findings for the README pictures (--promo). Null in normal use.</summary>
        public static List<Advice> Sample;

        public static List<Advice> Check()
        {
            if (Sample != null) return Sample.ToList();
            var list = new List<Advice>();
            void Add(string id, string glyph, string title, string why, string button, string go, int points, bool serious = false, DateTime when = default)
                => list.Add(new Advice { Id = id, Glyph = glyph, Title = title, Why = why, Button = button, Go = go, Points = points, Serious = serious, When = when });
            void Try(string check, Action a) { if (!Choices.On("check:" + check)) return; try { a(); } catch { } }

            Try("drive", () =>
            {
                foreach (var d in SysInfo.Disks().Where(d => !d.Ok && d.Health != "Unknown"))
                    Add("drive:" + d.Name, "\uEDA2", $"{d.Name} may be failing", "Windows says this drive isn't healthy. Copy anything important to another drive first.", "Details", "system", 40, true);
            });
            Try("disk", () =>
            {
                var (total, free) = Sys.Disk(); if (total <= 0) return;
                double p = (double)free / total; if (p >= 0.20) return;
                Add("disk", "\uEDA2", p < 0.05 ? "Your Windows drive is almost full" : p < 0.10 ? "Your Windows drive is low on space" : "Your Windows drive is filling up",
                    $"{Fmt.Bytes(free)} free of {Fmt.Bytes(total)}. Windows and its updates need room to work.", "Find big files", "clutter", p < 0.05 ? 35 : p < 0.10 ? 22 : 10, p < 0.10);
            });
            Try("sec", () =>
            {
                foreach (var s in Security.Scan().Where(s => !s.Ok && !s.Tip))
                {
                    bool core = s.Id == "av" || s.Id == "firewall" || s.Id == "uac";
                    Add("sec:" + s.Id, s.Glyph, s.Title, s.Detail, "Fix", "security", core ? 20 : 10, core);
                }
            });
            Try("crash", () =>
            {
                foreach (var c in CrashDoctor.Scan())
                {
                    if (c.Last < DateTime.Now.AddDays(-30)) continue;
                    var when = $"{Fmt.Plural(c.Times.Count, "time")} in 60 days, last {Fmt.Ago(c.Last)}.";
                    // The date is part of the id, so a hidden item comes back if it happens again.
                    var id = $"crash:{c.Kind}:{c.Title}:{c.Last:yyyyMMddHHmm}";
                    if (c.Kind == CrashKind.BlueScreen) Add(id, "\uE7BA", "Windows crashed with a blue screen", when + " Crash Doctor explains why.", "Explain", "crash", 15, true, c.Last);
                    else if (c.Serious) Add(id, "\uE7E8", c.Title, when + " This can damage files.", "Explain", "crash", 10, true, c.Last);
                    else if (c.Kind == CrashKind.App && c.Times.Count >= 3) Add(id, "\uEBE8", c.Title + " repeatedly", when, "Explain", "crash", 4);
                }
            });
            Try("startup", () =>
            {
                int on = Startup.Scan().Count(s => s.Enabled);
                if (on >= 10) Add("startup", "\uE7E8", $"{on} apps start with Windows", "Turning off the ones you don't need can make signing in faster.", "Choose", "startup", on >= 20 ? 8 : 5);
            });
            Try("memory", () =>
            {
                var (_, _, mem) = Sys.Memory();
                if (mem > 80) Add("memory", "\uE950", $"Memory is {mem}% full", "Apps slow down when memory runs out. See which ones use the most.", "See apps", "heavy", mem > 90 ? 12 : 6);
            });
            Try("bin", () =>
            {
                var (bin, _) = Fs.RecycleBinInfo();
                if (bin > 5_000_000_000) Add("bin", "\uE74D", $"{Fmt.Bytes(bin)} in the Recycle Bin", "Deleted files still take up space until you empty it.", "Review", "cleanup", 3);
            });
            return Sort(list);
        }

        public static List<Advice> Sort(IEnumerable<Advice> l) => l.OrderByDescending(a => a.Serious).ThenByDescending(a => a.Points).ToList();

        public static bool Hidden(Advice a) => Prefs.Shared.HiddenAdvice.Any(h => h.Id == a.Id && h.Until > DateTime.Now);

        public static void Hide(Advice a)
        {
            var P = Prefs.Shared;
            P.HiddenAdvice = P.HiddenAdvice.Where(h => h.Id != a.Id && h.Until > DateTime.Now).Concat(new[] { new HiddenAdvice { Id = a.Id, Until = DateTime.Now.AddDays(30) } }).ToList();
            P.Save();
        }

        public static (int score, string label) Score(IEnumerable<Advice> all)
        {
            int s = Math.Max(0, 100 - all.Sum(a => a.Points));
            return (s, s >= 90 ? "Excellent" : s >= 75 ? "Good" : s >= 55 ? "Fair" : "Needs care");
        }
    }
}
