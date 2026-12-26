using System.Runtime.InteropServices;

namespace Stikibeek.Helper;

/// <summary>Where a window belongs, in its own scale. Maximized means it returns to full screen when opened.</summary>
sealed record SavedPlacement(int Left, int Top, int Right, int Bottom, bool Maximized);

/// <summary>Open behind other windows, open outside all displays, or back in its own place.</summary>
enum MoveKind : byte { Behind, Park, BackMinimized, BackOpen }

/// <summary>
/// Restores, parks and returns other apps' windows without giving them focus. Every request is queued for the
/// app rather than waited on, so an app that has stopped responding costs at most half a second.
/// Also compiled into the main app, which moves the windows of normal apps itself.
/// </summary>
static class WindowMover
{
    const int ShowMaximized = 3, ShowNoActivate = 4, ShowMinimizedNoActivate = 7;
    const int RestoreToMaximized = 2, AsyncPlacement = 4;
    const uint NoSize = 1, NoMove = 2, NoActivate = 0x10, AsyncPosition = 0x4000;
    const int VirtualLeft = 76, VirtualTop = 77, VirtualWidth = 78, Gap = 200;
    const int Tries = 20, TryMilliseconds = 25;
    static readonly IntPtr Bottom = 1;

    public static bool IsActive(IntPtr window) => GetForegroundWindow() == window;

    /// <summary>True if the window is open, but no display shows any part of it.</summary>
    public static bool IsOffScreen(IntPtr window) => !IsIconic(window) && MonitorFromWindow(window, 0) == IntPtr.Zero;

    public static SavedPlacement? Read(IntPtr window) => WindowBitmap.InOwnScale(window, () =>
    {
        var now = Placement.Empty;
        return GetWindowPlacement(window, ref now)
            ? new SavedPlacement(now.Normal.Left, now.Normal.Top, now.Normal.Right, now.Normal.Bottom,
                now.Show == ShowMaximized || (now.Flags & RestoreToMaximized) != 0)
            : null;
    });

    public static bool Move(IntPtr window, MoveKind kind, SavedPlacement saved) => kind switch
    {
        MoveKind.Behind => RestoreBehind(window, saved),
        MoveKind.Park => Park(window, saved),
        MoveKind.BackMinimized => Return(window, saved, minimized: true),
        MoveKind.BackOpen => Return(window, saved, minimized: false),
        _ => false
    };

    /// <summary>Opens a minimized window behind all others.</summary>
    static bool RestoreBehind(IntPtr window, SavedPlacement saved)
    {
        Place(window, saved, ShowNoActivate);
        SetWindowPos(window, Bottom, 0, 0, 0, 0, NoSize | NoMove | NoActivate | AsyncPosition);
        return Wait(() => !IsIconic(window));
    }

    /// <summary>Opens a window outside all displays, or moves it there.</summary>
    static bool Park(IntPtr window, SavedPlacement saved)
    {
        if (IsIconic(window)) Place(window, saved, ShowNoActivate);
        WindowBitmap.InOwnScale(window, () => SetWindowPos(window, Bottom,
            GetSystemMetrics(VirtualLeft) + GetSystemMetrics(VirtualWidth) + Gap, GetSystemMetrics(VirtualTop),
            0, 0, NoSize | NoActivate | AsyncPosition));
        return Wait(() => IsOffScreen(window));
    }

    /// <summary>Puts a window back where it belongs, on a display that exists now.</summary>
    static bool Return(IntPtr window, SavedPlacement saved, bool minimized)
    {
        var target = WindowBitmap.InOwnScale(window, () => OnScreen(saved));
        // Showing a window maximized also activates it, so do that only if the user is already in it.
        var show = minimized ? ShowMinimizedNoActivate
            : saved.Maximized && IsActive(window) ? ShowMaximized : ShowNoActivate;
        bool Done() => IsIconic(window) == minimized && (minimized || !IsOffScreen(window));

        Place(window, target, show);
        if (!Wait(Done)) return false;
        // Crossing to a display with another scale can make the app resize itself, so set it once more.
        if (Read(window) is { } now && now with { Maximized = target.Maximized } != target) Place(window, target, show);
        return Wait(Done);
    }

    static void Place(IntPtr window, SavedPlacement saved, int show) => WindowBitmap.InOwnScale(window, () =>
    {
        var next = Placement.Empty;
        GetWindowPlacement(window, ref next); // Keeps the rest as it is.
        next.Flags = AsyncPlacement | (saved.Maximized && show == ShowMinimizedNoActivate ? RestoreToMaximized : 0);
        next.Show = show;
        next.Normal = new Rect { Left = saved.Left, Top = saved.Top, Right = saved.Right, Bottom = saved.Bottom };
        return SetWindowPlacement(window, ref next);
    });

    /// <summary>The displays may have changed since the position was saved.</summary>
    static SavedPlacement OnScreen(SavedPlacement saved)
    {
        var rect = new Rect { Left = saved.Left, Top = saved.Top, Right = saved.Right, Bottom = saved.Bottom };
        if (MonitorFromRect(in rect, 0) != IntPtr.Zero) return saved;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromRect(in rect, 2), ref monitor)) return saved;
        int width = Math.Min(rect.Width, monitor.Work.Width), height = Math.Min(rect.Height, monitor.Work.Height);
        return saved with
        {
            Left = monitor.Work.Left, Top = monitor.Work.Top,
            Right = monitor.Work.Left + width, Bottom = monitor.Work.Top + height
        };
    }

    /// <summary>
    /// Needs the same answer twice in a row. For a moment while a window is being restored, it already counts as
    /// open but is still where Windows keeps minimized windows, which can be outside all displays.
    /// </summary>
    static bool Wait(Func<bool> done)
    {
        var before = false;
        for (int i = 0; i < Tries; i++)
        {
            var now = done();
            if (now && before) return true;
            before = now;
            Thread.Sleep(TryMilliseconds);
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Placement
    {
        public int Length, Flags, Show, MinX, MinY, MaxX, MaxY;
        public Rect Normal;
        public static Placement Empty => new() { Length = Marshal.SizeOf<Placement>() };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public Rect Screen, Work; public uint Flags; }

    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(in Rect rect, uint otherwise);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
