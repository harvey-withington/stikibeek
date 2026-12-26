namespace Stikibeek.Tests;

public sealed class DiagnosticsTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(50);

    [Fact]
    public void The_report_explains_each_window_without_private_details()
    {
        var window = FakeWindows.Window(1, @"C:\Users\someone\Ups.exe", "Private title");
        var frame = new Frame(CaptureStatus.Ok, [1], "tag", Now.AddSeconds(-2), null)
        {
            Attempts = [new(CaptureMethod.Surface, CaptureOutcome.Failed, 3), new(CaptureMethod.Graphics, CaptureOutcome.Worked, 40)]
        };
        var report = DiagnosticsReport.Write(new(Now, true, false, false, null,
            new PhoneAccess(PhoneState.Working, new Uri("https://pc.tail1234.ts.net/"), 443, false, true), new AppSettings(),
            [new(window, frame, KeptAs.Parked)], [new(Guid.NewGuid(), "Other", null)]));

        Assert.Contains("Ups (400 x 300)", report);
        Assert.Contains("Copy of its surface: no usable picture, 3 ms", report);
        Assert.Contains("Windows Graphics Capture: worked, 40 ms", report);
        Assert.Contains("Last captured: 2 s ago", report);
        Assert.Contains("Last changed: not seen yet", report);
        Assert.Contains("When minimized: reopened off-screen", report);
        Assert.Contains("Other: Not running", report);
        Assert.DoesNotContain("Private", report);
        Assert.DoesNotContain("someone", report);
        Assert.DoesNotContain("ts.net", report);
    }

    [Fact]
    public void Every_method_outcome_and_state_has_words()
    {
        var keys = Enum.GetNames<CaptureMethod>().Select(n => $"Diag_Method_{n}")
            .Concat(Enum.GetNames<CaptureOutcome>().Select(n => $"Diag_Outcome_{n}"))
            .Concat(Enum.GetNames<KeptAs>().Where(n => n != nameof(KeptAs.Untouched)).Select(n => $"Diag_Kept_{n}"))
            .Concat(Enum.GetNames<WhenMinimized>().Select(n => $"Row_Minimized_{n}"))
            .Concat(Enum.GetNames<CaptureStatus>().Where(n => n != nameof(CaptureStatus.Ok)).SelectMany(n => new[] { $"Row_{n}", $"Phone_status_{n}" }));
        Assert.All(keys, k => Assert.False(string.IsNullOrEmpty(Strings.ResourceManager.GetString(k)), k));
    }
}
