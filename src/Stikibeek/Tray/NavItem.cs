using System.Drawing.Drawing2D;

namespace Stikibeek;

/// <summary>One page in the sidebar. A radio button underneath, so the arrow keys and screen readers work.</summary>
sealed class NavItem : RadioButton
{
    const int Corner = 6, BarWidth = 3, BarInset = 10, IconLeft = 14, TextLeft = 44, DotSize = 8, DotRight = 14;

    readonly string symbol, attentionText;
    readonly Font symbols;
    bool hover, attention;

    /// <param name="symbol">A character in Windows' icon font.</param>
    /// <param name="attentionText">Said by screen readers while the page needs attention.</param>
    public NavItem(string text, string symbol, string? attentionText = null)
    {
        Text = text;
        this.symbol = symbol;
        this.attentionText = attentionText ?? text;
        symbols = new Font(Theme.SymbolFont, Font.Size * Theme.HeadingScale);
        AutoSize = false;
        Size = Theme.NavItem;
        Margin = Theme.NavGap;
        AccessibleRole = AccessibleRole.PageTab;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    /// <summary>Marks the page with a dot.</summary>
    public void MarkAttention(bool wanted)
    {
        attention = wanted;
        AccessibleName = wanted ? attentionText : Text;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        int Px(int size) => LogicalToDeviceUnits(size);
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Checked || hover)
        {
            using var back = new SolidBrush(Checked ? Theme.NavSelected : Theme.NavHover);
            g.FillRoundedRectangle(back, new Rectangle(0, 0, Width - 1, Height - 1), new Size(Px(Corner), Px(Corner)));
        }
        if (Checked)
        {
            using var bar = new SolidBrush(Theme.Accent);
            g.FillRectangle(bar, 0, Px(BarInset), Px(BarWidth), Height - 2 * Px(BarInset));
        }
        const TextFormatFlags middle = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, symbol, symbols, new Rectangle(Px(IconLeft), 0, Px(TextLeft - IconLeft), Height), ForeColor, middle);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Px(TextLeft), 0, Width - Px(TextLeft), Height), ForeColor, middle);
        if (attention)
        {
            using var dot = new SolidBrush(Theme.Attention);
            g.FillEllipse(dot, Width - Px(DotRight + DotSize), (Height - Px(DotSize)) / 2, Px(DotSize), Px(DotSize));
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(1, 1, Width - 3, Height - 3));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) symbols.Dispose();
        base.Dispose(disposing);
    }
}
