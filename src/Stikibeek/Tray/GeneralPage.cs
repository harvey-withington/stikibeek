using System.Security;

namespace Stikibeek;

/// <summary>Starting with Windows, keeping the PC awake, and updates.</summary>
sealed class GeneralPage : UserControl
{
    readonly Services services;
    readonly CheckBox startup = new() { AutoSize = true, Text = Strings.General_Startup, Margin = Theme.Gap };
    readonly CheckBox awake = new() { AutoSize = true, Text = Strings.General_Awake, Margin = Theme.Gap };
    readonly Label blocked = PageParts.Words(warning: true);
    readonly Label problem = PageParts.Words(warning: true);
    readonly Button openStartup;
    bool updating;

    public GeneralPage(Services services)
    {
        this.services = services;
        Dock = DockStyle.Fill;
        AutoScroll = true;
        openStartup = PageParts.Action(Strings.General_OpenStartup, (_, _) =>
        {
            if (!Shell.Open("ms-settings:startupapps")) problem.Text = Strings.General_CantOpen;
        });
        Controls.Add(PageParts.Column(startup, PageParts.Detail(Strings.General_Restart), blocked, openStartup,
            awake, PageParts.Detail(Strings.General_AwakeDetail), problem, new UpdatesPanel(services)));

        startup.CheckedChanged += (_, _) => Change(() => services.Startup.Set(startup.Checked));
        awake.CheckedChanged += (_, _) => Change(() => services.Settings.Update(s => s with { KeepAwake = awake.Checked }));
        // The user may have come back from Windows' own Startup settings.
        VisibleChanged += (_, _) => { if (Visible) Describe(); };
        Describe();
    }

    /// <summary>Call when the window becomes active.</summary>
    public void Describe()
    {
        updating = true;
        var state = services.Startup.State;
        startup.Checked = state != StartupState.Off;
        awake.Checked = services.Settings.Current.KeepAwake;
        blocked.Text = state == StartupState.BlockedByWindows ? string.Format(Strings.General_StartupBlocked, Strings.AppName) : "";
        openStartup.Visible = state == StartupState.BlockedByWindows;
        updating = false;
    }

    void Change(Action change)
    {
        if (updating) return;
        problem.Text = "";
        try { change(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            problem.Text = string.Format(Strings.Problem_Save, e.Message);
        }
        Describe();
    }
}
