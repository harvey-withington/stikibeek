namespace Stikibeek.Helper;

/// <summary>What the updater does to the PC. Replaced only in tests.</summary>
interface IUpdateActions
{
    Version Installed { get; }
    bool AppRunning { get; }
    bool AppReady { get; }
    Release? FindNewest();
    /// <summary>Returns the installer's path, or null if its checksum is wrong.</summary>
    string? Download(Release release);
    void Backup();
    bool Install(string setup);
    void StartApp();
    void StopApp();
    void Restore();
    void Report(UpdateStep step, Version version);
    void CleanUp();
    void Wait(TimeSpan time);
}

/// <summary>
/// Installs the newest release, and puts the previous version back if the new one doesn't work. It takes nothing
/// from whoever started it, and decides everything itself.
/// </summary>
sealed class Updater(IUpdateActions actions)
{
    public static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(2);
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    public UpdateStep Run()
    {
        if (actions.FindNewest() is not { } release || release.Version <= actions.Installed) return UpdateStep.None;
        UpdateStep Finish(UpdateStep step)
        {
            actions.Report(step, release.Version);
            actions.CleanUp();
            return step;
        }

        actions.Report(UpdateStep.Downloading, release.Version);
        string? setup;
        try { setup = actions.Download(release); }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException) { setup = null; }
        if (setup is null) return Finish(UpdateStep.Failed);

        actions.Report(UpdateStep.Installing, release.Version);
        // The new version is held only to what the old one managed.
        bool wasRunning = actions.AppRunning, wasReady = actions.AppReady;
        try { actions.Backup(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Finish(UpdateStep.Failed); }

        if (actions.Install(setup) && (!wasRunning || Starts(wasReady))) return Finish(UpdateStep.Installed);
        actions.StopApp();
        try { actions.Restore(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Still start what is there.
        if (wasRunning) actions.StartApp();
        return Finish(UpdateStep.WentBack);
    }

    bool Starts(bool mustBeReady)
    {
        actions.StartApp();
        for (var waited = TimeSpan.Zero; waited < StartLimit; waited += Pause)
        {
            actions.Wait(Pause);
            if (mustBeReady ? actions.AppReady : actions.AppRunning) return true;
        }
        return false;
    }
}