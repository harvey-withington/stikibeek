using Microsoft.Win32;

namespace Stikibeek;

enum StartupState { Off, On, BlockedByWindows }

/// <summary>Starts the app when the user signs in, using the per-user Run key.</summary>
/// <param name="root">Registry path under the current user. Tests use their own.</param>
sealed class WindowsStartup(string program, string root = @"Software\Microsoft\Windows\CurrentVersion")
{
    public const string BackgroundArgument = "--background";
    static string Name => Strings.AppName;

    string RunKey => $@"{root}\Run";
    // Where Windows records what the user turned off in Settings or Task Manager. An odd first byte means off.
    string ApprovedKey => $@"{root}\Explorer\StartupApproved\Run";

    public StartupState State
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(Name) is not string) return StartupState.Off;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(Name) is byte[] { Length: > 0 } choice && choice[0] % 2 == 1
                ? StartupState.BlockedByWindows : StartupState.On;
        }
    }

    /// <exception cref="UnauthorizedAccessException">A policy prevents it.</exception>
    public void Set(bool on)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) run.SetValue(Name, $"\"{program}\" {BackgroundArgument}");
        else run.DeleteValue(Name, throwOnMissingValue: false);
    }

    /// <summary>Corrects the entry if the app was moved, but leaves another working copy's entry alone.</summary>
    /// <param name="takeOver">True for the installed app, which replaces any other copy.</param>
    public void FollowMove(bool takeOver)
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        if (run?.GetValue(Name) is not string command) return;
        if (takeOver || !File.Exists(command.Split('"').ElementAtOrDefault(1))) Set(true);
    }
}
