using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Triforge.Launcher.Shell;

/// <summary>
/// Windows: the launcher's window has no frame of the system's (its title bar is in the page), and the system enlarges such a
/// window over the whole screen, the taskbar under it. Here it is given the screen's free place instead, wherever the taskbar
/// is and on whatever screen the window goes; beside a taskbar that hides by itself, a line is left for it to come back from.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class BesideTaskbar
{
    private const int kWindowProc = -4;                 // GWLP_WNDPROC
    private const uint kPosChanging = 0x46;             // WM_WINDOWPOSCHANGING
    private const uint kNoSize = 1, kNoOrder = 4, kNoActivate = 0x10;   // SWP_...
    private const uint kNearest = 2;                    // MONITOR_DEFAULTTONEAREST
    private const uint kHiddenBar = 0xb;                // ABM_GETAUTOHIDEBAREX
    private const int kLineLeft = 2;

    private delegate IntPtr WindowProc(IntPtr window, uint message, IntPtr w, IntPtr l);
    private static WindowProc s_own;                    // (kept: the system calls it as long as the window lives)
    private static IntPtr s_before;

    /// <summary>Once the window exists, from its thread.</summary>
    public static void Keep(IntPtr window)
    {
        if (window == IntPtr.Zero || s_own != null) return;
        s_own = Own;
        var own = Marshal.GetFunctionPointerForDelegate(s_own);
        s_before = IntPtr.Size == 8 ? SetWindowLongPtr(window, kWindowProc, own) : SetWindowLong(window, kWindowProc, own);
        // (it may have been made already enlarged, as it was left)
        if (IsZoomed(window) && GetWindowRect(window, out var now))
        {
            var r = FreePlace(now);
            SetWindowPos(window, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, kNoOrder | kNoActivate);
        }
    }

    private static IntPtr Own(IntPtr window, uint message, IntPtr w, IntPtr l)
    {
        if (message == kPosChanging && IsZoomed(window))
        {
            var p = Marshal.PtrToStructure<Pos>(l);
            if ((p.Flags & kNoSize) == 0)
            {
                var r = FreePlace(new Rect { Left = p.X, Top = p.Y, Right = p.X + p.Width, Bottom = p.Y + p.Height });
                p.X = r.Left; p.Y = r.Top; p.Width = r.Right - r.Left; p.Height = r.Bottom - r.Top;
                Marshal.StructureToPtr(p, l, false);
            }
        }
        return CallWindowProc(s_before, window, message, w, l);
    }

    /// <summary>The free place of the screen a rectangle is on.</summary>
    private static Rect FreePlace(Rect at)
    {
        var screen = new Screen { Size = Marshal.SizeOf<Screen>() };
        if (!GetMonitorInfo(MonitorFromRect(ref at, kNearest), ref screen)) return at;
        var free = screen.Work;
        for (uint edge = 0; edge < 4; edge++)   // left, top, right, bottom
        {
            var bar = new Bar { Size = Marshal.SizeOf<Bar>(), Edge = edge, Place = screen.Whole };
            if (SHAppBarMessage(kHiddenBar, ref bar) == IntPtr.Zero) continue;
            switch (edge)
            {
                case 0: free.Left = Math.Max(free.Left, screen.Whole.Left + kLineLeft); break;
                case 1: free.Top = Math.Max(free.Top, screen.Whole.Top + kLineLeft); break;
                case 2: free.Right = Math.Min(free.Right, screen.Whole.Right - kLineLeft); break;
                default: free.Bottom = Math.Min(free.Bottom, screen.Whole.Bottom - kLineLeft); break;
            }
        }
        return free;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Pos { public IntPtr Window, After; public int X, Y, Width, Height; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct Screen { public int Size; public Rect Whole, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct Bar { public int Size; public IntPtr Window; public uint Message, Edge; public Rect Place; public IntPtr More; }

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern IntPtr SetWindowLong(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] private static extern IntPtr CallWindowProc(IntPtr proc, IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect r);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref Rect r, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr screen, ref Screen info);
    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint message, ref Bar bar);
}
