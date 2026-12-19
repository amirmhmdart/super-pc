using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using SuperPC.Core;

namespace SuperPC.Models
{
    public sealed class MaintTask
    {
        public string Id, Title, Detail, Glyph;
        public bool Admin, Selected, Slow, Recommended; public Risk Risk; public string After;
    }

    public sealed class HeavyApp
    {
        public string Name;
        public long Memory;
        public double Cpu;
        public int Count;
        public List<int> Pids = new List<int>();
        public string Path;
    }

    public sealed class PowerPlan { public string Guid, Name; public bool Active; }

    public static class Perf
    {
        public static readonly MaintTask[] Tasks =
        {
            new MaintTask { Id = "ram", Title = "Free up memory", Detail = "Trims idle apps' memory so Windows can reuse it.", Glyph = "", Selected = true, Recommended = true },
            new MaintTask { Id = "dns", Title = "Flush DNS cache", Detail = "Fixes sites that won't load after a network change.", Glyph = "", Selected = true, Recommended = true },
            new MaintTask { Id = "icons", Title = "Refresh icon cache", Detail = "Fixes blank or wrong icons in Explorer.", Glyph = "" },
            new MaintTask { Id = "purge", Title = "Purge standby memory", Detail = "Empties the standby list for a big RAM boost (admin).", Glyph = "", Admin = true },
            new MaintTask { Id = "defrag", Title = "Optimize drives", Detail = "TRIM for SSDs, defragment for hard drives (admin).", Glyph = "", Admin = true, Slow = true },
            new MaintTask { Id = "dism", Title = "Clean up Windows updates", Detail = "Removes superseded update components (admin, slow).", Glyph = "", Admin = true, Slow = true, Risk = Risk.Care, After = "You can't uninstall older Windows updates afterwards. Can take a long time." },
            new MaintTask { Id = "sfc", Title = "Repair system files", Detail = "Checks and repairs protected Windows files (admin, slow).", Glyph = "", Admin = true, Slow = true },
            new MaintTask { Id = "winsock", Title = "Reset network stack", Detail = "Fixes stubborn connection problems. Restart needed (admin).", Glyph = "", Admin = true, Risk = Risk.Care, After = "VPNs and special network software may need setting up again. Restart needed." },
        };

        public static long FreeRam()
        {
            var (_, before, _) = Sys.Memory();
            foreach (var p in Process.GetProcesses())
            {
                try { if (p.Id > 4 && p.SessionId == Process.GetCurrentProcess().SessionId) Native.EmptyWorkingSet(p.Handle); } catch { }
                finally { p.Dispose(); }
            }
            System.Threading.Thread.Sleep(600);
            var (_, after, _) = Sys.Memory();
            return Math.Max(0, (long)before - (long)after);
        }

        public static void RefreshIcons() => Sys.Run(Sys.SystemTool("ie4uinit.exe"), "-show", 30000);

