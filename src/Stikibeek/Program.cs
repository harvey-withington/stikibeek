namespace Stikibeek;

static class Program
{
    const string InstanceName = @"Local\Stikibeek.Instance", ShowName = @"Local\Stikibeek.ShowSettings", ExitName = @"Local\Stikibeek.Exit";
    static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(20);

    static string SettingsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stikibeek");

    /// <summary>
    /// The installer uses --exit before replacing files, and --uninstall before removing them.
    /// Both return 0 when no copy is running any more.
    /// </summary>
    [STAThread]
    static int Main(string[] arguments)
    {
        if (arguments.Contains("--exit")) return AskToExit() ? 0 : 1;
        if (arguments.Contains("--uninstall"))
        {
            if (!AskToExit()) return 1;
            Uninstaller.CleanUp(SettingsFolder);
            return 0;
        }
        // Set when Windows starts the app, so no window appears at sign-in.
        Run(background: arguments.Contains(WindowsStartup.BackgroundArgument));
        return 0;
    }

    static void Run(bool background)
    {
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        using var exit = new EventWaitHandle(false, EventResetMode.AutoReset, ExitName);
        using var instance = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            // Already running: ask that copy to open Settings.
            if (!background) show.Set();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetColorMode(SystemColorMode.System);

        using var services = new Services(SettingsFolder);
        services.Start();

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

    /// <summary>Lets a running copy put windows back and stop. Returns false if it is still running after a while.</summary>
    static bool AskToExit()
    {
        if (!Mutex.TryOpenExisting(InstanceName, out var instance)) return true;
        using (instance)
        {
            if (EventWaitHandle.TryOpenExisting(ExitName, out var exit)) using (exit) exit.Set();
            try
            {
                if (!instance.WaitOne(ExitLimit)) return false;
            }
            catch (AbandonedMutexException) { } // It stopped without letting go, which is just as good.
            instance.ReleaseMutex();
            return true;
        }
    }
}