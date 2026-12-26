namespace Stikibeek;

/// <summary>Part of a Settings page: one column, as wide as the page and as tall as its text needs.</summary>
abstract class SectionPanel : UserControl
{
    protected SectionPanel()
    {
        AutoSize = true;
        Dock = DockStyle.Top;
        Margin = Padding.Empty;
    }

    /// <summary>The usual answer ignores the width, so it is too short when text wraps, and cuts off the bottom.</summary>
    public override Size GetPreferredSize(Size proposed) =>
        Controls.Count == 0 ? base.GetPreferredSize(proposed) : Controls[0].GetPreferredSize(new Size(proposed.Width, 0));

    /// <summary>For controls added after the window was scaled for the display.</summary>
    protected void ScaleLate(Control control)
    {
        var scale = DeviceDpi / Theme.DesignDpi;
        control.Scale(new SizeF(scale, scale));
    }
}
