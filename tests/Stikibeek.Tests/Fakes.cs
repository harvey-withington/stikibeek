namespace Stikibeek.Tests;

sealed class FakeWindows : IWindowSource
{
    public List<WindowInfo> Open { get; } = [];
    public IReadOnlyList<WindowInfo> List() => [.. Open];

    public static WindowInfo Window(int handle, string path, string title = "") =>
        new(handle, (uint)handle, Path.GetFileNameWithoutExtension(path), path, title, false, false, 400, 300);
}

sealed class FakeCapturer : ICapturer
{
    public CaptureResult Next { get; set; } = Picture(1);
    public int Calls;

    public CaptureResult Take(WindowInfo window)
    {
        Interlocked.Increment(ref Calls);
        return Next;
    }

    public static CaptureResult Picture(byte shade) =>
        new(CaptureStatus.Ok, new RawImage(10, 10, [.. Enumerable.Repeat(shade, 400)]));
}

static class NoUpdates
{
    public static readonly UpdateNews News = new(new Version(1, 0, 0), null, Stikibeek.Helper.UpdateStatus.None);
}

sealed class FakePc : IPcState
{
    public bool Disconnected { get; set; }
    public bool DisplayOff { get; set; }
}

sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch.AddYears(50);
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("stikibeek-test-").FullName;
    public void Dispose() => Directory.Delete(Path, recursive: true);
}
