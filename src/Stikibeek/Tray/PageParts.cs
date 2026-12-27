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

    /// <summary>The title of part of a page.</summary>
    public static Label Heading(string text)
    {
        var label = Words(text);
        label.Font = new Font(label.Font.FontFamily, label.Font.Size * Theme.HeadingScale, FontStyle.Bold);
        label.Margin = Theme.HeadingGap;
        return label;
    }

    /// <summary>Explains the tick box above it.</summary>
    public static Label Detail(string text)
    {
        var label = Words(text);
        label.ForeColor = Theme.Quiet;
        label.Margin = Theme.DetailGap;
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

    /// <summary>A control with its name in front.</summary>
    public static FlowLayoutPanel Named(string text, Control control)
    {
        control.AccessibleName = text;
        return Row(new Label { AutoSize = true, Text = text, Anchor = AnchorStyles.Left, Margin = Theme.Gap }, control);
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
