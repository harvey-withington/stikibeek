namespace Stikibeek;

/// <summary>An open window, and the registered app it belongs to.</summary>
sealed record SharedWindow(WindowInfo Window, RegisteredApp App);

/// <summary>Decides which open windows belong to registered apps. Nothing else may be shown.</summary>
sealed class AppRegistry(SettingsStore settings, IWindowSource windows)
{
    public static bool Matches(RegisteredApp app, WindowInfo window) => app.Path is null
        ? app.ProcessName.Equals(window.ProcessName, StringComparison.OrdinalIgnoreCase)
        : app.Path.Equals(window.Path, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<SharedWindow> SharedWithApps()
    {
        var apps = settings.Current.Apps;
        return [.. from window in windows.List()
                   let app = apps.FirstOrDefault(a => Matches(a, window))
                   where app is not null
                   select new SharedWindow(window, app)];
    }

    public IReadOnlyList<WindowInfo> Shared() => [.. SharedWithApps().Select(s => s.Window)];

    /// <summary>Checked for every picture request, so unsharing takes effect at once.</summary>
    public WindowInfo? FindShared(long handle) => Shared().FirstOrDefault(w => w.Handle == handle);

    public IReadOnlyList<RegisteredApp> WithoutWindow(IReadOnlyList<WindowInfo> open) =>
        [.. settings.Current.Apps.Where(a => !open.Any(w => Matches(a, w)))];

    public void Register(WindowInfo window)
    {
        if (settings.Current.Apps.Any(a => Matches(a, window))) return;
        settings.Update(s => s with { Apps = [.. s.Apps, new(Guid.NewGuid(), window.ProcessName, window.Path)] });
    }

    public void Unregister(Guid id) =>
        settings.Update(s => s with { Apps = [.. s.Apps.Where(a => a.Id != id)] });

    public void Change(Guid id, Func<RegisteredApp, RegisteredApp> change) => settings.Update(s =>
        s.Apps.Any(a => a.Id == id && change(a) != a) ? s with { Apps = [.. s.Apps.Select(a => a.Id == id ? change(a) : a)] } : s);

    /// <summary>Fills in the path of apps imported by name, so later matches are exact.</summary>
    public void LearnPaths(IReadOnlyList<WindowInfo> open)
    {
        if (settings.Current.Apps.All(a => a.Path is not null)) return;
        settings.Update(s =>
        {
            var apps = s.Apps.Select(a => a.Path is null && open.FirstOrDefault(w => Matches(a, w)) is { } w
                ? a with { Path = w.Path } : a).ToList();
            return apps.SequenceEqual(s.Apps) ? s : s with { Apps = apps };
        });
    }
}
