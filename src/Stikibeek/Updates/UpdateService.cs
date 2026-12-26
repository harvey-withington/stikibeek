using System.Reflection;
using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>What the app knows about updates.</summary>
/// <param name="Newer">A newer release, or null.</param>
/// <param name="Last">How the latest update went.</param>
sealed record UpdateNews(Version Current, Release? Newer, UpdateStatus Last, bool CheckFailed = false);

/// <summary>
/// Looks for new releases, and starts the updater when the user, or their setting, says so. The updater runs outside
/// the app and decides for itself what to install. See docs/DECISIONS.md, section 5.
/// </summary>
/// <param name="find">Asks GitHub for the newest release.</param>
/// <param name="start">Starts the updater, and says whether that worked.</param>
/// <param name="busy">True while someone is viewing, or is in Settings.</param>
sealed class UpdateService(SettingsStore settings, string statusFolder, TimeProvider clock,
    Func<CancellationToken, Task<Release?>> find, Func<bool> start, Func<bool> busy)
{
    static readonly TimeSpan Round = TimeSpan.FromSeconds(30), CheckEvery = TimeSpan.FromHours(6);

    public static readonly Version ThisVersion = Assembly.GetExecutingAssembly().GetName().Version is { } v
        ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    DateTimeOffset nextCheck = DateTimeOffset.MinValue;
    Version? tried; // Started automatically, so don't start it again.

    public UpdateNews News { get; private set; } = new(ThisVersion, null, UpdateStatus.Read(statusFolder));

    /// <summary>May be raised on any thread.</summary>
    public event Action? Changed;

    public async Task RunAsync(CancellationToken cancel)
    {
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
        else Publish(News with { Last = UpdateStatus.Read(statusFolder) });
        if (choice != UpdateChoice.Automatic || News.Newer is not { } newer || newer.Version == tried || busy()) return;
        // One that was undone may be tried again by hand, but not by itself.
        if (News.Last.Step == UpdateStep.WentBack && News.Last.Version == newer.Version) return;
        tried = newer.Version;
        start();
    }

    /// <summary>Asks now, whatever the setting.</summary>
    public async Task CheckAsync(CancellationToken cancel)
    {
        nextCheck = clock.GetUtcNow() + CheckEvery;
        var last = UpdateStatus.Read(statusFolder);
        try
        {
            var newest = await find(cancel);
            Publish(new(ThisVersion, newest?.Version > ThisVersion ? newest : null, last));
        }
        catch (HttpRequestException) { Publish(News with { Last = last, CheckFailed = true }); }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested) { Publish(News with { Last = last, CheckFailed = true }); }
    }

    /// <summary>Returns false if the updater could not be started.</summary>
    public bool Install() => start();

    void Publish(UpdateNews next)
    {
        if (next == News) return;
        News = next;
        Changed?.Invoke();
    }
}