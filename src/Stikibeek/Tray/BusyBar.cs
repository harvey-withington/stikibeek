namespace Stikibeek;

/// <summary>A moving bar for work of unknown length. Windows' own can hardly be seen in dark mode.</summary>
sealed class BusyBar : Control
{
    const int FrameMilliseconds = 30, RoundMilliseconds = 1600;
    const double Share = 0.3; // Of the width.

    readonly System.Windows.Forms.Timer timer = new() { Interval = FrameMilliseconds };

    public BusyBar()
    {
        Size = Theme.Progress;
        Margin = Theme.Gap;
        AccessibleRole = AccessibleRole.ProgressBar;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        timer.Tick += (_, _) => Invalidate();
        VisibleChanged += (_, _) => timer.Enabled = Visible;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.NavSelected);
        var length = (int)(Width * Share);
        var done = Environment.TickCount64 % RoundMilliseconds / (double)RoundMilliseconds;
        using var brush = new SolidBrush(Theme.Accent);
        e.Graphics.FillRectangle(brush, (int)(done * (Width + length)) - length, 0, length, Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
