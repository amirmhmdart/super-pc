using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SuperPC.Core
{
    [DataContract]
    public sealed class HistoryEntry
    {
        [DataMember] public DateTime Date;
        [DataMember] public string Action;
        [DataMember] public long Bytes;
        [DataMember(EmitDefaultValue = false)] public string Report; // the list of what was removed
    }

    [DataContract]
    public sealed class DiskSample
    {
        [DataMember] public DateTime Date;
        [DataMember] public long Free;
    }

    [DataContract]
    public sealed class TweakBackup
    {
        [DataMember] public string Id;
        [DataMember] public bool Existed;
        [DataMember] public int Value;
    }

    /// <summary>A service Super PC switched to Manual, and how it started before.</summary>
    [DataContract]
    public sealed class ServiceBackup
    {
        [DataMember] public string Name;
        [DataMember] public bool Delayed;
    }

    /// <summary>One run, measured before and after.</summary>
    [DataContract]
    public sealed class ProofEntry
    {
        [DataMember] public DateTime Date;
        [DataMember] public string Action;
        [DataMember] public long DiskBefore, DiskAfter, MemBefore, MemAfter;
    }

    /// <summary>Advice the user hid from the home page.</summary>
    [DataContract]
    public sealed class HiddenAdvice
    {
        [DataMember] public string Id;
        [DataMember] public DateTime Until;
    }

    [DataContract]
    public sealed class Prefs
    {
        // general
        [DataMember] public bool CheckUpdates = true;
        [DataMember] public DateTime LastUpdateCheck;
        [DataMember] public bool ReduceMotion;
        [DataMember] public bool CloseToTray;
        [DataMember] public bool RestorePointFirst = true;
        [DataMember] public string LastSeenVersion = "";
        [DataMember] public bool SolidBackground;
        // speed (background, while Super PC runs in the tray)
        [DataMember] public bool SmartRam;
        [DataMember] public int SmartRamPct = 85;
        [DataMember] public bool TurboOn;
        [DataMember] public string TurboPrevPlan = "";
        [DataMember] public List<string> TurboApps = new List<string>();
        [DataMember] public List<string> TurboClosed = new List<string>();
        [DataMember] public bool AutoBoost;
        [DataMember] public List<string> SleepApps = new List<string>();
        [DataMember] public bool Widget, WidgetMore;
        [DataMember] public double? WidgetX, WidgetY;
        // cleanup
        [DataMember] public int TempAgeDays = 1;
        [DataMember] public List<string> DisabledKinds = new List<string>();
        [DataMember] public List<string> Excluded = new List<string>();
        // clutter
        [DataMember] public int LargeFileMB = 100;
        [DataMember] public int InstallerAgeDays = 30;
        // autopilot
        [DataMember] public string Schedule = "off"; // off, daily, weekly, monthly
        [DataMember] public bool AutoClean;
        [DataMember] public bool AlertLowDisk = true;
        [DataMember] public bool AlertRecycleBin = true;
        [DataMember] public bool AlertDownloads = true;
        [DataMember] public bool AlertMemory = true;
        [DataMember] public DateTime LastAutopilot;
        [DataMember] public string LastAutopilotSummary = "";
        // data
        [DataMember] public List<HistoryEntry> History = new List<HistoryEntry>();
        [DataMember] public List<DiskSample> DiskSamples = new List<DiskSample>();
        [DataMember] public List<TweakBackup> TweakBackups = new List<TweakBackup>();
        [DataMember] public List<string> SkippedUpdates = new List<string>();
        [DataMember] public List<ServiceBackup> ServiceBackups = new List<ServiceBackup>();
        [DataMember] public List<ProofEntry> Proofs = new List<ProofEntry>();
        [DataMember] public List<HiddenAdvice> HiddenAdvice = new List<HiddenAdvice>();

        [DataMember] public List<string> CacheKeep = new List<string>(); // "app|kind of cache" the user wants to keep
        [DataMember] public List<string> Choices = new List<string>(); // "+key" / "-key", see Choices
        [DataMember] public string AskFirst = "always"; // always, risky
        [DataMember] public string Language = "auto"; // auto, en, ar
        // Pop-ups near the clock
        [DataMember] public bool NotifyOn = true, QuietOn = true, QuietGames = true, NotifyMoved;
        [DataMember] public List<string> NotifyOff = new List<string>();
        [DataMember] public int NotifyMax = 3, NotifySeconds = 10, StatsDays = 1, QuietFrom = 22, QuietTo = 9;
        [DataMember] public List<HiddenAdvice> NoticeLog = new List<HiddenAdvice>();
        [DataMember] public DateTime NoticeDay, LastScan, FirstRun;
        [DataMember] public int NoticeCount;
        [DataMember] public List<string> KnownStartup;

        [OnDeserializing] void Defaults(StreamingContext c)
        {
            CheckUpdates = true; RestorePointFirst = true; SmartRamPct = 85; TurboPrevPlan = ""; TurboApps = new List<string>(); TurboClosed = new List<string>(); TempAgeDays = 1; LargeFileMB = 100; InstallerAgeDays = 30; Schedule = "off";
            AlertLowDisk = AlertRecycleBin = AlertDownloads = AlertMemory = true; LastSeenVersion = ""; LastAutopilotSummary = "";
            DisabledKinds = new List<string>(); Excluded = new List<string>(); History = new List<HistoryEntry>();
            DiskSamples = new List<DiskSample>(); TweakBackups = new List<TweakBackup>(); SkippedUpdates = new List<string>();
            SleepApps = new List<string>(); ServiceBackups = new List<ServiceBackup>(); Proofs = new List<ProofEntry>(); HiddenAdvice = new List<HiddenAdvice>();
            CacheKeep = new List<string>(); Choices = new List<string>(); AskFirst = "always"; Language = "auto"; NotifyOn = QuietOn = QuietGames = true; NotifyOff = new List<string>(); NotifyMax = 3; NotifySeconds = 10; StatsDays = 1; QuietFrom = 22; QuietTo = 9; NoticeLog = new List<HiddenAdvice>();
        }

        // ---------- storage ----------
        public static string Dir => Path.Combine(Fs.LocalAppData, "Super PC");
        static string FilePath => Path.Combine(Dir, "settings.json");
        static Prefs _shared;
        static readonly object Gate = new object();

        public static Prefs Shared
        {
            get { lock (Gate) return _shared ??= Load(); }
        }

        public static Prefs Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    using var s = File.OpenRead(FilePath);
                    var p = (Prefs)new DataContractJsonSerializer(typeof(Prefs), Settings()).ReadObject(s);
                    if (p != null) { p.Fix(); return p; }
                }
            }
            catch { }
            return new Prefs();
        }

        static DataContractJsonSerializerSettings Settings() => new DataContractJsonSerializerSettings { DateTimeFormat = new DateTimeFormat("o"), UseSimpleDictionaryFormat = true };

        void Fix()
        {
            DisabledKinds ??= new List<string>(); Excluded ??= new List<string>(); History ??= new List<HistoryEntry>();
            DiskSamples ??= new List<DiskSample>(); TweakBackups ??= new List<TweakBackup>(); SkippedUpdates ??= new List<string>();
            TurboApps ??= new List<string>(); TurboClosed ??= new List<string>(); TurboPrevPlan ??= ""; if (SmartRamPct < 60 || SmartRamPct > 95) SmartRamPct = 85;
            SleepApps ??= new List<string>(); ServiceBackups ??= new List<ServiceBackup>(); Proofs ??= new List<ProofEntry>(); HiddenAdvice ??= new List<HiddenAdvice>();
            CacheKeep ??= new List<string>(); Choices ??= new List<string>(); if (AskFirst != "risky") AskFirst = "always"; NotifyOff ??= new List<string>(); NoticeLog ??= new List<HiddenAdvice>(); Language ??= "auto";
            if (FirstRun == DateTime.MinValue) FirstRun = DateTime.Now;
            if (!NotifyMoved) // the old Autopilot alert switches carry over
            {
                NotifyMoved = true;
                if (!AlertLowDisk) NotifyOff.Add("disk");
                if (!AlertMemory) NotifyOff.Add("memory");
                if (!AlertRecycleBin && !AlertDownloads) NotifyOff.Add("tidy");
            }
            if (TempAgeDays < 0) TempAgeDays = 1;
            if (LargeFileMB < 10) LargeFileMB = 100;
        }

        public void Save()
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    var tmp = FilePath + ".tmp";
                    using (var s = File.Create(tmp))
                        new DataContractJsonSerializer(typeof(Prefs), Settings()).WriteObject(s, this);
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch { }
            }
        }

        // ---------- helpers ----------
        public void Log(string action, long bytes, string report = null)
        {
            lock (Gate)
            {
                History.Add(new HistoryEntry { Date = DateTime.Now, Action = action, Bytes = Math.Max(0, bytes), Report = report });
                if (History.Count > 500) History.RemoveRange(0, History.Count - 500);
            }
            Save();
            Changed?.Invoke();
        }

        public long TotalFreed => History.Sum(h => h.Bytes);

        public static event Action Changed;
        public static void NotifyChanged() => Changed?.Invoke();

        public bool IsExcluded(string path)
        {
            var n = Fs.Norm(path);
            return Excluded.Any(e => { var x = Fs.Norm(e); return n == x || n.StartsWith(x + "\\", StringComparison.Ordinal); });
        }

        /// <summary>Records today's free space (once a day) for the disk forecast.</summary>
        public void SampleDisk()
        {
            var (_, free) = Sys.Disk();
            if (free <= 0) return;
            var today = DateTime.Today;
            var last = DiskSamples.LastOrDefault();
            if (last != null && last.Date.Date == today) { last.Free = free; }
            else DiskSamples.Add(new DiskSample { Date = today, Free = free });
            if (DiskSamples.Count > 120) DiskSamples.RemoveRange(0, DiskSamples.Count - 120);
            Save();
        }

        /// <summary>Days until the system disk is full at the current fill rate (least squares over the samples). Null when unknown or not filling.</summary>
        public double? DaysLeft()
        {
            var s = DiskSamples.Where(d => d.Date > DateTime.Today.AddDays(-60)).ToList();
            if (s.Count < 3) return null;
            double x0 = s[0].Date.ToOADate();
            double n = s.Count, sx = 0, sy = 0, sxx = 0, sxy = 0;
            foreach (var d in s) { double x = d.Date.ToOADate() - x0, y = d.Free; sx += x; sy += y; sxx += x * x; sxy += x * y; }
            double den = n * sxx - sx * sx;
            if (Math.Abs(den) < 1e-9) return null;
            double slope = (n * sxy - sx * sy) / den; // bytes per day (negative = filling)
            if (slope >= -1e6) return null;
            return s.Last().Free / -slope;
        }
    }
}
