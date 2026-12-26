using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using Stikibeek.Helper;

namespace Stikibeek.Tests;

/// <summary>Uses the real helper program and real windows.</summary>
[Collection("Real windows")] // One at a time, so they don't disturb each other.
public sealed class HelperTests : IDisposable
{
    static readonly string Program = typeof(HelperTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "HelperProgram").Value!;

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    readonly HelperClient helper = new(() => HelperLauncher.StartNormal(Program));

    public void Dispose() => helper.Dispose();

    [Theory]
    [InlineData(LiveWindow.Unaware)]
    [InlineData(LiveWindow.PerMonitor)]
    public void The_window_fills_the_picture_in_the_right_colors(int scaling)
    {
        using var window = new LiveWindow(scaling);
        // Windows draws a new window's title bar first, so allow a moment for the content.
        var seen = "";
        for (int i = 0; i < 20 && seen != "Ok red red"; i++)
        {
            Thread.Sleep(100);
            var (result, image) = helper.Print(window.Handle, 2);
            seen = $"{result} {ColorAt(image, 0.5)} {ColorAt(image, 0.9)}";
        }
        Assert.Equal("Ok red red", seen);
    }

    [Theory]
    [InlineData(LiveWindow.Unaware)]
    [InlineData(LiveWindow.PerMonitor)]
    public void Details_drawn_outside_normal_painting_are_included(int scaling)
    {
        using var window = new LiveWindow(scaling);
        var seen = "";
        for (int i = 0; i < 20 && seen != "blue red"; i++)
        {
            Thread.Sleep(100);
            window.AddDetail();
            var image = SurfaceCapturer.Take(window.Handle);
            seen = $"{ColorAt(image, 0.5)} {ColorAt(image, 0.9)}";
        }
        Assert.Equal("blue red", seen);
        Assert.Equal("blue", ColorAt(SurfaceCapturer.Take(window.Handle), 0.05));
    }

    [Fact]
    public void Blank_content_is_left_to_other_methods()
    {
        using var window = new LiveWindow(color: Color.Black);
        Thread.Sleep(300);
        helper.Print(window.Handle, 2); // Can add a title bar to the surface, which must not make it look usable.
        Assert.Null(SurfaceCapturer.Take(window.Handle));
    }

    [Fact]
    public void Another_window_on_top_never_shows()
    {
        using var window = new LiveWindow();
        using var cover = new LiveWindow(color: Color.Lime);
        SetWindowPos(window.Handle, 0, 100, 100, 0, 0, 0x15);
        SetWindowPos(cover.Handle, -1, 50, 50, 600, 500, 0x10);
        Thread.Sleep(500);
        Assert.Equal("red", ColorAt(SurfaceCapturer.Take(window.Handle), 0.5));
    }

    [Fact]
    public void A_hung_app_does_not_delay_copying_its_surface()
    {
        using var window = new LiveWindow();
        using var release = new ManualResetEventSlim();
        window.Hang(release);
        try
        {
            var watch = Stopwatch.StartNew();
            SurfaceCapturer.Take(window.Handle);
            Assert.InRange(watch.Elapsed.TotalSeconds, 0, 2);
        }
        finally { release.Set(); }
    }

    static string ColorAt(RawImage? image, double part)
    {
        if (image is null) return "none";
        var at = ((int)(image.Height * part) * image.Width + (int)(image.Width * part)) * 4;
        var (blue, green, red) = (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
        if ((red, green, blue) == (0, 0, 255)) return "blue";
        return (red, green, blue) == (255, 0, 0) ? "red" : $"({red},{green},{blue}) in {image.Width}x{image.Height}";
    }

    [Fact]
    public void A_missing_window_fails_without_breaking_the_helper()
    {
        Assert.Equal(HelperResult.Failed, helper.Print(0x7FFFFFF0, 2).Result);
        using var window = new LiveWindow();
        Assert.Equal(HelperResult.Ok, helper.Print(window.Handle, 2).Result);
    }

    [Fact]
    public void A_hung_app_gives_up_in_time_and_the_next_picture_works()
    {
        using var hung = new LiveWindow();
        using var healthy = new LiveWindow();
        using var release = new ManualResetEventSlim();
        hung.Hang(release);
        try
        {
            var watch = Stopwatch.StartNew();
            Assert.Equal(HelperResult.TimedOut, helper.Print(hung.Handle, 2).Result);
            Assert.InRange(watch.Elapsed.TotalSeconds, 4, 12);
            Assert.Equal(HelperResult.Ok, helper.Print(healthy.Handle, 2).Result);
        }
        finally { release.Set(); }
    }

    [Fact]
    public void The_helper_program_parks_a_window_and_puts_it_back()
    {
        using var window = new LiveWindow();
        var place = WindowMover.Read(window.Handle)!;
        Assert.Equal(HelperResult.Ok, helper.Move(window.Handle, MoveKind.Park, place));
        Assert.True(WindowMover.IsOffScreen(window.Handle));
        Assert.Equal(HelperResult.Ok, helper.Move(window.Handle, MoveKind.BackMinimized, place));
        Assert.True(Native.IsIconic(window.Handle));
        Assert.Equal(place, WindowMover.Read(window.Handle));
    }

    [Fact]
    public void A_helper_that_cannot_start_is_unavailable()
    {
        using var none = new HelperClient(() => HelperLauncher.StartNormal(@"C:\does-not-exist.exe"));
        Assert.Equal(HelperResult.Unavailable, none.Print(1, 2).Result);
    }
}
