using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Stikibeek.Helper;

namespace Stikibeek.Tests;

/// <summary>Moves real windows. Calls Check directly instead of starting the timer.</summary>
[Collection("Real windows")] // One at a time, so they don't disturb each other.
public sealed class MinimizedKeeperTests : IDisposable
{
    readonly TempFolder folder = new();
    readonly ManualClock clock = new();
    readonly SettingsStore settings;
    readonly AppRegistry registry;
    readonly List<LiveWindow> live = [];
    readonly LiveSource source;
    readonly MinimizedKeeper keeper;
    readonly WindowMoves moves = new(new HelperClient(() => null));
    IntPtr active;

    /// <summary>The app's own finder skips windows of its own process, so describe the test windows here.</summary>
    sealed class LiveSource(List<LiveWindow> live) : IWindowSource
    {
        public bool Elevated { get; set; }
        public IReadOnlyList<WindowInfo> List() => [.. live.Where(w => Native.IsWindow(w.Handle)).Select(w =>
            new WindowInfo(w.Handle, (uint)Environment.ProcessId, "Ups", @"C:\Apps\Ups.exe", "",
                Native.IsIconic(w.Handle), Elevated, 300, 200))];
    }

    public MinimizedKeeperTests()
    {
        settings = new SettingsStore(folder.Path);
        source = new LiveSource(live);
        registry = new AppRegistry(settings, source);
        keeper = NewKeeper();
    }

    MinimizedKeeper NewKeeper() => new(settings, source, moves, folder.Path, clock, w => w == active);

    public void Dispose()
    {
        keeper.Dispose();
        live.ForEach(w => w.Dispose());
        folder.Dispose();
    }

    LiveWindow Open(WhenMinimized choice, int scaling = LiveWindow.Unaware)
    {
        var window = new LiveWindow(scaling);
        live.Add(window);
        window.Do(f => f.Bounds = new Rectangle(120, 90, 400, 300));
        registry.Register(source.List()[0]);
        registry.Change(settings.Current.Apps[0].Id, a => a with { WhenMinimized = choice });
        return window;
    }

    static void Minimize(LiveWindow window)
    {
        window.Do(f => f.WindowState = FormWindowState.Minimized);
        Assert.True(Native.IsIconic(window.Handle));
    }

    string Record => File.ReadAllText(Path.Combine(folder.Path, "moved-windows.json"));

    [Fact]
    public void By_default_nothing_is_touched()
    {
        var window = Open(WhenMinimized.Tell);
        Minimize(window);
        keeper.Check();
        Assert.True(Native.IsIconic(window.Handle));
        Assert.False(keeper.AnyMoved);
    }

    [Theory]
    [InlineData(false, LiveWindow.Unaware)]
    [InlineData(true, LiveWindow.Unaware)]
    [InlineData(true, LiveWindow.PerMonitor)]
    public void A_minimized_window_is_reopened_without_focus_and_goes_back_exactly(bool park, int scaling)
    {
        var window = Open(park ? WhenMinimized.Park : WhenMinimized.Behind, scaling);
        Minimize(window);
        var before = WindowMover.Read(window.Handle);
        var foreground = GetForegroundWindow();

        keeper.Check();
        Assert.False(Native.IsIconic(window.Handle));
        Assert.Equal(park, WindowMover.IsOffScreen(window.Handle));
        Assert.Equal(park ? KeptAs.Parked : KeptAs.Behind, keeper.StateOf(source.List()[0]));
        Assert.NotEqual(window.Handle, GetForegroundWindow());
        Assert.Equal(foreground, GetForegroundWindow());

        // It is really being drawn again.
        var image = SurfaceCapturer.Take(window.Handle);
        for (int i = 0; i < 20 && image is null; i++) { Thread.Sleep(100); image = SurfaceCapturer.Take(window.Handle); }
        Assert.NotNull(image);

        settings.Update(s => s with { Paused = true });
        keeper.Check();
        Assert.True(Native.IsIconic(window.Handle));
        Assert.Equal(before, WindowMover.Read(window.Handle));
        Assert.False(keeper.AnyMoved);
    }

    [Fact]
    public void Switching_to_a_parked_window_gives_it_back_open()
    {
        var window = Open(WhenMinimized.Park);
        var before = WindowMover.Read(window.Handle);
        Minimize(window);
        keeper.Check();
        active = window.Handle;
        keeper.Check();
        Assert.False(Native.IsIconic(window.Handle));
        Assert.Equal(before, WindowMover.Read(window.Handle));
        Assert.False(keeper.AnyMoved);

        active = 0;
        keeper.Check(); // It stays where the user has it until they minimize it again.
        Assert.False(WindowMover.IsOffScreen(window.Handle));
    }

