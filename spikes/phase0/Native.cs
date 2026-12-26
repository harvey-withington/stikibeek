using System.Runtime.InteropServices;
using System.Text;

static class Native
{
    public const int ShowNoActivate = 4, ShowMinNoActive = 7;
    public const uint NoSize = 1, NoMove = 2, NoZOrder = 4, NoActivate = 0x10;
    public static readonly IntPtr Bottom = 1, TopMost = -1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Placement
    {
        public int Length, Flags, ShowCmd, MinX, MinY, MaxX, MaxY;
        public Rect Normal;
    }
    public delegate bool EnumProc(IntPtr h, IntPtr param);

    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr param);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] public static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr h, StringBuilder text, int max);
    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool LockWorkStation();
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);

    [DllImport("wtsapi32.dll")]
    static extern bool WTSQuerySessionInformation(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memory);

    // WTSINFOEX: Level, then (8-aligned) SessionId, SessionState, SessionFlags. Flags: 0 = locked, 1 = unlocked.
    public static string LockState()
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 25, out var buffer, out _)) return "unknown";
        try
        {
            return Marshal.ReadInt32(buffer, 16) switch { 0 => "locked", 1 => "unlocked", _ => "unknown" };
        }
        finally { WTSFreeMemory(buffer); }
    }

    // Disconnected means the session is attached to no screen, for example after closing Remote Desktop.
    public static string Session()
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 25, out var buffer, out _)) return "unknown";
        try { return Marshal.ReadInt32(buffer, 12) switch { 0 => "active", 4 => "disconnected", var s => $"state{s}" }; }
        finally { WTSFreeMemory(buffer); }
    }

    public delegate uint PowerCallback(IntPtr context, uint type, IntPtr setting);
    [StructLayout(LayoutKind.Sequential)]
    struct Subscribe { public PowerCallback Callback; public IntPtr Context; }
    [DllImport("powrprof.dll")]
    static extern uint PowerSettingRegisterNotification(in Guid setting, uint flags, in Subscribe recipient, out IntPtr handle);

    static readonly Subscribe Subscription = new() { Callback = OnPower };
    public static volatile string Display = "unknown";

    // GUID_CONSOLE_DISPLAY_STATE. POWERBROADCAST_SETTING is a GUID, a length, then the data.
    public static void WatchDisplay() => PowerSettingRegisterNotification(
        new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"), 2, Subscription, out _);

    static uint OnPower(IntPtr context, uint type, IntPtr setting)
    {
        if (type == 0x8013)
            Display = Marshal.ReadInt32(setting, 20) switch { 0 => "off", 1 => "on", 2 => "dimmed", _ => "unknown" };
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);

    public static uint IdleSeconds()
    {
        var info = new LastInput { Size = 8 };
        GetLastInputInfo(ref info);
        return ((uint)Environment.TickCount - info.Time) / 1000;
    }

    public static Rect RectOf(IntPtr h) { GetWindowRect(h, out var r); return r; }

    public static string ClassOf(IntPtr h)
    {
        var text = new StringBuilder(256);
        GetClassName(h, text, text.Capacity);
        return text.ToString();
    }

    public static List<IntPtr> WindowsOf(Func<uint, bool> process)
    {
        var found = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (!process(pid) || !IsWindowVisible(h)) return true;
            if (DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            var r = RectOf(h);
            if (IsIconic(h) || (r.Right - r.Left >= 100 && r.Bottom - r.Top >= 60)) found.Add(h);
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
