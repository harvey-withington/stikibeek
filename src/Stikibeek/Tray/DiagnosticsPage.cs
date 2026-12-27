using System.Runtime.InteropServices;

namespace Stikibeek;

/// <summary>Shows how each shared window is captured, and lets the user copy it. Updates only while showing.</summary>
sealed class DiagnosticsPage : UserControl
{
    const int RefreshMilliseconds = 3000;

    readonly Services services;
    readonly TextBox report = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        AccessibleName = Strings.Tab_Diagnostics, Text = Strings.Diag_Loading
    };
    readonly Label problem = PageParts.Words(warning: true);
    readonly System.Windows.Forms.Timer timer = new() { Interval = RefreshMilliseconds };
    readonly CancellationTokenSource closing = new();
    bool refreshing;

    public DiagnosticsPage(Services services)
    {
        this.services = services;
        Dock = DockStyle.Fill;
        var top = PageParts.Column(PageParts.Words(Strings.Diag_Intro), problem,
            PageParts.Action(Strings.Diag_Copy, (_, _) => CopyReport()));
        Controls.AddRange([new TextFrame(report) { Dock = DockStyle.Fill }, top]);
        timer.Tick += async (_, _) => await RefreshAsync();
        Load += async (_, _) => { timer.Start(); await RefreshAsync(); };
    }

    async Task RefreshAsync()
    {
        // Don't replace the text while the user is selecting part of it.
        if (refreshing || !Visible || report.SelectionLength > 0) return;
        refreshing = true;
        try
        {
            var text = DiagnosticsReport.Write(await services.DiagnoseAsync(closing.Token));
            if (!closing.IsCancellationRequested && report.SelectionLength == 0 && report.Text != text) report.Text = text;
        }
        catch (OperationCanceledException) { } // The window closed.
        finally { refreshing = false; }
    }

    void CopyReport()
    {
        try
        {
            Clipboard.SetText(report.Text);
            problem.Text = "";
        }
        catch (ExternalException) { problem.Text = Strings.Diag_CantCopy; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            closing.Cancel();
        }
        base.Dispose(disposing);
    }
}
