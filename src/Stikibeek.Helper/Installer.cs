using Microsoft.Win32;
using System.Diagnostics;

namespace Stikibeek.Helper;

/// <summary>
/// The installer's and updater's work that needs administrator rights. Everything is already in Program Files,
/// where only administrators can change it.
/// </summary>
static class Installer
{
    const int Ok = 0, Failed = 1, NotAdministrator = 5, WrongFolder = 7, NotAnApp = 8;
    static readonly TimeSpan CleanUpLimit = TimeSpan.FromMinutes(2), StopLimit = TimeSpan.FromSeconds(10);
    // Settings that make the .NET runtime load outside code. See docs/FINDINGS.md, section 12.
    static readonly string[] RuntimeSettings = ["CORECLR_", "DOTNET_", "COMPlus_", "COR_"];

    static string Folder => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

    public static string AllowedClient => Path.Combine(Folder, Protocol.AppProgram);

    static int Protected(Func<int> work) => !Environment.IsPrivilegedProcess ? NotAdministrator
        // Anywhere else, any program could replace our files and gain administrator rights.
        : !Protocol.IsProtected(Folder) ? WrongFolder : work();

    public static int Register() => Protected(() =>
    {
        AppSignals.RememberUser();
        var (user, helper) = (AppSignals.User, Environment.ProcessPath!);
        try
        {
            Tasks.Create(Tasks.Helper, helper, "--task", user, TaskRights.UserAsAdministrator, Folder);
            Tasks.Create(Tasks.Start, AllowedClient, "--background", user, TaskRights.User, Folder);
            Tasks.Create(Tasks.Update, helper, "--update", user, TaskRights.Windows, Folder);
            return Ok;
        }
        catch (IOException) { return Failed; }
    });

    /// <summary>Stops the app, wherever it runs from, and the helpers in this folder.</summary>
    public static int StopApp()
    {
        if (!AppSignals.AskToExit(AppSignals.User)) return Failed;
        if (Environment.IsPrivilegedProcess) AppFolder.StopAll(Folder, StopLimit);
        return Ok;
    }

    public static int Unregister() => Protected(() =>
    {
        if (StopApp() != Ok) return Failed;
        var start = new ProcessStartInfo(AllowedClient, ["--uninstall"]) { UseShellExecute = false };
        foreach (var name in start.Environment.Keys.Where(k => RuntimeSettings.Any(
            r => k.StartsWith(r, StringComparison.OrdinalIgnoreCase))).ToList()) start.Environment.Remove(name);
        using (var cleanUp = Process.Start(start)!) cleanUp.WaitForExit(CleanUpLimit);
        foreach (var task in Tasks.All) Tasks.Delete(task);
        AppSignals.ForgetMachine();
        return Ok;
    });

    /// <summary>Adds one app to the list the elevated helper may work with.</summary>
    public static int Allow(string program) => Protected(() => AdminApps.Machine.Add(program) ? Ok : NotAnApp);

    /// <summary>Started by the task. Continues in a copy, because the installer replaces this file.</summary>
    public static int StartUpdate() => Protected(() =>
    {
        var folder = Directory.CreateDirectory(UpdateStatus.Folder(Folder)).FullName;
        var copy = Path.Combine(folder, Protocol.HelperProgram);
        try { File.Copy(Environment.ProcessPath!, copy, overwrite: true); }
        catch (IOException) { return Failed; } // An update is already running.
        using var process = Process.Start(new ProcessStartInfo(copy, ["--apply-update"]) { UseShellExecute = false });
        return Ok;
    });

    /// <summary>Runs in the copy, one folder below the app.</summary>
    public static int ApplyUpdate() => Protected(() =>
    {
        using var actions = new UpdateActions(Path.GetDirectoryName(Folder)!, Registry.LocalMachine);
        try { return new Updater(actions).Run() is UpdateStep.None or UpdateStep.Installed ? Ok : Failed; }
        catch (HttpRequestException) { return Failed; } // Nothing was changed yet.
    });
}