using System.Collections.Concurrent;
using System.Diagnostics;

namespace Stikibeek;

/// <summary>
/// Copies the window's own surface if it has one. Otherwise tries the other methods, starting with the one
/// that last worked for the window.
/// </summary>
sealed class WindowCapturer(HelperClient normal, HelperClient elevated, GraphicsCapturer graphics, IPcState pc) : ICapturer
{
    static readonly TimeSpan HungPause = TimeSpan.FromSeconds(30);
    static readonly CaptureMethod[] Others = [CaptureMethod.PrintFull, CaptureMethod.PrintClassic, CaptureMethod.Graphics];

    readonly ConcurrentDictionary<IntPtr, CaptureMethod> lastWorked = new();
    readonly ConcurrentDictionary<IntPtr, DateTime> hungUntil = new();

    public CaptureResult Take(WindowInfo window)
    {
        var attempts = new List<CaptureAttempt>();
        return Take(window, attempts) with { Attempts = attempts };
    }

    CaptureResult Take(WindowInfo window, List<CaptureAttempt> attempts)
    {
        var handle = window.Handle;
        if (!Native.IsWindow(handle)) return new(CaptureStatus.Closed);
        if (Native.IsIconic(handle)) return new(CaptureStatus.Minimized);
        // Respect apps that ask Windows not to let them be captured.
        if (Native.GetWindowDisplayAffinity(handle, out var affinity) && affinity != 0) return new(CaptureStatus.Blocked);

        var disconnected = pc.Disconnected;
        var helperMissing = false;
        foreach (var method in Order(handle))
        {
            // A hung app costs seconds per try, so leave it alone for a while. Copying its surface is always safe.
            if (method != CaptureMethod.Surface && hungUntil.TryGetValue(handle, out var until) && DateTime.UtcNow < until)
                return new(CaptureStatus.NotResponding);

            var watch = Stopwatch.StartNew();
            var (outcome, image) = Try(method, window, disconnected);
            if (outcome == CaptureOutcome.Worked && method != CaptureMethod.Surface && image!.IsBlack()) outcome = CaptureOutcome.Blank;
            attempts.Add(new(method, outcome, (int)watch.ElapsedMilliseconds));
            switch (outcome)
            {
                case CaptureOutcome.Worked:
                    if (method != CaptureMethod.Surface) lastWorked[handle] = method;
                    return new(CaptureStatus.Ok, image);
                case CaptureOutcome.Blocked:
                    return new(CaptureStatus.Blocked);
                case CaptureOutcome.TimedOut:
                    hungUntil[handle] = DateTime.UtcNow + HungPause;
                    return new(CaptureStatus.NotResponding);
                case CaptureOutcome.NoHelper:
                    helperMissing = true;
                    break;
            }
        }
        if (window.Elevated && helperMissing) return new(CaptureStatus.NeedsHelper);
        return new(disconnected ? CaptureStatus.Disconnected : CaptureStatus.NoPicture);
    }

    (CaptureOutcome, RawImage?) Try(CaptureMethod method, WindowInfo window, bool disconnected)
    {
        if (method == CaptureMethod.Surface) return Result(SurfaceCapturer.Take(window.Handle));
        if (method == CaptureMethod.Graphics)
            // Windows supplies no frames while the session has no screen, so don't wait for one.
            return disconnected ? (CaptureOutcome.Skipped, null) : Result(graphics.Take(window.Handle));

        var (result, image) = (window.Elevated ? elevated : normal)
            .Print(window.Handle, method == CaptureMethod.PrintFull ? 2u : 0u);
        return result switch
        {
            HelperResult.Ok => Result(image),
            HelperResult.Blocked => (CaptureOutcome.Blocked, null),
            HelperResult.TimedOut => (CaptureOutcome.TimedOut, null),
            HelperResult.Unavailable => (CaptureOutcome.NoHelper, null),
            _ => (CaptureOutcome.Failed, null)
        };
    }

    static (CaptureOutcome, RawImage?) Result(RawImage? image) =>
        (image is null ? CaptureOutcome.Failed : CaptureOutcome.Worked, image);

    IEnumerable<CaptureMethod> Order(IntPtr handle) => Others
        .OrderBy(m => !lastWorked.TryGetValue(handle, out var best) || m != best)
        .Prepend(CaptureMethod.Surface);
}
