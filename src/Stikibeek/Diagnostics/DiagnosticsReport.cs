using System.Reflection;
using System.Text;

namespace Stikibeek;

/// <summary>What to know about one shared window. Holds no title, because the report is meant to be passed on.</summary>
sealed record WindowDiagnosis(WindowInfo Window, Frame Frame, KeptAs Kept);

/// <summary>Everything the report describes, gathered at one moment.</summary>
sealed record Diagnosis(
    DateTimeOffset At, bool Disconnected, bool DisplayOff, bool HelperReady, string? ServerProblem,
    PhoneAccess Phone, AppSettings Settings, IReadOnlyList<WindowDiagnosis> Windows, IReadOnlyList<RegisteredApp> NotRunning);

/// <summary>Turns a diagnosis into text for the user to read or copy. Leaves out window titles and the phone address.</summary>
static class DiagnosticsReport
{
    public static string Write(Diagnosis now)
    {
        var text = new StringBuilder();
        void Line(string label, string value) => text.AppendLine($"{label}: {value}");

        Line(Strings.AppName, Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "");
        Line(Strings.Diag_Windows, Environment.OSVersion.Version.ToString());
        Line(Strings.Diag_Session, now.Disconnected ? Strings.Diag_Session_Off : Strings.Diag_Session_On);
        Line(Strings.Diag_Display, now.DisplayOff ? Strings.Diag_Off : Strings.Diag_On);
        Line(Strings.Diag_Helper, now.HelperReady ? Strings.Diag_Helper_Ready : Strings.Diag_Helper_Missing);
        Line(Strings.Diag_Page, now.ServerProblem ?? (now.Settings.Paused ? Strings.Status_Paused : Strings.Diag_Page_Works));
        Line(Strings.Tab_Phone, PhoneText.Describe(now.Phone));

        foreach (var (window, frame, kept) in now.Windows)
        {
            var size = window.Minimized ? "" : $" ({window.Width} x {window.Height})"; // Minimized windows report a placeholder.
            text.AppendLine().AppendLine(window.ProcessName + size);
            if (window.Elevated) text.AppendLine($"  {Strings.Diag_Elevated}");
            Line($"  {Strings.Diag_Result}", frame.Status == CaptureStatus.Ok ? Strings.Diag_Result_Ok : Word("Row", frame.Status));
            Line($"  {Strings.Diag_Captured}", Age(now.At, frame.CapturedAt));
            Line($"  {Strings.Diag_Changed}", Age(now.At, frame.ChangedAt));
            if (kept != KeptAs.Untouched) Line($"  {Strings.Row_WhenMinimized}", Word("Diag_Kept", kept));
            foreach (var attempt in frame.Attempts)
                Line($"  {Word("Diag_Method", attempt.Method)}", $"{Word("Diag_Outcome", attempt.Outcome)}, {attempt.Milliseconds} ms");
        }
        foreach (var app in now.NotRunning)
        {
            text.AppendLine();
            Line(app.ProcessName, Strings.Row_NotRunning);
        }
        return text.ToString().TrimEnd();
    }

    static string Age(DateTimeOffset now, DateTimeOffset? then) => then is { } time
        ? string.Format(Strings.Diag_Ago, (long)Math.Max(0, (now - time).TotalSeconds)) : Strings.Diag_Never;

    static string Word<T>(string group, T value) where T : struct, Enum =>
        Strings.ResourceManager.GetString($"{group}_{value}") ?? value.ToString();
}
