using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SuperPC.Core;

namespace SuperPC.Models
{
    public sealed class LiveSample
    {
        public int Cpu, Mem, Gpu = -1, GpuTemp = -1, Disk = -1;   // -1 = not available
        public long MemUsed, MemTotal, GpuMem, GpuMemTotal;
        public double Down = -1, Up = -1;              // bytes per second, -1 until the second sample
    }

    /// <summary>Live numbers. No kernel driver and no admin: CPU and memory from Windows, network from the adapters,
    /// NVIDIA cards through the driver's own library, other cards through Windows' GPU counters.</summary>
    public sealed class LiveReader
    {
        long _idle, _total, _rx = -1, _tx = -1; string _nics = ""; readonly Stopwatch _net = new Stopwatch();

        public LiveSample Read()
        {
            var s = new LiveSample();
            if (Native.GetSystemTimes(out var i, out var k, out var u))
            {
                long idle = F(i), total = F(k) + F(u), di = idle - _idle, dt = total - _total;
                if (_total != 0 && dt > 0) s.Cpu = (int)Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
                _idle = idle; _total = total;
            }
            var (mt, mu, mp) = Sys.Memory(); s.Mem = mp; s.MemUsed = (long)mu; s.MemTotal = (long)mt;
            Network(s);
            Gpu.Read(s);
            return s;
        }
        List<PerformanceCounter> _disks; bool _noDisks;
        public string BusyDrive { get; private set; } = "";
        /// <summary>How busy the busiest drive is, in percent, or -1. Slow to start, so call it off the UI thread.</summary>
        public int DiskBusy()
        {
            if (_noDisks) return -1;
            if (_disks == null)
            {
                try
                {
                    _disks = new PerformanceCounterCategory("PhysicalDisk").GetInstanceNames().Where(n => n != "_Total").Select(n => new PerformanceCounter("PhysicalDisk", "% Idle Time", n, true)).ToList();
                    foreach (var d in _disks) d.NextValue();
                    return 0;
                }
                catch { _noDisks = true; return -1; }
            }
            try
            {
                if (_disks.Count == 0) return -1;
                var (idle, name) = _disks.Select(d => (d.NextValue(), d.InstanceName)).OrderBy(x => x.Item1).First();
                BusyDrive = name.Contains(" ") ? name.Substring(name.IndexOf(' ') + 1) : name; // "1 D:" is drive 1, letter D
                return (int)Math.Round(Math.Max(0, Math.Min(100, 100 - idle)));
            }
            catch { foreach (var d in _disks) d.Dispose(); _disks = null; return 0; } // a drive was unplugged: list them again
        }
        static long F(System.Runtime.InteropServices.ComTypes.FILETIME f) => ((long)f.dwHighDateTime << 32) | (uint)f.dwLowDateTime;

