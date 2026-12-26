namespace Stikibeek;

/// <summary>What a row shows about an app.</summary>
/// <param name="App">Null if the app isn't shared.</param>
sealed record AppRowState(string Name, string Details, string Warning, RegisteredApp? App, AdminAccess Access);

/// <summary>One app in the Settings list: a tick box, a preview, its name, what to know about it, and its choices.</summary>
sealed class AppRow : TableLayoutPanel
{
    readonly CheckBox share = new() { AutoSize = true, Anchor = AnchorStyles.None };
    readonly PictureBox preview = new() { SizeMode = PictureBoxSizeMode.Zoom, Size = Theme.Preview };
    readonly Label name = MakeLabel();
    readonly Label detail = MakeLabel();
    readonly Label warning = MakeLabel();
    string? previewTag; // So an unchanged preview isn't decoded again.
    bool updating;

    public event Action<bool>? ShareChanged;

    public AppChoices Choices { get; } = new();

    public AppRow()
    {
        AutoSize = true;
        ColumnCount = 3;
        Padding = Theme.Gap;
        Dock = DockStyle.Top;
        ColumnStyles.Add(new ColumnStyle());
        ColumnStyles.Add(new ColumnStyle());
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        name.Font = new Font(Font, FontStyle.Bold);
        warning.ForeColor = Theme.Attention;
        Controls.Add(share, 0, 0);
        Controls.Add(preview, 1, 0);
        Controls.Add(PageParts.Column(name, detail, warning, Choices), 2, 0);

        share.CheckedChanged += (_, _) => { if (!updating) ShareChanged?.Invoke(share.Checked); };
        preview.Click += (_, _) => share.Checked = !share.Checked;
    }

    static Label MakeLabel() => new() { AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left | AnchorStyles.Right };

    public void Describe(AppRowState state)
    {
        updating = true;
        share.Checked = state.App is not null;
        updating = false;
        share.AccessibleName = string.Format(Strings.Row_Share, state.Name);
        Choices.AccessibleName = state.Name;
        Choices.Describe(state.App, state.Name, state.Access);
        name.Text = state.Name;
        detail.Text = state.Details;
        warning.Text = state.Warning;
        warning.Visible = state.Warning.Length > 0;
    }

    public void ShowPreview(Frame? frame)
    {
        // Never show an old picture as if it were current.
        var current = frame is { Status: CaptureStatus.Ok, Png: not null } ? frame : null;
        if (current?.Tag == previewTag) return;
        var old = preview.Image;
        preview.Image = current is null ? null : Shrink(current.Png!, preview.Size);
        previewTag = current?.Tag;
        old?.Dispose();
    }

    static Bitmap Shrink(byte[] png, Size limit)
    {
        using var stream = new MemoryStream(png);
        using var full = Image.FromStream(stream);
        var scale = Math.Min((double)limit.Width / full.Width, (double)limit.Height / full.Height);
        return new Bitmap(full, Math.Max(1, (int)(full.Width * scale)), Math.Max(1, (int)(full.Height * scale)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) preview.Image?.Dispose();
        base.Dispose(disposing);
    }
}