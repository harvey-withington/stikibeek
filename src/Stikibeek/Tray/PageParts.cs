namespace Stikibeek;

/// <summary>Building blocks shared by the Settings pages.</summary>
static class PageParts
{
    /// <summary>Text that wraps to the width of its column. Hidden while it is empty.</summary>
    public static Label Words(string text = "", bool warning = false)
    {
        var label = new Label
        {
            AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Theme.Gap, UseMnemonic = false
        };
        if (warning) label.ForeColor = Theme.Attention;
        label.TextChanged += (_, _) => label.Visible = label.Text.Length > 0;
        label.Text = text;
        label.Visible = text.Length > 0;
        return label;
    }

    public static Button Action(string text, EventHandler onClick)
    {
        var button = new Button
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Text = text, Margin = Theme.Gap, Padding = Theme.ButtonPadding
        };
        button.Click += onClick;
        return button;
    }

    public static ComboBox List()
    {
        var list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.ChoiceWidth, Anchor = AnchorStyles.Left };
        // Scrolling the page must not change a setting that happens to be under the pointer.
        list.MouseWheel += (_, e) => ((HandledMouseEventArgs)e).Handled = !list.DroppedDown;
        return list;
    }

    /// <summary>Stacks controls from top to bottom, as wide as the parent.</summary>
    public static TableLayoutPanel Column(params Control[] controls)
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Top, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var control in controls) panel.Controls.Add(control);
        return panel;
    }

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }
}
