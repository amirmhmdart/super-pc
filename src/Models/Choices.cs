using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SuperPC.Core;

namespace SuperPC.Models
{
    /// <summary>How careful to be. Safe: nothing you'd miss, it comes back by itself. Care: you may notice it, or want to read first.
    /// Final: gone for good.</summary>
    public enum Risk { Safe, Care, Final }

    /// <summary>One line of "here's what will happen", shown before Super PC does it.</summary>
    public sealed class PlanItem
    {
        public string Glyph = "\uE74D", Title, Detail; public string[] Colors; public Risk Risk; public long Size;
    }

    /// <summary>Every on/off choice the user can make about what Super PC may look at and do, with its starting value.</summary>
    public static class Choices
    {
        public static readonly (string id, string title, string detail)[] Run =
        {
            ("clean", "Clean junk", "What's switched on in Cleanup, except the Recycle Bin and anything that needs admin."),
            ("threats", "Remove ticked threats", "Known adware that starts with Windows. Backed up first."),
            ("tasks", "Run maintenance", "The tasks ticked in Performance that don't need admin."),
            ("repair", "Tidy broken entries", "Shortcuts and registry entries of deleted programs. Off at first: it's only tidying, it won't make Windows faster."),
        };
        public static readonly (string id, string title, string detail)[] Scans =
        {
            ("cleanup", "Cleanup", "Junk and caches"), ("protection", "Protection", "Startup threats, security settings, privacy traces"), ("performance", "Performance", "Startup apps, services, heavy apps"),
            ("apps", "Applications", "Installed apps and their updates"), ("clutter", "My Clutter", "Large files and old installers"), ("repair", "Registry & shortcuts", "Entries that point to deleted programs"),
        };
        public static readonly (string id, string title, string detail)[] Checks =
        {
            ("drive", "Drive health", "A drive that Windows says may be failing"), ("disk", "Free space", "Less than 20% free on your Windows drive"), ("sec", "Security settings", "Antivirus, firewall and other protection that's off"),
            ("crash", "Crashes and power loss", "Blue screens, sudden shutdowns, apps that keep crashing"), ("startup", "Startup apps", "10 or more apps starting with Windows"), ("memory", "Memory", "More than 80% in use"), ("bin", "Recycle Bin", "More than 5 GB waiting to be emptied"),
        };

        static bool Start(string key) => key != "run:repair" && key != "junk:System" && key != "junk:RecycleBin" && key != "junk:Shader" && key != "junk:Developer"
            && (!key.StartsWith("task:") || Perf.Tasks.Any(t => t.Id == key.Substring(5) && t.Recommended));

        public static bool On(string key) { var c = Prefs.Shared.Choices; return c.Contains("+" + key) || (!c.Contains("-" + key) && Start(key)); }

        public static void Set(string key, bool on)
        {
            var p = Prefs.Shared;
            p.Choices = p.Choices.Where(c => c.Length > 0 && c.Substring(1) != key).Concat(on == Start(key) ? new string[0] : new[] { (on ? "+" : "-") + key }).ToList();
            p.Save();
        }

        /// <summary>Back to how Super PC came. History, backups, the ignore list and the language stay.</summary>
        public static void Reset()
        {
            var p = Prefs.Shared; var n = new Prefs();
            p.Choices = n.Choices; p.CacheKeep = n.CacheKeep; p.DisabledKinds = n.DisabledKinds; p.AskFirst = n.AskFirst; p.HiddenAdvice = n.HiddenAdvice; p.SkippedUpdates = n.SkippedUpdates;
            p.TempAgeDays = n.TempAgeDays; p.LargeFileMB = n.LargeFileMB; p.InstallerAgeDays = n.InstallerAgeDays; p.SmartRam = n.SmartRam; p.SmartRamPct = n.SmartRamPct; p.AutoBoost = n.AutoBoost; p.RestorePointFirst = n.RestorePointFirst;
            p.NotifyOff = n.NotifyOff; p.NotifyOn = n.NotifyOn; p.NotifyMax = n.NotifyMax; p.NotifySeconds = n.NotifySeconds; p.StatsDays = n.StatsDays; p.QuietOn = n.QuietOn; p.QuietGames = n.QuietGames; p.QuietFrom = n.QuietFrom; p.QuietTo = n.QuietTo;
            p.Save();
            foreach (var t in Perf.Tasks) t.Selected = On("task:" + t.Id);
        }
    }

    /// <summary>A plain text list of what was removed, kept on this PC only, so "what did it delete?" always has an answer.</summary>
    public sealed class Report
    {
        public static string Folder => Path.Combine(Prefs.Dir, "Reports");
        readonly StringBuilder _b = new StringBuilder(); int _n;
        public int Count => _n;
        public void Add(string path, long size, string result) { _n++; _b.AppendLine($"{result,-10}{Fmt.Bytes(size),-12}{path}"); }

        /// <summary>Returns the file, or null when nothing happened. Keeps the newest 50.</summary>
        public string Save(string action)
        {
            if (_n == 0) return null;
            try
            {
                Directory.CreateDirectory(Folder);
                var file = Path.Combine(Folder, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} {string.Concat(action.Where(c => char.IsLetterOrDigit(c) || c == ' '))}.txt");
                File.WriteAllText(file, $"Super PC: {action}\r\n{DateTime.Now:yyyy-MM-dd HH:mm}\r\n\r\n" + _b, new UTF8Encoding(true));
                foreach (var old in Directory.GetFiles(Folder, "*.txt").OrderByDescending(f => f).Skip(50)) File.Delete(old);
                return file;
            }
            catch { return null; }
        }
    }
}
