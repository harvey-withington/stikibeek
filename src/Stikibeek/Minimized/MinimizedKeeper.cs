using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>What currently happens to a window that was minimized.</summary>
enum KeptAs { Untouched, Behind, Parked, Failed }

/// <summary>
/// Windows stops drawing minimized windows. For apps where the user chose it, this opens them again behind other
/// windows or off-screen. A window goes back to its own place when the user switches to it, or when sharing ends.
/// </summary>
sealed class MinimizedKeeper : IDisposable
{
    static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(30), PauseAfterFight = TimeSpan.FromMinutes(5);
    const int MostFights = 3;

    readonly Lock gate = new();
    readonly SettingsStore settings;
    readonly IWindowSource windows;
    readonly IWindowMoves moves;
    readonly MovedWindows moved;
    readonly TimeProvider clock;
    readonly Func<IntPtr, bool> isActive;
    readonly Dictionary<IntPtr, DateTimeOffset> pausedUntil = [];
    readonly Dictionary<IntPtr, int> fights = []; // Times in a row that a parked window came back by itself.
    readonly System.Threading.Timer timer;
    bool stopped;

    /// <param name="isActive">Says whether the user is in a window. Replaced only in tests.</param>
    public MinimizedKeeper(
        SettingsStore settings, IWindowSource windows, IWindowMoves moves, string folder, TimeProvider clock,
        Func<IntPtr, bool>? isActive = null)
    {
        this.isActive = isActive ?? WindowMover.IsActive;
        this.settings = settings;
        this.windows = windows;
        this.moves = moves;
        this.clock = clock;
        moved = new MovedWindows(folder);
        timer = new(_ => { Check(); Schedule(Interval); });
    }

    public void Start()
    {
        settings.Changed += CheckSoon;
        CheckSoon();
    }

    public bool AnyMoved { get { lock (gate) return moved.All.Count > 0; } }

    public KeptAs StateOf(WindowInfo window)
    {
        lock (gate)
        {
            if (IsPaused(window.Handle)) return KeptAs.Failed;
            if (!moved.All.Any(m => m.Is(window))) return KeptAs.Untouched;
            return WindowMover.IsOffScreen(window.Handle) ? KeptAs.Parked : KeptAs.Behind;
        }
    }

    /// <summary>One round of looking after the windows. Runs every second.</summary>
    public void Check()
    {
        lock (gate)
        {
            if (stopped) return;
            var current = settings.Current;
            if (moved.All.Count == 0 && (current.Paused || current.Apps.All(a => a.WhenMinimized == WhenMinimized.Tell))) return;

            var open = windows.List();
            foreach (var entry in moved.All.ToList()) LookAfter(entry, open, current);
            foreach (var window in open)
            {
                var mode = ModeOf(window, current);
                if (mode != WhenMinimized.Tell && !IsPaused(window.Handle) && moves.CanMove(window)) Keep(window, mode);
            }
        }
    }

    /// <summary>Opens every moved window in its own place, and any shared window that is off-screen for another reason.</summary>
    public void BringBack()
    {
        lock (gate)
        {
            var open = windows.List();
            var shared = settings.Current.Apps;
            foreach (var window in open)
            {
                var entry = moved.All.FirstOrDefault(m => m.Is(window));
                var lost = entry is null && !window.Minimized && shared.Any(a => AppRegistry.Matches(a, window))
                    && WindowMover.IsOffScreen(window.Handle);
                if (entry is null && !lost) continue;
                var place = entry?.Before ?? WindowMover.Read(window.Handle);
                if (place is not null && moves.Move(window.Handle, window.Path, MoveKind.BackOpen, place) && entry is not null)
                    moved.Remove(entry);
            }
        }
    }

    void LookAfter(MovedWindow entry, IReadOnlyList<WindowInfo> open, AppSettings current)
    {
        var handle = new IntPtr(entry.Handle);
        if (open.FirstOrDefault(entry.Is) is not { } window)
        {
            // If it is only hidden, such as an app closed to the tray, it still needs to go back later.
            if (entry.Gone || open.Any(w => w.Handle == handle)) moved.Remove(entry);
            return;
        }
        if (!window.Minimized && isActive(handle))
        {
            // The user switched to it, so it is theirs again.
            if (moves.Move(handle, entry.Path, MoveKind.BackOpen, entry.Before)) moved.Remove(entry);
            return;
        }
        var mode = ModeOf(window, current);
        var wrongPlace = mode == WhenMinimized.Behind && WindowMover.IsOffScreen(handle);
        if (mode == WhenMinimized.Tell || wrongPlace) GiveBackMinimized(entry);
    }

    void Keep(WindowInfo window, WhenMinimized mode)
    {
        var entry = moved.All.FirstOrDefault(m => m.Is(window));
        // Read again, because this round may just have changed it.
        var minimized = Native.IsIconic(window.Handle);
        var cameBack = !minimized && entry is not null && mode == WhenMinimized.Park && !WindowMover.IsOffScreen(window.Handle);
        if (!minimized && !cameBack)
        {
            fights.Remove(window.Handle);
            return;
        }
        if (cameBack)
        {
            // Display changes move windows back once. An app that keeps doing it wins.
            var count = fights[window.Handle] = fights.GetValueOrDefault(window.Handle) + 1;
            if (count > MostFights)
            {
                fights.Remove(window.Handle);
                Pause(window.Handle, PauseAfterFight);
                return;
            }
        }
        if (entry is null)
        {
            if (WindowMover.Read(window.Handle) is not { } place) return;
            entry = new MovedWindow(window.Handle, window.ProcessId, window.Path, place);
            try { moved.Add(entry); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Pause(window.Handle, PauseAfterFailure);
                return; // Without a record it could get lost, so leave it minimized.
            }
        }
        var kind = mode == WhenMinimized.Park ? MoveKind.Park : MoveKind.Behind;
        if (!moves.Move(window.Handle, window.Path, kind, entry.Before)) Pause(window.Handle, PauseAfterFailure);
    }

    void GiveBackMinimized(MovedWindow entry)
    {
        if (moves.Move(new IntPtr(entry.Handle), entry.Path, MoveKind.BackMinimized, entry.Before)) moved.Remove(entry);
    }

    static WhenMinimized ModeOf(WindowInfo window, AppSettings current) => current.Paused ? WhenMinimized.Tell
        : current.Apps.FirstOrDefault(a => AppRegistry.Matches(a, window))?.WhenMinimized ?? WhenMinimized.Tell;

    bool IsPaused(IntPtr window) => pausedUntil.TryGetValue(window, out var until) && clock.GetUtcNow() < until;

    void Pause(IntPtr window, TimeSpan time)
    {
        foreach (var old in pausedUntil.Keys.Where(k => !Native.IsWindow(k)).ToList()) pausedUntil.Remove(old);
        pausedUntil[window] = clock.GetUtcNow() + time;
    }

    void CheckSoon() => Schedule(TimeSpan.Zero);

    void Schedule(TimeSpan delay)
    {
        try { timer.Change(delay, Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { } // The app is exiting.
    }

    /// <summary>Puts every window back. Any that can't be stays on record for the next start.</summary>
    public void Dispose()
    {
        settings.Changed -= CheckSoon;
        timer.Dispose();
        lock (gate)
        {
            if (stopped) return;
            stopped = true;
            foreach (var entry in moved.All.ToList())
                if (entry.Gone) moved.Remove(entry);
                else GiveBackMinimized(entry);
        }
    }
}
