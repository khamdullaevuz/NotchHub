using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace NotchHub;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; public readonly int Width => Right - Left; public readonly int Height => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
    [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32")] public static extern bool IsClipboardFormatAvailable(uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLong(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLong(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc f, IntPtr data);
    [DllImport("user32")] private static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("shcore")] private static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);

    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const long WS_CAPTION = 0xC00000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
    public const uint SWP_NOACTIVATE = 0x10;
    public static readonly IntPtr Topmost = -1;

    public sealed record Screen(IntPtr Handle, RECT Full, RECT Work, double Scale, bool Primary);

    public static List<Screen> Screens()
    {
        var list = new List<Screen>();
        EnumDisplayMonitors(0, 0, (m, _, _, _) => { if (Read(m) is { } s) list.Add(s); return true; }, 0);
        return list;
    }

    public static Screen? Read(IntPtr m)
    {
        var i = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(m, ref i)) return null;
        var scale = GetDpiForMonitor(m, 0, out var x, out _) == 0 ? x / 96.0 : 1;
        return new(m, i.Monitor, i.Work, scale, (i.Flags & 1) != 0);
    }

    public static void AddExStyle(IntPtr h, long bits) => SetWindowLong(h, GWL_EXSTYLE, (IntPtr)((long)GetWindowLong(h, GWL_EXSTYLE) | bits));

    /// A game, film or presentation fills this screen, so stay out of its way.
    public static bool FullScreenOn(RECT full)
    {
        var h = GetForegroundWindow();
        if (h == 0 || !GetWindowRect(h, out var r)) return false;
        if (r.Left > full.Left || r.Top > full.Top || r.Right < full.Right || r.Bottom < full.Bottom) return false;
        if (((long)GetWindowLong(h, GWL_STYLE) & WS_CAPTION) == WS_CAPTION) return false;   // an ordinary maximised window
        var name = new StringBuilder(64); GetClassName(h, name, 64);
        return name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow");
    }

    /// The name people know, such as "Google Chrome", of the program behind a window.
    public static string AppName(IntPtr window)
    {
        try
        {
            GetWindowThreadProcessId(window, out var pid);
            using var p = Process.GetProcessById((int)pid);
            try { if (p.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } d) return d.Trim(); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            return p.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; }
    }
}
