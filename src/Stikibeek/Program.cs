using Stikibeek.Helper;

namespace Stikibeek;

static class Program
{
    static string SettingsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stikibeek");

    /// <summary>
    /// --exit stops a running copy, and --uninstall also undoes what the app changed outside its folder.
    /// Both return 0 when no copy is running any more.
    /// </summary>
    [STAThread]
    static int Main(string[] arguments)
    {
        if (arguments.Contains("--exit")) return AppSignals.AskToExit(AppSignals.User) ? 0 : 1;
        if (arguments.Contains("--uninstall"))
        {
            if (!AppSignals.AskToExit(AppSignals.User)) return 1;
            Uninstaller.CleanUp(SettingsFolder);
            return 0;
        }
        // Set when Windows starts the app, so no window appears at sign-in.
        Run(background: arguments.Contains(WindowsStartup.BackgroundArgument));
        return 0;
    }

    static void Run(bool background)
    {
        var user = AppSignals.User;
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, AppSignals.ShowSettings(user));
        using var exit = new EventWaitHandle(false, EventResetMode.AutoReset, AppSignals.Exit(user));
        using var instance = new Mutex(true, AppSignals.Instance(user), out var first);
        if (!first)
        {
            // Already running: ask that copy to open Settings.
            if (!background) show.Set();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var services = new Services(SettingsFolder);
        Application.SetColorMode(Theme.ModeFor(services.Settings.Current.Appearance));
        services.Start();
        // Tells the updater that this version works.
        using var ready = new EventWaitHandle(services.ServerProblem is null, EventResetMode.ManualReset, AppSignals.Ready(user));

        var needsAttention = services.Settings.Current.Apps.Count == 0 || services.ServerProblem is not null;
        using var tray = new TrayContext(services, openSettings: needsAttention && !background);
        var showing = OnSignal(show, tray.ShowSettingsFromAnyThread);
        var exiting = OnSignal(exit, tray.ExitFromAnyThread);
        Application.Run(tray);
        showing.Unregister(null);
        exiting.Unregister(null);
    }

    static RegisteredWaitHandle OnSignal(WaitHandle signal, Action action) =>
        ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false);
}