        /// <summary>Apps using the most memory / CPU right now (grouped by process name, 1 s CPU sample).</summary>
        public static List<HeavyApp> Heavy()
        {
            var me = Process.GetCurrentProcess().SessionId;
            var first = new Dictionary<int, TimeSpan>();
            var procs = Process.GetProcesses().Where(p => { try { return p.SessionId == me && p.Id > 4; } catch { return false; } }).ToList();
            foreach (var p in procs) { try { first[p.Id] = p.TotalProcessorTime; } catch { } }
            var t0 = DateTime.UtcNow;
            System.Threading.Thread.Sleep(1000);
            double ms = (DateTime.UtcNow - t0).TotalMilliseconds * Environment.ProcessorCount;
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "explorer", "dwm", "csrss", "winlogon", "sihost", "ctfmon", "svchost", "RuntimeBroker", "SearchHost",
                "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "SuperPC", "fontdrvhost", "taskhostw", "conhost", "dllhost", "smartscreen", "SecurityHealthSystray", "Idle", "System" };
            var map = new Dictionary<string, HeavyApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in procs)
            {
                try
                {
                    if (skip.Contains(p.ProcessName)) continue;
                    var name = p.ProcessName;
                    if (!map.TryGetValue(name, out var h))
                    {
                        string title = name;
                        try { title = p.MainModule?.FileVersionInfo?.FileDescription; if (string.IsNullOrWhiteSpace(title)) title = name; } catch { }
                        string path = null; try { path = p.MainModule?.FileName; } catch { }
                        map[name] = h = new HeavyApp { Name = title, Path = path };
                    }
                    h.Memory += p.PrivateMemorySize64;
                    h.Count++;
                    h.Pids.Add(p.Id);
                    if (first.TryGetValue(p.Id, out var t)) h.Cpu += (p.TotalProcessorTime - t).TotalMilliseconds / ms * 100;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return map.Values.Where(h => h.Memory > 150_000_000 || h.Cpu > 5).OrderByDescending(h => h.Memory + (long)(h.Cpu * 50_000_000)).Take(12).ToList();
        }

        /// <summary>Asks the app to close (like clicking X), then force-closes whatever is left after 5 s.</summary>
        public static async Task Quit(HeavyApp h, bool force)
        {
            foreach (var id in h.Pids)
            {
                try { using var p = Process.GetProcessById(id); if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
            }
            if (!force) return;
            await Task.Delay(5000);
            foreach (var id in h.Pids) { try { using var p = Process.GetProcessById(id); p.Kill(); } catch { } }
        }

        // ---- power plans ----
        public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e", High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";

        public static List<PowerPlan> Plans()
        {
            var list = new List<PowerPlan>();
            var (_, o) = Sys.Run(Sys.SystemTool("powercfg.exe"), "/list", 15000);
            foreach (Match m in Regex.Matches(o, @"([0-9a-fA-F\-]{36})\s+\((.+?)\)\s*(\*)?"))
                list.Add(new PowerPlan { Guid = m.Groups[1].Value.ToLowerInvariant(), Name = m.Groups[2].Value, Active = m.Groups[3].Success });
            return list;
        }

        public static bool SetPlan(string guid)
        {
            if (!Regex.IsMatch(guid ?? "", @"^[0-9a-f\-]{36}$")) return false;
            if (guid == High && !Plans().Any(p => p.Guid == High)) Sys.Run(Sys.SystemTool("powercfg.exe"), "-duplicatescheme " + High, 15000);
            return Sys.Run(Sys.SystemTool("powercfg.exe"), "/setactive " + guid, 15000).code == 0;
        }

        // ---- game mode ----
        public static bool GameMode
        {
            get { try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar"); return !(k?.GetValue("AutoGameModeEnabled") is int v) || v == 1; } catch { return true; } }
            set { try { using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"); k.SetValue("AutoGameModeEnabled", value ? 1 : 0, RegistryValueKind.DWord); } catch { } }
        }

        public static bool BestPerformanceVisuals
        {
            get { try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects"); return k?.GetValue("VisualFXSetting") is int v && v == 2; } catch { return false; } }
        }

        // ---- smart boost (ProBalance-style) ----
        /// <summary>Lowers the priority of background apps hogging the CPU, so the app in front stays snappy. Returns names restrained.
        /// Only lowers priority (never kills, never raises anything), and only for this user's processes.</summary>
        public static List<string> Restrain(int foregroundPid)
        {
            var hogs = Heavy().Where(h => h.Cpu > 15 && !h.Pids.Contains(foregroundPid)).ToList();
            var done = new List<string>();
            foreach (var h in hogs)
                foreach (var id in h.Pids)
                {
                    try { using var p = Process.GetProcessById(id); if (p.PriorityClass == ProcessPriorityClass.Normal) { p.PriorityClass = ProcessPriorityClass.BelowNormal; if (!done.Contains(h.Name)) done.Add(h.Name); } }
                    catch { }
                }
            return done;
        }
    }
}