    [Fact]
    public void A_separate_program_is_parked_and_recovered_after_a_crash()
    {
        using var program = System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory, "charmap.exe"));
        try
        {
            var finder = new WindowFinder();
            WindowInfo? Find() => finder.List().FirstOrDefault(w => w.ProcessId == program.Id);
            WindowInfo? found = null;
            for (int i = 0; i < 100 && (found = Find()) is null; i++) Thread.Sleep(100);
            Assert.NotNull(found);
            var before = WindowMover.Read(found.Handle)!;
            Assert.True(WindowMover.Move(found.Handle, MoveKind.BackMinimized, before));

            registry.Register(found);
            registry.Change(settings.Current.Apps[0].Id, a => a with { WhenMinimized = WhenMinimized.Park });
            // Never disposed, like a crash.
            new MinimizedKeeper(settings, finder, moves, folder.Path, clock).Check();
            Assert.True(WindowMover.IsOffScreen(found.Handle));

            using var next = new MinimizedKeeper(settings, finder, moves, folder.Path, clock);
            next.BringBack();
            Assert.False(WindowMover.IsOffScreen(found.Handle));
            Assert.Equal(before, WindowMover.Read(found.Handle));
        }
        finally { program.Kill(); }
    }

    [Fact]
    public void A_maximized_window_still_opens_maximized_afterwards()
    {
        var window = Open(WhenMinimized.Park);
        window.Do(f => f.WindowState = FormWindowState.Maximized);
        Minimize(window);
        keeper.Check();
        Assert.True(WindowMover.IsOffScreen(window.Handle));
        keeper.Dispose();
        Assert.True(Native.IsIconic(window.Handle));
        Assert.True(WindowMover.Read(window.Handle)!.Maximized);
    }

    [Fact]
    public void After_a_crash_the_next_start_still_knows_where_the_window_belongs()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        var before = WindowMover.Read(window.Handle);
        keeper.Check();

        // A new copy starts while the old one never cleaned up. The user has since chosen to leave windows alone.
        registry.Change(settings.Current.Apps[0].Id, a => a with { WhenMinimized = WhenMinimized.Tell });
        using var next = NewKeeper();
        next.Check();
        Assert.True(Native.IsIconic(window.Handle));
        Assert.Equal(before, WindowMover.Read(window.Handle));
        Assert.Equal("[]", Record);
    }

    [Fact]
    public void Exit_puts_windows_back()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        keeper.Check();
        keeper.Dispose();
        Assert.True(Native.IsIconic(window.Handle));
        Assert.Equal("[]", Record);
    }

    [Fact]
    public void Bring_back_opens_moved_and_lost_windows_on_screen()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        keeper.Check();
        // Lose the record, as if the file had been damaged.
        File.WriteAllText(Path.Combine(folder.Path, "moved-windows.json"), "{ not json");
        using var next = NewKeeper();
        Assert.False(next.AnyMoved);
        next.BringBack();
        Assert.False(Native.IsIconic(window.Handle));
        Assert.False(WindowMover.IsOffScreen(window.Handle));

        keeper.BringBack();
        Assert.False(WindowMover.IsOffScreen(window.Handle));
        Assert.False(keeper.AnyMoved);
        keeper.Check(); // Open windows are left alone.
        Assert.False(WindowMover.IsOffScreen(window.Handle));
    }

    [Fact]
    public void A_place_on_a_display_that_is_gone_is_replaced()
    {
        var window = Open(WhenMinimized.Tell);
        Assert.True(WindowMover.Move(window.Handle, MoveKind.BackOpen, new SavedPlacement(90000, 90000, 90400, 90300, false)));
        Assert.False(WindowMover.IsOffScreen(window.Handle));
    }

    [Fact]
    public void A_window_that_keeps_coming_back_wins()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        keeper.Check();
        for (int i = 0; i < 4; i++)
        {
            window.Do(f => f.Location = new Point(50, 50));
            keeper.Check();
        }
        Assert.False(WindowMover.IsOffScreen(window.Handle));
        Assert.Equal(KeptAs.Failed, keeper.StateOf(source.List()[0]));
        clock.Now += TimeSpan.FromMinutes(6);
        keeper.Check();
        Assert.True(WindowMover.IsOffScreen(window.Handle));
    }

    [Fact]
    public void A_hung_app_holds_things_up_only_briefly()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        using var release = new ManualResetEventSlim();
        window.Hang(release);
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            keeper.Check();
            Assert.InRange(watch.Elapsed.TotalSeconds, 0, 3);
            watch.Restart();
            keeper.Check(); // Left alone for a while.
            Assert.InRange(watch.Elapsed.TotalSeconds, 0, 0.4);
        }
        finally { release.Set(); }
    }

    [Fact]
    public void Administrator_apps_and_unsaved_places_are_left_minimized()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        source.Elevated = true;
        keeper.Check();
        Assert.True(Native.IsIconic(window.Handle));

        source.Elevated = false;
        // A folder with the temporary file's name makes saving fail.
        Directory.CreateDirectory(Path.Combine(folder.Path, "moved-windows.json.tmp"));
        keeper.Check();
        Assert.True(Native.IsIconic(window.Handle));
        Assert.Equal(KeptAs.Failed, keeper.StateOf(source.List()[0]));
    }

    [Fact]
    public void Closed_windows_are_forgotten()
    {
        var window = Open(WhenMinimized.Park);
        Minimize(window);
        keeper.Check();
        live.Remove(window);
        window.Dispose();
        keeper.Check();
        Assert.False(keeper.AnyMoved);
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
}
