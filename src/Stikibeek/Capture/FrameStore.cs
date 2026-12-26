using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Stikibeek;

/// <summary>
/// The latest attempt for a window. When Status isn't Ok, Png is the last good picture and is out of date.
/// ChangedAt is null until the picture has been seen to change.
/// </summary>
sealed record Frame(CaptureStatus Status, byte[]? Png, string? Tag, DateTimeOffset? CapturedAt, DateTimeOffset? ChangedAt)
{
    /// <summary>What the latest attempt tried, in order.</summary>
    public IReadOnlyList<CaptureAttempt> Attempts { get; init; } = [];
}

/// <summary>Shares one capture between everyone who is watching. Keeps pictures in memory only.</summary>
sealed class FrameStore(ICapturer capturer, TimeProvider clock)
{
    static readonly TimeSpan Fresh = TimeSpan.FromSeconds(1.5), Forget = TimeSpan.FromMinutes(10);

    sealed class Entry
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public Frame? Frame;
        public DateTimeOffset AttemptedAt;
    }

    // The process id guards against Windows reusing a handle for another app.
    readonly ConcurrentDictionary<(IntPtr, uint), Entry> entries = new();

    public async Task<Frame> GetAsync(WindowInfo window, CancellationToken cancel)
    {
        var entry = entries.GetOrAdd((window.Handle, window.ProcessId), _ => new Entry());
        await entry.Gate.WaitAsync(cancel);
        try
        {
            if (entry.Frame is { } recent && clock.GetUtcNow() - entry.AttemptedAt < Fresh) return recent;
            var next = await Task.Run(() =>
            {
                var result = capturer.Take(window);
                return Next(entry.Frame, result) with { Attempts = result.Attempts };
            }, CancellationToken.None);
            entry.AttemptedAt = clock.GetUtcNow();
            entry.Frame = next;
            return next;
        }
        finally
        {
            entry.Gate.Release();
            Prune();
        }
    }

    Frame Next(Frame? old, CaptureResult result)
    {
        if (result.Image is not { } image)
            return (old ?? new Frame(result.Status, null, null, null, null)) with { Status = result.Status };
        var now = clock.GetUtcNow();
        var tag = $"{image.Width}x{image.Height}-{Convert.ToHexString(SHA256.HashData(image.Pixels))}";
        if (old?.Tag == tag) return old with { Status = CaptureStatus.Ok, CapturedAt = now };
        return new Frame(CaptureStatus.Ok, Encode(image), tag, now, old?.Tag is null ? null : now);
    }

    void Prune()
    {
        var limit = clock.GetUtcNow() - Forget;
        foreach (var (key, entry) in entries)
            if (entry.Frame is not null && entry.AttemptedAt < limit) entries.TryRemove(key, out _);
    }

    static byte[] Encode(RawImage image)
    {
        var pinned = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
        try
        {
            using var bitmap = new Bitmap(image.Width, image.Height, image.Width * 4,
                PixelFormat.Format32bppRgb, pinned.AddrOfPinnedObject());
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        finally { pinned.Free(); }
    }
}
