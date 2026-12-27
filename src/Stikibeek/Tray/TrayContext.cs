using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>The tray icon, its menu, and the lifetime of the app.</summary>
sealed class TrayContext : ApplicationContext
{
    const int SoonMilliseconds = 60_000, LaterMilliseconds = 300_000;

    readonly Services services;
    readonly Dictionary<TrayState, Icon> icons = Enum.GetValues<TrayState>().ToDictionary(s => s, AppIcon.Draw);
    readonly NotifyIcon tray;
    readonly ToolStripMenuItem status = new() { Enabled = false };
    readonly ToolStripMenuItem pause = new(Strings.Menu_Pause);
    readonly ToolStripMenuItem copy = new();
    readonly ToolStripMenuItem bringBack = new();
    readonly System.Windows.Forms.Timer phoneTimer = new();
    readonly CancellationTokenSource closing = new();
    readonly Control ui = new(); // Brings events from other threads to this one.
    SettingsForm? form;
    Version? toldAbout;

    public TrayContext(Services services, bool openSettings)
    {
        this.services = services;
        _ = ui.Handle; // Creates the window now, so BeginInvoke works.

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([
            status, new ToolStripSeparator(),
            new ToolStripMenuItem(Strings.Menu_Open, null, (_, _) => ShowSettings()),
            copy, bringBack, pause, new ToolStripSeparator(),
            new ToolStripMenuItem(Strings.Menu_Exit, null, (_, _) => ExitThread())
        ]);
        copy.Click += (_, _) => { if (!services.CopyAddress()) Warn(Strings.Access_CantCopy); };
        pause.Click += (_, _) => TogglePause();
        bringBack.Click += async (_, _) => await Task.Run(services.Keeper.BringBack);
        menu.Opening += (_, _) => DescribeBringBack();
        DescribeBringBack();
        tray = new NotifyIcon { ContextMenuStrip = menu, Text = Strings.AppName };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

        services.Settings.Changed += () => ui.BeginInvoke(Refresh);
        services.Phone.Changed += () => ui.BeginInvoke(Refresh);
        services.Updates.Changed += () => ui.BeginInvoke(TellAboutUpdate);
        phoneTimer.Tick += (_, _) => CheckPhone();
        Refresh();
        tray.Visible = true;
        CheckPhone();
        if (openSettings) ShowSettings();
    }

    /// <summary>Safe to call from any thread.</summary>
    public void ShowSettingsFromAnyThread() => ui.BeginInvoke(ShowSettings);

    /// <summary>Safe to call from any thread.</summary>
    public void ExitFromAnyThread() => ui.BeginInvoke(ExitThread);

    void ShowSettings() => ShowSettings(onGeneral: false);

    void ShowSettings(bool onGeneral)
    {
        if (form is null)
        {
            form = new SettingsForm(services, onGeneral) { Icon = icons[TrayState.Working] };
            // Closing Settings leaves the app in the tray.
            services.SettingsOpen = true;
            form.FormClosed += (_, _) => { form = null; services.SettingsOpen = false; };
            form.Show();
        }
        if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
        form.Activate();
    }

    /// <summary>Windows' controls take their colors when they are made, so an open window is replaced by a new one.</summary>
    void ApplyAppearance()
    {
        var wanted = Theme.ModeFor(services.Settings.Current.Appearance);
        if (wanted == Application.ColorMode) return;
        Application.SetColorMode(wanted);
        if (form is not { } old) return;
        var (state, place) = (old.WindowState, old.WindowState == FormWindowState.Normal ? old.Bounds : old.RestoreBounds);
        old.Close();
        ShowSettings(onGeneral: true); // Where the choice was made.
        form.Bounds = place;
        form.WindowState = state;
    }

    async void CheckPhone()
    {
        phoneTimer.Stop();
        try { await services.Phone.RefreshAsync(checkAddress: true, closing.Token); }
        catch (OperationCanceledException) { return; } // The app is exiting.
        // Check more often while something is wrong, such as Tailscale still starting after sign-in.
        phoneTimer.Interval = PhoneText.NeedsAttention(services.Phone.Access) ? SoonMilliseconds : LaterMilliseconds;
        phoneTimer.Start();
    }

    void DescribeBringBack()
    {
        bringBack.Enabled = services.Keeper.AnyMoved;
        bringBack.Text = bringBack.Enabled ? Strings.Menu_BringBack : Strings.Menu_NothingMoved;
    }

    /// <summary>Once per update, because the app restarts out of sight.</summary>
    void TellHowUpdateWent()
    {
        var news = services.Updates.News;
        if (news.Running || news.Last.Version is not { } version) return;
        var result = $"{news.Last.Step} {version}";
        if (result == services.Settings.Current.ToldUpdate) return;
        try { services.Settings.Update(s => s with { ToldUpdate = result }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        if (news.Last.Step == UpdateStep.Installed && version == news.Current)
            tray.ShowBalloonTip(0, Strings.AppName, string.Format(Strings.Update_Done, version), ToolTipIcon.Info);
        else if (UpdateText.Problem(news) is { Length: > 0 } problem) Warn(problem);
    }

    /// <summary>Once per version. Settings and the phone keep showing it.</summary>
    void TellAboutUpdate()
    {
        TellHowUpdateWent();
        if (services.Updates.News.Newer?.Version is not { } version || version == toldAbout) return;
        toldAbout = version;
        if (services.Settings.Current.Updates == UpdateChoice.Tell)
            tray.ShowBalloonTip(0, Strings.AppName, string.Format(Strings.Update_Tell, version), ToolTipIcon.Info);
    }

    void Warn(string text) => tray.ShowBalloonTip(0, Strings.AppName, text, ToolTipIcon.Warning);

    void TogglePause()
    {
        try { services.Settings.Update(s => s with { Paused = !s.Paused }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(string.Format(Strings.Problem_Save, e.Message));
        }
    }

    void Refresh()
    {
        ApplyAppearance();
        var settings = services.Settings.Current;
        var (state, text) = services.ServerProblem is { } problem ? (TrayState.Attention, problem)
            : settings.Paused ? (TrayState.Paused, Strings.Status_Paused)
            : settings.Apps.Count == 0 ? (TrayState.Attention, Strings.Status_NoApps)
            : PhoneText.NeedsAttention(services.Phone.Access) ? (TrayState.Attention, Strings.Status_Phone)
            : settings.Phones.Count == 0 ? (TrayState.Attention, Strings.Status_NoPhones)
            : (TrayState.Working, string.Format(Strings.Status_Sharing, settings.Apps.Count));
        tray.Icon = icons[state];
        status.Text = text;
        pause.Checked = settings.Paused;
        copy.Enabled = services.Phone.Access.State == PhoneState.Working;
        copy.Text = copy.Enabled ? Strings.Menu_CopyAddress : Strings.Menu_NoAddress;
        KeepAwake.Set(KeepAwake.Wanted(settings));
    }

    protected override void ExitThreadCore()
    {
        closing.Cancel();
        phoneTimer.Dispose();
        tray.Dispose();
        form?.Close();
        base.ExitThreadCore();
    }
}
