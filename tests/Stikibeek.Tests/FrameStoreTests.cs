namespace Stikibeek.Tests;

public sealed class FrameStoreTests
{
    readonly FakeCapturer capturer = new();
    readonly ManualClock clock = new();
    readonly WindowInfo window = FakeWindows.Window(1, @"C:\Apps\Ups.exe");
    readonly FrameStore frames;

    public FrameStoreTests() => frames = new FrameStore(capturer, clock);

    Task<Frame> Get() => frames.GetAsync(window, CancellationToken.None);
    Task<Frame> GetAfter(int seconds)
    {
        clock.Now += TimeSpan.FromSeconds(seconds);
        return Get();
    }

    [Fact]
    public async Task Several_viewers_cause_one_capture()
    {
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Get()));
        Assert.Equal(1, capturer.Calls);
    }

    [Fact]
    public async Task Captured_and_changed_times_are_separate()
    {
        var first = await Get();
        Assert.Null(first.ChangedAt); // Nothing to compare with yet, so don't claim a change.

        var same = await GetAfter(5);
        Assert.Equal(clock.Now, same.CapturedAt);
        Assert.Null(same.ChangedAt);

        capturer.Next = FakeCapturer.Picture(2);
        var changed = await GetAfter(5);
        Assert.Equal(clock.Now, changed.ChangedAt);
        Assert.NotEqual(first.Tag, changed.Tag);

        var still = await GetAfter(5);
        Assert.Equal(clock.Now, still.CapturedAt);
        Assert.Equal(changed.ChangedAt, still.ChangedAt);
    }

    [Fact]
    public async Task A_failure_keeps_the_old_picture_with_its_old_time()
    {
        var good = await Get();
        capturer.Next = new CaptureResult(CaptureStatus.Minimized);
        var bad = await GetAfter(60);
        Assert.Equal(CaptureStatus.Minimized, bad.Status);
        Assert.Equal(good.CapturedAt, bad.CapturedAt);
        Assert.Same(good.Png, bad.Png);
    }

    [Fact]
    public async Task A_reused_handle_does_not_show_the_previous_apps_picture()
    {
        await Get();
        capturer.Next = new CaptureResult(CaptureStatus.NoPicture);
        var other = await frames.GetAsync(window with { ProcessId = 99 }, CancellationToken.None);
        Assert.Null(other.Png);
    }

    [Fact]
    public void Black_check_ignores_the_edges()
    {
        var pixels = new byte[20 * 20 * 4];
        pixels[0] = 255; // A bright corner, such as a title bar.
        Assert.True(new RawImage(20, 20, pixels).IsBlack());
        pixels[(10 * 20 + 10) * 4] = 1;
        Assert.False(new RawImage(20, 20, pixels).IsBlack());
    }
}