        void Network(LiveSample s)
        {
            try
            {
                // Only adapters with a way out to a network, so virtual switches aren't counted twice.
                long rx = 0, tx = 0; var ids = "";
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel || n.NetworkInterfaceType == NetworkInterfaceType.Ppp) continue;
                    if (!n.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any) && !g.Address.Equals(System.Net.IPAddress.IPv6Any))) continue;
                    var st = n.GetIPStatistics(); rx += st.BytesReceived; tx += st.BytesSent; ids += n.Id;
                }
                double sec = _net.Elapsed.TotalSeconds;
                if (_rx >= 0 && ids == _nics && sec > 0.1) { s.Down = Math.Max(0, (rx - _rx) / sec); s.Up = Math.Max(0, (tx - _tx) / sec); }
                _rx = rx; _tx = tx; _nics = ids; _net.Restart();
            }
            catch { }
        }

        public static string Speed(double bytesPerSec) => bytesPerSec < 0 ? "–" : bytesPerSec < 1000 ? "0 KB/s" : Fmt.Bytes((long)bytesPerSec) + "/s";
    }

    static class Gpu
    {
        const string Dll = "nvml.dll";
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Util util);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Mem mem);
        [StructLayout(LayoutKind.Sequential)] struct Util { public uint gpu, memory; }
        [StructLayout(LayoutKind.Sequential)] struct Mem { public ulong total, free, used; }

        static readonly object Gate = new object();
        static bool _tried, _counterDead; static IntPtr _dev; static Dictionary<string, CounterSample> _last;

        public static void Read(LiveSample s)
        {
            lock (Gate)
            {
                if (!_tried) { _tried = true; try { if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out _dev) != 0) _dev = IntPtr.Zero; } catch { _dev = IntPtr.Zero; } }
                if (_dev != IntPtr.Zero)
                {
                    try
                    {
                        if (nvmlDeviceGetUtilizationRates(_dev, out var u) == 0) s.Gpu = (int)Math.Min(100, u.gpu);
                        if (nvmlDeviceGetTemperature(_dev, 0, out var t) == 0) s.GpuTemp = (int)t;
                        if (nvmlDeviceGetMemoryInfo(_dev, out var m) == 0) { s.GpuMem = (long)m.used; s.GpuMemTotal = (long)m.total; }
                        return;
                    }
                    catch { _dev = IntPtr.Zero; }
                }
                if (_counterDead) return;
                try
                {
                    // Like Task Manager: add up each engine, show the busiest one.
                    var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
                    var now = new Dictionary<string, CounterSample>(); var engines = new Dictionary<string, double>();
                    foreach (System.Collections.DictionaryEntry e in data)
                    {
                        var inst = (string)e.Key; var sample = ((InstanceData)e.Value).Sample; now[inst] = sample;
                        if (_last == null || !_last.TryGetValue(inst, out var old)) continue;
                        int at = inst.IndexOf("_luid_", StringComparison.Ordinal); var eng = at >= 0 ? inst.Substring(at) : inst;
                        engines.TryGetValue(eng, out var sum); engines[eng] = sum + CounterSample.Calculate(old, sample);
                    }
                    if (_last != null && engines.Count > 0) s.Gpu = (int)Math.Min(100, Math.Max(0, engines.Values.Max()));
                    _last = now;
                }
                catch { _counterDead = true; }
            }
        }
    }

    public sealed class DiskTemp { public int Number; public string Name; public int Temp, Warn; public bool Hot => Warn > 0 && Temp >= Warn; }

    public static class DiskTemps
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inLen, byte[] output, int outLen, out int returned, IntPtr overlapped);

        static Dictionary<int, string> _names;

        /// <summary>Drives that report a temperature. Opens each drive with no access rights at all, which is enough for this
        /// one question (IOCTL_STORAGE_QUERY_PROPERTY, StorageDeviceTemperatureProperty), so no admin is needed.</summary>
        public static List<DiskTemp> Sample; // README pictures only
        public static List<DiskTemp> Read()
        {
            if (Sample != null) return Sample;
            var list = new List<DiskTemp>();
            _names ??= Names();
            foreach (var n in _names.Keys.OrderBy(x => x))
            {
                try
                {
                    using var h = CreateFile(@"\\.\PhysicalDrive" + n, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;
                    var q = new byte[12]; q[0] = 52; var o = new byte[512];
                    if (!DeviceIoControl(h, 0x2D1400, q, q.Length, o, o.Length, out var got, IntPtr.Zero) || got < 28 || BitConverter.ToInt16(o, 12) < 1) continue;
                    int t = BitConverter.ToInt16(o, 26), warn = BitConverter.ToInt16(o, 10);
                    if (t > 0 && t < 120) list.Add(new DiskTemp { Number = n, Name = _names[n], Temp = t, Warn = warn > 20 && warn < 120 ? warn : 0 });
                }
                catch { }
            }
            return list;
        }

        static Dictionary<int, string> Names()
        {
            var d = new Dictionary<int, string>();
            try
            {
                using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName FROM MSFT_PhysicalDisk");
                foreach (ManagementObject o in s.Get()) if (int.TryParse(Convert.ToString(o["DeviceId"]), out var n)) d[n] = Convert.ToString(o["FriendlyName"])?.Trim();
            }
            catch { }
            return d;
        }
    }

    // ======================= before / after =======================
    public sealed class Snapshot
    {
        public long DiskFree, MemUsed;
        public static Snapshot Take() => new Snapshot { DiskFree = Sys.Disk().free, MemUsed = (long)Sys.Memory().used };
    }

    public static class Proof
    {
        public const long DiskMatters = 50_000_000, MemMatters = 200_000_000;

        /// <summary>Waits a moment so short-lived drops don't count, measures again and keeps the result.</summary>
        public static async System.Threading.Tasks.Task<ProofEntry> Finish(string action, Snapshot before)
        {
            await System.Threading.Tasks.Task.Delay(3000);
            var after = Snapshot.Take();
            var e = new ProofEntry { Date = DateTime.Now, Action = action, DiskBefore = before.DiskFree, DiskAfter = after.DiskFree, MemBefore = before.MemUsed, MemAfter = after.MemUsed };
            var P = Prefs.Shared;
            P.Proofs.Add(e); if (P.Proofs.Count > 60) P.Proofs.RemoveRange(0, P.Proofs.Count - 60);
            P.Save();
            return e;
        }

        public static string Verdict(ProofEntry e)
        {
            long disk = e.DiskAfter - e.DiskBefore, mem = e.MemBefore - e.MemAfter;
            var gains = new List<string>();
            if (disk >= DiskMatters) gains.Add(Fmt.Bytes(disk) + " more disk space");
            if (mem >= MemMatters) gains.Add(Fmt.Bytes(mem) + " less memory in use");
            return gains.Count > 0 ? string.Join(" and ", gains) + "." : "No real difference. Your PC was already in good shape here.";
        }

        // ---- startup time: the log is admin-only, so the helper answers with two numbers packed in its exit code ----
        /// <summary>Runs inside the admin helper. High half: latest startup. Low half: median of up to five before it. Tenths of a second.</summary>
        public static int PackBootTimes()
        {
            var b = SysInfo.BootTimes();
            if (b.Count == 0) return 3;
            int T(double s) => (int)Math.Max(1, Math.Min(32000, Math.Round(s * 10)));
            var old = b.Skip(1).Select(x => x.seconds).OrderBy(x => x).ToList();
            return (T(b[0].seconds) << 16) | (old.Count == 0 ? 0 : T(old[old.Count / 2]));
        }

        public static (double latest, double usual)? Unpack(int code) => code < 65536 ? ((double, double)?)null : ((code >> 16) / 10.0, (code & 0xFFFF) / 10.0);
    }
}
