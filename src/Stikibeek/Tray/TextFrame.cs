namespace Stikibeek;

/// <summary>
/// A text box with a quiet border. Windows' own turns bright white in dark mode when the box is chosen.
/// Use it for every text box.
/// </summary>
sealed class TextFrame : Panel
{
    readonly TextBox box;

    /// <param name="box">Its width becomes the frame's. One with several lines fills the frame.</param>
    public TextFrame(TextBox box)
    {
        this.box = box;
        box.BorderStyle = BorderStyle.None;
        Fill();
        Padding = Theme.TextEdge;
        Width = box.Width;
        box.Dock = DockStyle.Fill;
        Controls.Add(box);
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        box.EnabledChanged += (_, _) => Fill();
        box.GotFocus += (_, _) => Invalidate();
        box.LostFocus += (_, _) => Invalidate();
        Click += (_, _) => box.Focus();
    }

    /// <summary>The same color inside and around the box, which Windows would otherwise change by itself.</summary>
    void Fill() => box.BackColor = BackColor = box.Enabled ? SystemColors.Window : SystemColors.Control;

    /// <summary>One line is always exactly as high as its text needs.</summary>
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (box is { Multiline: false }) height = box.PreferredHeight + Padding.Vertical;
        base.SetBoundsCore(x, y, width, height, specified);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        // Only where typing is possible does it matter which box is chosen.
        var color = box.Focused && !box.ReadOnly ? Theme.Accent : Theme.Border;
        ControlPaint.DrawBorder(e.Graphics, ClientRectangle, color, ButtonBorderStyle.Solid);
    }
}
