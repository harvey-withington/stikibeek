namespace Stikibeek;

/// <summary>Whether an app needs administrator approval before its windows can be reopened.</summary>
enum AdminAccess { NotNeeded, Approved, NotApproved, NotInstalled }

/// <summary>The choices for one app: what to do when it is minimized, its name on the phone, and how often to update.</summary>
sealed class AppChoices : TableLayoutPanel
{
    static readonly int[] Intervals = [2, 5, 10, 30, 60];

    readonly ComboBox whenMinimized = MakeList();
    readonly ComboBox interval = MakeList();
    readonly TextBox phoneName = new() { Width = Theme.ChoiceWidth, Anchor = AnchorStyles.Left };
    readonly TableLayoutPanel grid = new() { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
    readonly Label note = PageParts.Words();
    readonly Button approve;
    bool updating;

    /// <summary>Raised with the change to make to the app.</summary>
    public event Action<Func<RegisteredApp, RegisteredApp>>? Changed;
    public event Action? ApproveClicked;

    public AppChoices()
    {
        AutoSize = true;
        ColumnCount = 1;
        Margin = Padding.Empty;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // In the order of the enum.
        whenMinimized.Items.AddRange([Strings.Row_Minimized_Tell, Strings.Row_Minimized_Behind, Strings.Row_Minimized_Park]);
        interval.Items.AddRange([.. Intervals.Select(s => string.Format(Strings.Row_Interval_Seconds, s))]);
        approve = PageParts.Action(Strings.Row_Approve, (_, _) => ApproveClicked?.Invoke());
        Add(Strings.Row_WhenMinimized, whenMinimized);
        Add(Strings.Row_PhoneName, phoneName);
        Add(Strings.Row_Interval, interval);
        // Outside the grid, because their width would squeeze its columns.
        Controls.AddRange([grid, note, approve]);

        whenMinimized.SelectedIndexChanged += (_, _) =>
        {
            var choice = (WhenMinimized)whenMinimized.SelectedIndex;
            Raise(a => a with { WhenMinimized = choice });
        };
        interval.SelectedIndexChanged += (_, _) =>
        {
            var seconds = Intervals[interval.SelectedIndex];
            Raise(a => a with { Seconds = seconds });
        };
        phoneName.TextChanged += (_, _) =>
        {
            var name = phoneName.Text.Trim();
            Raise(a => a with { PhoneName = name.Length > 0 ? name : null });
        };
    }

    static ComboBox MakeList()
    {
        var list = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.ChoiceWidth, Anchor = AnchorStyles.Left
        };
        // Scrolling the page must not change a setting that happens to be under the pointer.
        list.MouseWheel += (_, e) => ((HandledMouseEventArgs)e).Handled = !list.DroppedDown;
        return list;
    }

    void Add(string text, Control control)
    {
        control.AccessibleName = text;
        grid.Controls.Add(new Label { AutoSize = true, Text = text, Anchor = AnchorStyles.Left });
        grid.Controls.Add(control);
    }

    void Raise(Func<RegisteredApp, RegisteredApp> change) { if (!updating) Changed?.Invoke(change); }

    /// <param name="app">Null if the app isn't shared. Its choices are then shown but can't be changed.</param>
    public void Describe(RegisteredApp? app, string usualName, AdminAccess access)
    {
        updating = true;
        var canReopen = access is AdminAccess.NotNeeded or AdminAccess.Approved;
        if (!whenMinimized.DroppedDown) whenMinimized.SelectedIndex = (int)(app?.WhenMinimized ?? WhenMinimized.Tell);
        whenMinimized.Enabled = app is not null && canReopen;
        if (!interval.DroppedDown)
            interval.SelectedIndex = Math.Max(0, Array.IndexOf(Intervals, app?.Seconds ?? RegisteredApp.UsualSeconds));
        interval.Enabled = app is not null;
        phoneName.PlaceholderText = usualName;
        // Leave it alone while the user is typing in it.
        if (!phoneName.Focused) phoneName.Text = app?.PhoneName ?? "";
        phoneName.Enabled = app is not null;
        note.Text = access switch
        {
            AdminAccess.NotApproved => Strings.Row_Admin_NotApproved,
            AdminAccess.NotInstalled => Strings.Row_Admin_NotInstalled,
            _ => app is null ? Strings.Row_ShareFirst : ""
        };
        approve.Visible = !canReopen;
        approve.Enabled = access == AdminAccess.NotApproved && app is not null;
        updating = false;
    }
}