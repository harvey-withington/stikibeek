using System.Runtime.InteropServices;
using System.Security;
using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>The parts of the app, created once at startup.</summary>
sealed class Services : IDisposable
{
    readonly HelperClient normal = new(HelperLauncher.StartNormal);
    readonly HelperClient elevated = new(HelperLauncher.StartElevated);
    static readonly TimeSpan QuietBeforeUpdate = TimeSpan.FromMinutes(10);

    readonly HttpClient http = new();
    readonly HttpClient github = Releases.NewClient();
    readonly CancellationTokenSource closing = new();
    readonly WebServer web;
    readonly PcState pc;

    public Services(string settingsFolder)
    {
        var pc = new PcState();
        Settings = new SettingsStore(settingsFolder);
        Windows = new WindowFinder();
        Registry = new AppRegistry(Settings, Windows);
        Frames = new FrameStore(new WindowCapturer(normal, elevated, new GraphicsCapturer(), pc), TimeProvider.System);
        Phone = new PhoneAccessService(Settings, new TailscaleCli(), IsOurPageAsync);
        Keeper = new MinimizedKeeper(Settings, Windows, new WindowMoves(elevated), settingsFolder, TimeProvider.System);
        Updates = new UpdateService(Settings, UpdateStatus.Folder(AppContext.BaseDirectory), TimeProvider.System,
            cancel => Releases.FindNewestAsync(github, cancel), () => HelperLauncher.Installed && Tasks.Run(Tasks.Update),
            () => SettingsOpen || DateTimeOffset.UtcNow - web!.LastViewed < QuietBeforeUpdate, HelperLauncher.Installed);
        Pairing = new Pairing(Settings, TimeProvider.System);
        web = new WebServer(Settings, Registry, Frames, Pairing, pc, TimeProvider.System, () => Updates.News);
        this.pc = pc;
    }

    public SettingsStore Settings { get; }
    public IWindowSource Windows { get; }
    public AppRegistry Registry { get; }
    public FrameStore Frames { get; }
    public PhoneAccessService Phone { get; }
    public Pairing Pairing { get; }
    public MinimizedKeeper Keeper { get; }
    public UpdateService Updates { get; }
    /// <summary>An update would close the window under the user.</summary>
    public bool SettingsOpen { get; set; }
    public WindowsStartup Startup { get; } = new(Environment.ProcessPath!);

    /// <summary>Why the phone page isn't available, in words for the user, or null.</summary>
    public string? ServerProblem { get; private set; }

    public void Start()
    {
        var port = Settings.Current.Port;
        // Task.Run avoids waiting on the UI thread's own message loop.
        try { Task.Run(() => web.StartAsync(port)).GetAwaiter().GetResult(); }
        catch (IOException) { ServerProblem = string.Format(Strings.Problem_Port, port); }
        Keeper.Start();
        OfferStartup();
        _ = Task.Run(() => Updates.RunAsync(closing.Token));
    }

    /// <summary>Turns on starting with Windows the first time only, so the user's later choice sticks.</summary>
    void OfferStartup()
    {
        try
        {
            if (Settings.Current.StartupOffered) Startup.FollowMove(takeOver: HelperLauncher.Installed);
            else
            {
                Startup.Set(true);
                Settings.Update(s => s with { StartupOffered = true });
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Settings shows that it is off, and gives the reason if the user tries to turn it on.
        }
    }

    /// <summary>Returns false if there is no address, or another program is holding the clipboard.</summary>
    public bool CopyAddress()
    {
        if (Phone.Access is not { State: PhoneState.Working, Address: { } address }) return false;
        try
        {
            Clipboard.SetText(address.AbsoluteUri);
            return true;
        }
        catch (ExternalException) { return false; }
    }

    /// <summary>Captures every shared window once, unless there is a recent picture.</summary>
    public async Task<Diagnosis> DiagnoseAsync(CancellationToken cancel)
    {
        var open = await Task.Run(Registry.Shared, cancel);
        var frames = await Task.WhenAll(open.Select(w => Frames.GetAsync(w, cancel)));
        var windows = await Task.Run(() => open.Zip(frames, (w, f) => new WindowDiagnosis(w, f, Keeper.StateOf(w))).ToList(), cancel);
        return new(DateTimeOffset.UtcNow, pc.Disconnected, pc.DisplayOff, HelperLauncher.Installed, ServerProblem,
            Phone.Access, Settings.Current, windows, Registry.WithoutWindow(open));
    }

    async Task<bool> IsOurPageAsync(Uri address, CancellationToken cancel)
    {
        try
        {
            // The app isn't a paired phone, so it is refused, but only our page refuses in this way.
            using var response = await http.GetAsync(new Uri(address, "api/state"), cancel);
            return response.Headers.Contains(WebServer.PairingHeader);
        }
        catch (HttpRequestException) { return false; }
    }

    public void Dispose()
    {
        closing.Cancel();
        Keeper.Dispose();
        try { Task.Run(web.StopAsync).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { } // A viewer kept its connection open; we are exiting anyway.
        normal.Dispose();
        elevated.Dispose();
        http.Dispose();
        github.Dispose();
    }
}
