using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SuperPC.Models;

namespace SuperPC.Core
{
    /// <summary>Scheduled care that keeps working when Super PC is closed: a per-user Task Scheduler task runs
    /// "SuperPC.exe --autopilot", which cleans only safe junk (if allowed) and raises alerts. No admin, no service.</summary>
    public static class Autopilot
    {
        public const string TaskName = @"Super PC\Autopilot";
        public static readonly JunkKind[] SafeKinds = { JunkKind.Temp, JunkKind.WinCache, JunkKind.Logs, JunkKind.Browser, JunkKind.AppCache };

        public static bool Apply(string schedule)
        {
            var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            if (schedule == "off")
            {
                Sys.Run(Sys.SystemTool("schtasks.exe"), $"/Delete /TN \"{TaskName}\" /F", 20000);
                return true;
            }
            string trigger = schedule switch
            {
                "daily" => "<CalendarTrigger><StartBoundary>2026-01-01T12:00:00</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>",
                "monthly" => "<CalendarTrigger><StartBoundary>2026-01-01T12:00:00</StartBoundary><Enabled>true</Enabled><ScheduleByMonth><DaysOfMonth><Day>1</Day></DaysOfMonth><Months><January/><February/><March/><April/><May/><June/><July/><August/><September/><October/><November/><December/></Months></ScheduleByMonth></CalendarTrigger>",
                _ => "<CalendarTrigger><StartBoundary>2026-01-01T12:00:00</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Monday/></DaysOfWeek></ScheduleByWeek></CalendarTrigger>",
            };
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            var xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>Super PC Autopilot: scheduled scan, safe cleanup and alerts.</Description></RegistrationInfo>
  <Triggers>{trigger}</Triggers>
  <Principals><Principal id=""Author""><UserId>{System.Security.SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>true</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <ExecutionTimeLimit>PT30M</ExecutionTimeLimit>
    <Priority>7</Priority>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{System.Security.SecurityElement.Escape(exe)}</Command><Arguments>--autopilot</Arguments></Exec></Actions>
</Task>";
            var tmp = Path.Combine(Path.GetTempPath(), "superpc-task-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(tmp, xml, System.Text.Encoding.Unicode);
                var r = Sys.Run(Sys.SystemTool("schtasks.exe"), $"/Create /TN \"{TaskName}\" /XML \"{tmp}\" /F", 20000);
                return r.code == 0;
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static bool IsScheduled() => Sys.Run(Sys.SystemTool("schtasks.exe"), $"/Query /TN \"{TaskName}\"", 15000).code == 0;

        /// <summary>The headless run. Returns notification lines.</summary>
        public static List<string> RunOnce()
        {
            var p = Prefs.Shared;
            var notes = new List<string>();
            long freed = 0;
            if (p.AutoClean)
            {
                var running = Sys.RunningNames();
                var allowed = JunkScanner.Allowed(); var report = new Report();
                foreach (var k in SafeKinds.Where(k => !p.DisabledKinds.Contains(k.ToString()) && Choices.On("auto:" + k)))
                    foreach (var it in JunkScanner.Scan(k, running, out _).Where(x => x.Selected))
                    {
                        var left = JunkScanner.Remove(it, allowed); freed += Math.Max(0, it.Size - left);
                        report.Add(it.Path, it.Size, left <= 0 ? "removed" : left < it.Size ? "partly" : "in use");
                    }
                if (freed > 0) { p.Log("Autopilot cleanup", freed, report.Save("Autopilot cleanup")); notes.Add($"Cleaned {Fmt.Bytes(freed)} of junk."); }
            }
            var (total, free) = Sys.Disk();
            if (Notifier.Wants("disk") && total > 0 && (double)free / total < 0.10) notes.Add($"Your disk is almost full: {Fmt.Bytes(free)} left.");
            var days = p.DaysLeft();
            if (Notifier.Wants("disk") && days.HasValue && days.Value < 30) notes.Add($"At this rate your disk fills up in about {Math.Round(days.Value)} days.");
            var (bin, _) = Fs.RecycleBinInfo();
            if (Notifier.Wants("tidy") && bin > 5_000_000_000) notes.Add($"The Recycle Bin holds {Fmt.Bytes(bin)}.");
            if (Notifier.Wants("tidy"))
            {
                long dl = 0; try { dl = Fs.Size(Fs.Downloads); } catch { }
                if (dl > 10_000_000_000) notes.Add($"Downloads is {Fmt.Bytes(dl)}. Super PC can find old installers there.");
            }
            var (_, _, mem) = Sys.Memory();
            if (Notifier.Wants("memory") && mem > 90) notes.Add($"Memory is {mem}% full. Close a few apps or free up memory.");
            p.SampleDisk();
            p.LastAutopilot = DateTime.Now;
            p.LastAutopilotSummary = notes.Count == 0 ? "Everything looked good." : string.Join(" ", notes);
            p.Save();
            return notes;
        }
    }

    /// <summary>Checks this project's GitHub releases (at most twice a day). It only reads the public release list.</summary>
    public static class Updater
    {
        public const string Repo = "amirmhmdart/super-pc";
        public static string ReleasesPage => $"https://github.com/{Repo}/releases/latest";
        public static Version Current => typeof(Updater).Assembly.GetName().Version;

        /// <summary>True when the last check got no answer, so nobody is told "up to date" by mistake.</summary>
        public static bool LastFailed { get; private set; }

        public static async Task<(string version, string url)> CheckAsync(bool force = false)
        {
            var p = Prefs.Shared;
            if (!force && (!p.CheckUpdates || DateTime.Now - p.LastUpdateCheck < TimeSpan.FromHours(12))) return (null, null);
            p.LastUpdateCheck = DateTime.Now; p.Save(); LastFailed = true;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("SuperPC-UpdateCheck");
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
                var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)").Groups[1].Value;
                var url = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"").Groups[1].Value;
                LastFailed = !Version.TryParse(tag, out var v);
                if (!LastFailed && v > Current) return (tag, string.IsNullOrEmpty(url) ? ReleasesPage : url);
            }
            catch { }
            return (null, null);
        }
    }
}
