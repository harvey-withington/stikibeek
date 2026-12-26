using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>Where the user registers apps. Previews are captured only while this page is showing.</summary>
sealed class AppsPage : UserControl
{
    const int RefreshMilliseconds = 3000;

    /// <summary>One row: an app with open windows, a registered app without any, or both.</summary>
    sealed record Item(string Key, string Name, RegisteredApp? App, IReadOnlyList<WindowInfo> Windows);

    readonly Services services;
    readonly Dictionary<string, AppRow> rows = [];
    readonly Dictionary<string, Item> items = [];
    readonly Panel list = new() { Dock = DockStyle.Fill, AutoScroll = true };
    readonly Label problem = PageParts.Words(warning: true);
    readonly System.Windows.Forms.Timer timer = new() { Interval = RefreshMilliseconds };
    readonly CancellationTokenSource closing = new();
    bool refreshing;

    public AppsPage(Services services)
    {
        this.services = services;
        Dock = DockStyle.Fill;
        Controls.AddRange([list, PageParts.Column(PageParts.Words(Strings.Settings_Intro), problem)]);
        problem.Text = services.ServerProblem ?? (services.Settings.WasDamaged ? Strings.Problem_SettingsDamaged : "");
        timer.Tick += async (_, _) => await RefreshAsync();
        Load += async (_, _) => { timer.Start(); await RefreshAsync(); };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            closing.Cancel();
        }
        base.Dispose(disposing);
    }

    async Task RefreshAsync()
    {
        if (refreshing || !Visible || FindForm()?.WindowState == FormWindowState.Minimized) return;
        refreshing = true;
        try
        {
            var open = await Task.Run(services.Windows.List);
            if (closing.IsCancellationRequested) return;
            services.Registry.LearnPaths(open);
            Rebuild(open);
            // One app at a time, to stay light. Rows can disappear while we wait.
            foreach (var item in items.Values.ToList())
            {
                var frame = item.Windows.Count == 0 ? null : await services.Frames.GetAsync(Largest(item), closing.Token);
                if (closing.IsCancellationRequested) return;
                if (rows.TryGetValue(item.Key, out var row)) Describe(row, items[item.Key], frame);
            }
        }
        catch (OperationCanceledException) { } // The window closed.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowSaveProblem(e); }
        finally { refreshing = false; }
    }

    static WindowInfo Largest(Item item) => item.Windows.MaxBy(w => (long)w.Width * w.Height)!;

    IEnumerable<Item> Items(IReadOnlyList<WindowInfo> open)
    {
        var apps = services.Settings.Current.Apps;
        var running = open.GroupBy(w => w.Path ?? w.ProcessName, StringComparer.OrdinalIgnoreCase).Select(g =>
            new Item(g.Key.ToUpperInvariant(), g.First().ProcessName,
                apps.FirstOrDefault(a => AppRegistry.Matches(a, g.First())), [.. g]));
        var absent = services.Registry.WithoutWindow(open)
            .Select(a => new Item((a.Path ?? a.ProcessName).ToUpperInvariant(), a.ProcessName, a, []));
        return running.Concat(absent)
            .OrderByDescending(i => i.App is not null)
            .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    void Rebuild(IReadOnlyList<WindowInfo> open)
    {
        var next = Items(open).ToList();
        items.Clear();
        foreach (var item in next) items[item.Key] = item;

        list.SuspendLayout();
        foreach (var key in rows.Keys.Except(items.Keys).ToList())
        {
            rows[key].Dispose();
            rows.Remove(key);
        }
        for (int i = 0; i < next.Count; i++)
        {
            var key = next[i].Key;
            if (!rows.TryGetValue(key, out var row))
            {
                rows[key] = row = new AppRow();
                row.Scale(new SizeF(DeviceDpi / Theme.DesignDpi, DeviceDpi / Theme.DesignDpi)); // Added after the window was scaled.
                row.ShareChanged += shared => SetShared(key, shared);
                row.Choices.Changed += change => Change(key, change);
                row.Choices.ApproveClicked += async () => await ApproveAsync(key);
                list.Controls.Add(row);
                Describe(row, next[i], null);
            }
            // Docked rows stack from the last child to the first.
            list.Controls.SetChildIndex(row, next.Count - 1 - i);
        }
        list.ResumeLayout();
    }

    static void Describe(AppRow row, Item item, Frame? frame)
    {
        var titles = item.Windows.Select(w => w.Title.Length > 0 ? w.Title : Strings.Row_Untitled).Distinct().Take(3);
        var details = item.Windows.Count == 0 ? Strings.Row_NotRunning : string.Join(Environment.NewLine, titles);
        var warning = frame is { Status: not CaptureStatus.Ok }
            ? Strings.ResourceManager.GetString($"Row_{frame.Status}") ?? "" : "";
        row.Describe(new AppRowState(item.Name, details, warning, item.App, AccessTo(item)));
        if (frame is not null || item.Windows.Count == 0) row.ShowPreview(frame);
    }

    static AdminAccess AccessTo(Item item) => item.Windows.FirstOrDefault(w => w.Elevated) is not { } window ? AdminAccess.NotNeeded
        : !HelperLauncher.Installed ? AdminAccess.NotInstalled
        : AdminApps.Machine.Contains(window.Path) ? AdminAccess.Approved : AdminAccess.NotApproved;

    void SetShared(string key, bool shared)
    {
        if (!items.TryGetValue(key, out var item)) return;
        try
        {
            if (shared && item.Windows.Count > 0) services.Registry.Register(item.Windows[0]);
            else if (!shared && item.App is not null) services.Registry.Unregister(item.App.Id);
            items[key] = item = item with
            {
                App = services.Settings.Current.Apps.FirstOrDefault(a => item.Windows.Any(w => AppRegistry.Matches(a, w)))
            };
            Describe(rows[key], item, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowSaveProblem(e); }
    }

    void Change(string key, Func<RegisteredApp, RegisteredApp> change)
    {
        if (!items.TryGetValue(key, out var item) || item.App is not { } app) return;
        try
        {
            services.Registry.Change(app.Id, change);
            items[key] = item with { App = change(app) };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowSaveProblem(e); }
    }

    void ShowSaveProblem(Exception e) => problem.Text = string.Format(Strings.Problem_Save, e.Message);

    async Task ApproveAsync(string key)
    {
        if (!items.TryGetValue(key, out var item) || item.Windows.FirstOrDefault(w => w.Elevated)?.Path is not { } program) return;
        problem.Text = "";
        rows[key].Enabled = false; // One prompt at a time.
        var result = await Task.Run(() => HelperLauncher.Approve(program));
        if (closing.IsCancellationRequested) return;
        problem.Text = result switch
        {
            Approval.Declined => Strings.Approve_Declined, Approval.Failed => Strings.Approve_Failed, _ => ""
        };
        if (rows.TryGetValue(key, out var row)) row.Enabled = true;
        await RefreshAsync();
    }
}
