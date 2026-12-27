namespace Stikibeek;

/// <summary>Pairs phones, and lists the paired ones. Closing it ends any pairing that isn't finished.</summary>
sealed class PairingPanel : SectionPanel
{
    const int TickMilliseconds = 1000, QrModule = 5;

    readonly Services services;
    readonly Label listTitle = PageParts.Words();
    readonly Label status = PageParts.Words();
    readonly Label code = PageParts.Words();
    readonly Label asking = PageParts.Words();
    readonly Label problem = PageParts.Words(warning: true);
    readonly Button start, cancel, allow, refuse;
    readonly PictureBox qr = new() { SizeMode = PictureBoxSizeMode.AutoSize, Margin = Theme.Gap, Visible = false };
    readonly TableLayoutPanel phones = PageParts.Column();
    readonly System.Windows.Forms.Timer timer = new() { Interval = TickMilliseconds };
    IReadOnlyList<PairedPhone>? listed;
    string qrText = "";

    public PairingPanel(Services services)
    {
        this.services = services;
        code.Font = new Font(Font.FontFamily, Font.Size * Theme.CodeScale, FontStyle.Bold);
        asking.Font = new Font(Font, FontStyle.Bold);
        start = PageParts.Action(Strings.Pairing_Start, (_, _) => { problem.Text = ""; services.Pairing.Start(); });
        cancel = PageParts.Action(Strings.Pairing_Cancel, (_, _) => services.Pairing.Cancel());
        allow = PageParts.Action(Strings.Pairing_Allow, (_, _) =>
        {
            if (services.Pairing.Waiting is { } phone) Save(() => services.Pairing.Allow(phone.Id));
        });
        refuse = PageParts.Action(Strings.Pairing_Refuse, (_, _) => services.Pairing.Cancel());
        Controls.Add(PageParts.Column(PageParts.Heading(Strings.Pairing_Heading), listTitle, phones, status, asking, PageParts.Row(allow, refuse), qr, code,
            problem, PageParts.Row(start, cancel), PageParts.Words(Strings.Access_Who)));

        services.Pairing.Changed += OnChanged;
        services.Phone.Changed += OnChanged;
        timer.Tick += (_, _) => Describe(); // A code can run out, or a phone give up.
        Load += (_, _) => { ListPhones(); timer.Start(); };
        Describe();
    }

    void OnChanged()
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(Describe);
    }

    void Save(Action change)
    {
        problem.Text = "";
        try { change(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem.Text = string.Format(Strings.Problem_Save, e.Message);
        }
    }

    void Describe()
    {
        var address = services.Phone.Access is { State: PhoneState.Working, Address: { } found } ? found.AbsoluteUri : null;
        var waiting = services.Pairing.Waiting;
        var current = address is null ? null : services.Pairing.Code;
        var anyPhones = services.Settings.Current.Phones.Count > 0;
        listTitle.Text = anyPhones ? Strings.Pairing_Some : "";
        status.Text = waiting is not null ? ""
            : current is not null
                ? string.Format(Strings.Pairing_Scan, Math.Ceiling((current.Expires - DateTimeOffset.UtcNow).TotalMinutes))
            : address is null ? Strings.Pairing_NoAddress
            : anyPhones ? "" : Strings.Pairing_None;
        asking.Text = waiting is null ? "" : string.Format(Strings.Pairing_Asking, waiting.Name);
        allow.Visible = refuse.Visible = waiting is not null;
        code.Text = current is null ? "" : $"{current.Value[..4]}-{current.Value[4..]}";
        start.Enabled = address is not null && waiting is null && current is null;
        cancel.Visible = current is not null;
        DrawQr(current is null ? "" : $"{address}#pair={current.Value}"); // The part after # never leaves the phone.
        if (IsHandleCreated) ListPhones(); // Before that, the scale isn't known.
    }

    void DrawQr(string text)
    {
        if (text == qrText) return;
        qrText = text;
        var old = qr.Image;
        qr.Image = text.Length > 0 ? QrPicture.Draw(text, LogicalToDeviceUnits(QrModule)) : null;
        qr.Visible = text.Length > 0;
        old?.Dispose();
    }

    void ListPhones()
    {
        var now = services.Settings.Current.Phones;
        if (ReferenceEquals(now, listed)) return;
        listed = now;
        phones.SuspendLayout();
        foreach (var row in phones.Controls.Cast<Control>().ToList()) row.Dispose();
        foreach (var phone in now)
        {
            var remove = PageParts.Action(Strings.Pairing_Remove, (_, _) => Save(() => services.Pairing.Remove(phone.Id)));
            remove.AccessibleName = $"{Strings.Pairing_Remove} {phone.Name}";
            var row = PageParts.Row(remove, new Label
            {
                AutoSize = true, Anchor = AnchorStyles.Left, Margin = Theme.Gap, UseMnemonic = false,
                Text = string.Format(Strings.Pairing_Phone, phone.Name, phone.PairedAt.LocalDateTime)
            });
            ScaleLate(row);
            phones.Controls.Add(row);
        }
        phones.ResumeLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            services.Pairing.Changed -= OnChanged;
            services.Phone.Changed -= OnChanged;
            timer.Dispose();
            services.Pairing.Cancel();
            qr.Image?.Dispose();
        }
        base.Dispose(disposing);
    }
}
