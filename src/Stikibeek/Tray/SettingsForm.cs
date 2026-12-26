namespace Stikibeek;

/// <summary>The settings window: which apps, how the phone connects, general choices, and diagnostics.</summary>
sealed class SettingsForm : Form
{
    readonly Services services;
    readonly TabPage phoneTab;

    public SettingsForm(Services services)
    {
        this.services = services;
        SuspendLayout();
        Text = string.Format(Strings.Settings_Title, Strings.AppName);
        AutoScaleDimensions = new SizeF(Theme.DesignDpi, Theme.DesignDpi);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = Theme.Window;
        MinimumSize = Theme.SmallestWindow;

        var general = new GeneralPage(services);
        phoneTab = Tab(Strings.Tab_Phone, new PhonePage(services));
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([Tab(Strings.Tab_Apps, new AppsPage(services)), phoneTab,
            Tab(Strings.Tab_General, general), Tab(Strings.Tab_Diagnostics, new DiagnosticsPage(services))]);
        Controls.Add(tabs);
        ResumeLayout(performLayout: true); // Scales everything above for the display.

        Activated += (_, _) => general.Describe();
        services.Phone.Changed += OnPhoneChanged;
        MarkPhoneTab();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // A small or heavily scaled display may have less room than we asked for.
        var room = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, room.Width), Math.Min(MinimumSize.Height, room.Height));
        Size = new Size(Math.Min(Width, room.Width), Math.Min(Height, room.Height));
        Location = new Point(room.X + (room.Width - Width) / 2, room.Y + (room.Height - Height) / 2);
    }

    static TabPage Tab(string title, Control page)
    {
        var tab = new TabPage(title);
        tab.Controls.Add(page);
        return tab;
    }

    void OnPhoneChanged()
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(MarkPhoneTab);
    }

    void MarkPhoneTab() => phoneTab.Text =
        PhoneText.NeedsAttention(services.Phone.Access) ? Strings.Tab_PhoneAttention : Strings.Tab_Phone;

    protected override void Dispose(bool disposing)
    {
        if (disposing) services.Phone.Changed -= OnPhoneChanged;
        base.Dispose(disposing);
    }
}
