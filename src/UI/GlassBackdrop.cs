using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace SuperPC.UI
{
    /// <summary>
    /// The blurred desktop behind the main window. Windows' own Acrylic can only follow its small built-in corner radius,
    /// so this draws the blur in a separate window that sits right behind ours and is clipped to our corners.
    /// </summary>
    public sealed class GlassBackdrop : IDisposable
    {
        readonly IntPtr _main; readonly HwndSource _back; readonly object _queue; readonly Compositor _comp; readonly DesktopWindowTarget _target;
        readonly SpriteVisual _visual; readonly RectangleClip _clip; readonly Func<double> _radius; readonly WinEvent _onCloak; readonly IntPtr _hook;
        bool _cloaked, _dead;

        /// <summary>Returns null when Windows can't draw it; the caller then paints a solid background.</summary>
        public static GlassBackdrop Create(IntPtr main, Func<double> radius)
        {
            try { return new GlassBackdrop(main, radius); } catch (Exception) { return null; }
        }

        GlassBackdrop(IntPtr main, Func<double> radius)
        {
            _main = main; _radius = radius;
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions { Size = 12, Thread = 2, Apartment = 0 }, out _queue));
            _comp = new Compositor();
            // Popup; never activated, never in the taskbar or Alt+Tab.
            _back = new HwndSource(new HwndSourceParameters("Super PC glass") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20 | 0x00200000, Width = 1, Height = 1 });
            int on = 1; Core.Native.DwmSetWindowAttribute(_back.Handle, 17, ref on, 4); // host backdrop brush
            ((IInterop)(object)_comp).CreateDesktopWindowTarget(_back.Handle, false, out _target);
            _visual = _comp.CreateSpriteVisual(); _visual.Brush = _comp.CreateHostBackdropBrush();
            _clip = _comp.CreateRectangleClip(); _visual.Clip = _clip;
            _target.Root = _visual;
            HwndSource.FromHwnd(main).AddHook(Hook);
            // On another virtual desktop our window is cloaked, not hidden: follow it.
            _onCloak = (h, e, w, o, c, t, ms) => { if (w == _main && o == 0) { _cloaked = e == 0x8017; Sync(); } };
            _hook = SetWinEventHook(0x8017, 0x8018, IntPtr.Zero, _onCloak, System.Diagnostics.Process.GetCurrentProcess().Id, 0, 0);
            Sync();
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x47) Sync(); // WM_WINDOWPOSCHANGED
            return IntPtr.Zero;
        }

        void Sync()
        {
            if (_dead) return;
            if (_cloaked || IsIconic(_main) || !IsWindowVisible(_main)) { SetWindowPos(_back.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x80 | 0x10 | 0x4 | 0x2 | 0x1); return; }
            GetWindowRect(_main, out var r); float rad = (float)_radius();
            if (IsZoomed(_main))
            {
                // A maximized window hangs over the screen edge; the blur must not spill onto the next monitor.
                var mi = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(MonitorFromWindow(_main, 2), ref mi)) r = mi.Work;
                rad = 0;
            }
            int cx = r.R - r.L, cy = r.B - r.T;
            _visual.Size = new Vector2(cx, cy);
            // Half a pixel inside our own edge, so no light fringe shows around the window.
            _clip.Left = 0.5f; _clip.Top = 0.5f; _clip.Right = cx - 0.5f; _clip.Bottom = cy - 0.5f;
            _clip.TopLeftRadius = _clip.TopRightRadius = _clip.BottomLeftRadius = _clip.BottomRightRadius = new Vector2(rad);
            SetWindowPos(_back.Handle, _main, r.L, r.T, cx, cy, 0x10 | 0x40 | 0x200); // no activate, show, no owner z-order
        }

        public void Dispose()
        {
            if (_dead) return; _dead = true;
            try { UnhookWinEvent(_hook); _target.Root = null; _target.Dispose(); _back.Dispose(); _comp.Dispose(); } catch { }
            GC.KeepAlive(_queue);
        }

        // ---- interop ----
        [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int Size, Thread, Apartment; }
        [StructLayout(LayoutKind.Sequential)] struct Rc { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rc Monitor, Work; public int Flags; }
        delegate void WinEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInterop { void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out DesktopWindowTarget target); }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions o, [MarshalAs(UnmanagedType.IUnknown)] out object controller);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rc r);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo i);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent cb, int pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
    }
}
