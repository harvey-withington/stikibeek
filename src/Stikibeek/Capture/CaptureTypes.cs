namespace Stikibeek;

/// <summary>Names are sent to the phone page, which has a message for each (Phone_status_*).</summary>
enum CaptureStatus { Ok, Minimized, Closed, Blocked, NotResponding, NeedsHelper, Disconnected, NoPicture }

/// <summary>Uncompressed BGRA, top row first.</summary>
sealed record RawImage(int Width, int Height, byte[] Pixels)
{
    /// <summary>The share of pixels that are exactly black, from 0 to 1.</summary>
    public double BlackShare()
    {
        var black = 0;
        for (int i = 0; i < Pixels.Length; i += 4)
            if ((Pixels[i] | Pixels[i + 1] | Pixels[i + 2]) == 0) black++;
        return (double)black / (Width * Height);
    }

    /// <summary>Ignores the outer tenth, because a title bar can draw even when the content fails.</summary>
    public bool IsBlack()
    {
        for (int y = Height / 10; y < Height * 9 / 10; y++)
            for (int x = Width / 10; x < Width * 9 / 10; x++)
            {
                int i = (y * Width + x) * 4;
                if ((Pixels[i] | Pixels[i + 1] | Pixels[i + 2]) != 0) return false;
            }
        return true;
    }
}

enum CaptureMethod { Surface, PrintFull, PrintClassic, Graphics }

enum CaptureOutcome { Worked, Blank, Failed, Blocked, TimedOut, NoHelper, Skipped }

sealed record CaptureAttempt(CaptureMethod Method, CaptureOutcome Outcome, int Milliseconds);

sealed record CaptureResult(CaptureStatus Status, RawImage? Image = null)
{
    /// <summary>What was tried, in order. Shown in Diagnostics.</summary>
    public IReadOnlyList<CaptureAttempt> Attempts { get; init; } = [];
}

interface ICapturer
{
    CaptureResult Take(WindowInfo window);
}
