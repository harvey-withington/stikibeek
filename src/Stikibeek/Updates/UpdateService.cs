using System.Reflection;
using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>What the app knows about updates.</summary>
/// <param name="Newer">A newer release, or null.</param>
/// <param name="Last">How the latest update went, or how far the running one is.</param>
/// <param name="Running">An update has been started and hasn't ended.</param>
/// <param name="NotStarted">The latest attempt to update never began.</param>
sealed record UpdateNews(Version Current, Release? Newer, UpdateStatus Last, bool CheckFailed = false,
    bool Running = false, bool NotStarted = false);

/// <summary>
/// Looks for new releases, and starts the updater when the user, or their setting, says so. The updater runs outside
/// the app and decides for itself what to install. See docs/DECISIONS.md, section 5.
/// </summary>
/// <param name="find">Asks GitHub for the newest release.</param>
/// <param name="start">Starts the updater, and says whether that worked.</param>
/// <param name="busy">True while someone is viewing, or is in Settings.</param>
/// <param name="installed">Only the installed app can update itself.</param>
sealed class UpdateService(SettingsStore settings, string statusFolder, TimeProvider clock,
    Func<CancellationToken, Task<Release?>> find, Func<bool> start, Func<bool> busy, bool installed)
{
    static readonly TimeSpan Round = TimeSpan.FromSeconds(30), CheckEvery = TimeSpan.FromHours(6);
    static readonly TimeSpan Look = TimeSpan.FromMilliseconds(500), BeginLimit = TimeSpan.FromSeconds(30);
    /// <summary>Longer than any step takes. After this the updater must have been stopped, such as by a power cut.</summary>
    static readonly TimeSpan StepLimit = TimeSpan.FromMinutes(12);

    public static readonly Version ThisVersion = Assembly.GetExecutingAssembly().GetName().Version is { } v
        ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    readonly Lock gate = new();
    DateTimeOffset nextCheck = DateTimeOffset.MinValue;
    Version? tried; // Started automatically, so don't start it again.

    public UpdateNews News { get; private set; } = new(ThisVersion, null, UpdateStatus.Read(statusFolder));

    public bool Installed => installed;

    /// <summary>May be raised on any thread.</summary>
    public event Action? Changed;

    public async Task RunAsync(CancellationToken cancel)
    {
        // The new version starts before the updater has finished, so follow it to the end.
        if (InProgress(News.Last.Step) && !Abandoned())
        {
            Publish(n => n with { Running = true });
            _ = FollowAsync(DateTime.MinValue);
        }
        try
        {
            while (true)
            {
                await Task.Delay(Round, clock, cancel);
                await RoundAsync(cancel);
            }
        }
        catch (OperationCanceledException) { } // The app is exiting.
    }

    public async Task RoundAsync(CancellationToken cancel)
    {
        var choice = settings.Current.Updates;
        if (choice == UpdateChoice.Off) return;
        if (clock.GetUtcNow() >= nextCheck) await CheckAsync(cancel);
        else Publish(n => n with { Last = LastOf(n) });
        if (choice != UpdateChoice.Automatic || News.Newer is not { } newer || newer.Version == tried || busy()) return;
        // One that was undone may be tried again by hand, but not by itself.
        if (News.Last.Step == UpdateStep.WentBack && News.Last.Version == newer.Version) return;
        tried = newer.Version;
        Install();
    }

    /// <summary>Asks now, whatever the setting.</summary>
    public async Task CheckAsync(CancellationToken cancel)
    {
        nextCheck = clock.GetUtcNow() + CheckEvery;
        try
        {
            var newest = await find(cancel);
            Publish(n => n with { Newer = newest?.Version > ThisVersion ? newest : null, Last = LastOf(n), CheckFailed = false });
        }
        catch (HttpRequestException) { Publish(n => n with { Last = LastOf(n), CheckFailed = true }); }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested) { Publish(n => n with { Last = LastOf(n), CheckFailed = true }); }
    }

    /// <summary>Starts the updater, unless it is already running. The news says how it goes.</summary>
    public void Install()
    {
        lock (gate)
        {
            if (News.Running) return;
            News = News with { Running = true, NotStarted = false, Last = UpdateStatus.None };
        }
        Changed?.Invoke();
        var before = UpdateStatus.WrittenAt(statusFolder);
        if (start()) _ = FollowAsync(before);
        else End(notStarted: true);
    }

    /// <summary>Follows the updater's notes until it ends. It usually closes this copy of the app before that.</summary>
    /// <param name="before">When the notes were last written before it started.</param>
    async Task FollowAsync(DateTime before)
    {
        var began = clock.GetUtcNow();
        while (true)
        {
            // Goes by the time, because the same version can fail twice in the same way.
            if (UpdateStatus.WrittenAt(statusFolder) != before)
            {
                var step = UpdateStatus.Read(statusFolder);
                if (!InProgress(step.Step) && step != UpdateStatus.None || Abandoned())
                {
                    End(notStarted: false);
                    return;
                }
                if (step != UpdateStatus.None) Publish(n => n with { Last = step }); // None: it is being written right now.
            }
            else if (clock.GetUtcNow() - began > BeginLimit)
            {
                End(notStarted: true);
                return;
            }
            await Task.Delay(Look, clock);
        }
    }

    void End(bool notStarted) =>
        Publish(n => n with { Running = false, NotStarted = notStarted, Last = UpdateStatus.Read(statusFolder) });

    bool Abandoned() => clock.GetUtcNow() - UpdateStatus.WrittenAt(statusFolder) > StepLimit;

    static bool InProgress(UpdateStep step) => step is UpdateStep.Downloading or UpdateStep.Installing;

    /// <summary>While an update runs, only following it says how far it is.</summary>
    UpdateStatus LastOf(UpdateNews now) => now.Running ? now.Last : UpdateStatus.Read(statusFolder);

    void Publish(Func<UpdateNews, UpdateNews> change)
    {
        lock (gate)
        {
            var next = change(News);
            if (next == News) return;
            News = next;
        }
        Changed?.Invoke();
    }
}