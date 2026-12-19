using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;

namespace SuperPC.Core
{
    /// <summary>Live system numbers for the sidebar and the health score. Cheap calls only (no WMI, no perf counters).</summary>
    public static class Sys
    {
        static long _lastIdle, _lastTotal;

        public static (ulong total, ulong used, int percent) Memory()
        {
            var m = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
            if (!Native.GlobalMemoryStatusEx(ref m)) return (0, 0, 0);
            return (m.ullTotalPhys, m.ullTotalPhys - m.ullAvailPhys, (int)m.dwMemoryLoad);
        }

        /// <summary>CPU load since the previous call, 0–100.</summary>
        public static int Cpu()
        {
            if (!Native.GetSystemTimes(out var i, out var k, out var u)) return 0;
            long idle = F(i), total = F(k) + F(u);
            long di = idle - _lastIdle, dt = total - _lastTotal;
            _lastIdle = idle; _lastTotal = total;
            if (dt <= 0) return 0;
            return (int)Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
        }
        static long F(System.Runtime.InteropServices.ComTypes.FILETIME f) => ((long)f.dwHighDateTime << 32) | (uint)f.dwLowDateTime;

        public static string SystemDrive => Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";

        public static (long total, long free) Disk(string root = null)
        {
            try { var d = new DriveInfo(root ?? SystemDrive); return (d.TotalSize, d.AvailableFreeSpace); } catch { return (0, 0); }
        }

        public static bool IsAdmin
        {
            get { try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } }
        }

        public static TimeSpan Uptime => TimeSpan.FromMilliseconds(Native.GetTickCount64());

        public static string WindowsName
        {
            get
            {
                try
                {
                    using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                    var name = k?.GetValue("ProductName") as string ?? "Windows";
                    var build = k?.GetValue("CurrentBuild") as string ?? "";
                    if (int.TryParse(build, out var b) && b >= 22000) name = name.Replace("Windows 10", "Windows 11");
                    var disp = k?.GetValue("DisplayVersion") as string;
                    return $"{name}{(disp != null ? " " + disp : "")} (build {build})";
                }
                catch { return "Windows"; }
            }
        }

        public static bool IsWin11
        {
            get { return Environment.OSVersion.Version.Build >= 22000; }
        }

        /// <summary>Names (lowercase, no .exe) of running processes of any user. Used to skip caches of running apps.</summary>
        public static System.Collections.Generic.HashSet<string> RunningNames()
        {
            var set = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { set.Add(p.ProcessName); } catch { } finally { p.Dispose(); } }
            return set;
        }

        /// <summary>Runs a console tool hidden and returns its output. Arguments are passed as a single, already-quoted string
        /// built only from fixed text and validated values — never from free user input.</summary>
        public static (int code, string output) Run(string exe, string args, int timeoutMs = 120000)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                };
                using var p = Process.Start(psi);
                var sb = new System.Text.StringBuilder();
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return (-1, sb.ToString()); }
                p.WaitForExit();
                return (p.ExitCode, sb.ToString());
            }
            catch (Exception e) { return (-1, e.Message); }
        }

        public static string SystemTool(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
    }
}
