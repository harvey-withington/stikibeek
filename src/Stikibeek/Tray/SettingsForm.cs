namespace Stikibeek;

/// <summary>The settings window: a sidebar with the pages, and the chosen page next to it.</summary>
sealed class SettingsForm : Form
{
    readonly Services services;
    readonly NavItem general = new(Strings.Tab_General, "\uE713");
    readonly NavItem apps = new(Strings.Tab_Apps, "\uE71D");
    readonly NavItem phone = new(Strings.Tab_Phone, "\uE8EA", Strings.Tab_PhoneAttention);
    readonly NavItem diagnostics = new(Strings.Tab_Diagnostics, "\uE9D9");
    readonly Label title = new() { AutoSize = true, Dock = DockStyle.Top, UseMnemonic = false, Padding = Theme.Gap };
    readonly Panel content = new() { Dock = DockStyle.Fill, Padding = Theme.PageEdge };

    /// <param name="onGeneral">Opens on General, whatever still needs setting up.</param>
    public SettingsForm(Services services, bool onGeneral = false)
    {
        this.services = services;
        SuspendLayout();
        Text = string.Format(Strings.Settings_Title, Strings.AppName);
        AutoScaleDimensions = new SizeF(Theme.DesignDpi, Theme.DesignDpi);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = Theme.Window;
        MinimumSize = Theme.SmallestWindow;
        title.Font = new Font(Font.FontFamily, Font.Size * Theme.TitleScale, FontStyle.Bold);

        var generalPage = new GeneralPage(services);
        AddPage(general, generalPage);
        AddPage(apps, new AppsPage(services));
        AddPage(phone, new PhonePage(services));
        AddPage(diagnostics, new DiagnosticsPage(services));
        content.Controls.Add(title);
        var sidebar = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            BackColor = Theme.NavBack, Padding = Theme.NavEdge
        };
        sidebar.Controls.AddRange([general, apps, phone, diagnostics]);
        Controls.AddRange([content, sidebar]);
        ResumeLayout(performLayout: true); // Scales everything above for the display.

        Activated += (_, _) => generalPage.Describe();
        services.Phone.Changed += OnChanged;
        services.Settings.Changed += OnChanged;
        MarkPhone();
        (onGeneral ? general : FirstPage()).Checked = true;
    }

    /// <summary>Whatever still needs setting up, or else the first page.</summary>
    NavItem FirstPage() => services.Settings.Current.Apps.Count == 0 ? apps : PhoneNeedsAttention ? phone : general;

    bool PhoneNeedsAttention =>
        PhoneText.NeedsAttention(services.Phone.Access) || services.Settings.Current.Phones.Count == 0;

    void AddPage(NavItem item, Control page)
    {
        page.Visible = false;
        content.Controls.Add(page);
        item.CheckedChanged += (_, _) =>
        {
            page.Visible = item.Checked;
            if (item.Checked) title.Text = item.Text;
        };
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

    void OnChanged()
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(MarkPhone);
    }

    void MarkPhone() => phone.MarkAttention(PhoneNeedsAttention);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            services.Phone.Changed -= OnChanged;
            services.Settings.Changed -= OnChanged;
        }
        base.Dispose(disposing);
    }
}
