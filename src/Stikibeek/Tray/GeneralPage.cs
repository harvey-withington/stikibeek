using System.Security;

namespace Stikibeek;

/// <summary>Starting with Windows, keeping the PC awake, appearance, and updates.</summary>
sealed class GeneralPage : UserControl
{
    readonly Services services;
    readonly CheckBox startup = new() { AutoSize = true, Text = Strings.General_Startup, Margin = Theme.Gap };
    readonly CheckBox awake = new() { AutoSize = true, Text = Strings.General_Awake, Margin = Theme.Gap };
    readonly ComboBox appearance = PageParts.List();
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
        // In the order of the enum.
        appearance.Items.AddRange([Strings.General_Appearance_System, Strings.General_Appearance_Light, Strings.General_Appearance_Dark]);
        Controls.Add(PageParts.Column(startup, PageParts.Detail(Strings.General_Restart), blocked, openStartup,
            awake, PageParts.Detail(Strings.General_AwakeDetail),
            PageParts.Named(Strings.General_Appearance, appearance), problem, new UpdatesPanel(services)));

        startup.CheckedChanged += (_, _) => Change(() => services.Startup.Set(startup.Checked));
        awake.CheckedChanged += (_, _) => Change(() => services.Settings.Update(s => s with { KeepAwake = awake.Checked }));
        appearance.SelectedIndexChanged += (_, _) =>
        {
            var chosen = (Appearance)appearance.SelectedIndex;
            Change(() => services.Settings.Update(s => s with { Appearance = chosen }));
        };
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
        if (!appearance.DroppedDown) appearance.SelectedIndex = (int)services.Settings.Current.Appearance;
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
