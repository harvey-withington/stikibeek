namespace Stikibeek;

/// <summary>Shows whether the phone can connect, and sets it up.</summary>
sealed class PhonePage : UserControl
{
    const int RefreshMilliseconds = 10_000, QrModule = 5;
    const string DownloadPage = "https://tailscale.com/download/windows";

    readonly Services services;
    readonly Label status = PageParts.Words();
    readonly Label warning = PageParts.Words(warning: true);
    readonly Label failure = PageParts.Words(warning: true);
    readonly Button setUp, approve, openTailscale, download, copy;
    readonly TextBox address = new() { ReadOnly = true, Width = 460, Margin = Theme.Gap, Anchor = AnchorStyles.None };
    readonly PictureBox qr = new() { SizeMode = PictureBoxSizeMode.AutoSize, Margin = Theme.Gap };
    readonly System.Windows.Forms.Timer timer = new() { Interval = RefreshMilliseconds };
    readonly CancellationTokenSource closing = new();
    Uri? approval;
    string qrText = "";
    bool settingUp;

    public PhonePage(Services services)
    {
        this.services = services;
        Dock = DockStyle.Fill;
        AutoScroll = true;
        status.Font = new Font(Font, FontStyle.Bold);
        address.AccessibleName = Strings.Access_Address;
        setUp = PageParts.Action(Strings.Access_SetUp, async (_, _) => await SetUpAsync());
        approve = PageParts.Action(Strings.Access_Approve, (_, _) => Open(approval?.AbsoluteUri ?? ""));
        openTailscale = PageParts.Action(Strings.Access_OpenTailscale, (_, _) =>
        {
            if (!TailscaleCli.OpenApp()) failure.Text = Strings.Access_CantOpen;
        });
        download = PageParts.Action(Strings.Access_Download, (_, _) => Open(DownloadPage));
        copy = PageParts.Action(Strings.Access_Copy, (_, _) =>
            failure.Text = services.CopyAddress() ? "" : Strings.Access_CantCopy);

        Controls.Add(PageParts.Column(status, warning, failure, PageParts.Row(setUp, approve, openTailscale, download),
            PageParts.Row(address, copy), PageParts.Words(Strings.Access_Scan), qr, PageParts.Words(Strings.Access_Who)));

        services.Phone.Changed += OnChanged;
        timer.Tick += async (_, _) => { if (Visible) await RefreshAsync(checkAddress: false); };
        Load += async (_, _) => { timer.Start(); await RefreshAsync(checkAddress: true); };
        Describe();
    }

    void OnChanged()
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(Describe);
    }

    // Comes from the thread that reads the command's output.
    void ShowApproval(Uri link)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { approval = link; Describe(); });
    }

    void Open(string target)
    {
        if (!Shell.Open(target)) failure.Text = string.Format(Strings.Access_CantOpenPage, target);
    }

    async Task RefreshAsync(bool checkAddress)
    {
        try { await services.Phone.RefreshAsync(checkAddress, closing.Token); }
        catch (OperationCanceledException) { } // The window closed.
    }

    async Task SetUpAsync()
    {
        settingUp = true;
        failure.Text = "";
        Describe();
        try
        {
            var problem = await services.Phone.SetUpAsync(ShowApproval, closing.Token);
            if (closing.IsCancellationRequested) return;
            if (problem is not null) failure.Text = string.Format(Strings.Access_Setup_Failed, problem, ManualCommand());
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            failure.Text = string.Format(Strings.Problem_Save, e.Message);
        }
        settingUp = false;
        approval = null;
        Describe();
    }

    string ManualCommand() => "tailscale " + string.Join(' ', PhoneAccessService.SetUpArguments(
        new ServeEntry(Math.Max(443, services.Phone.Access.HttpsPort), PhoneAccess.Target(services.Settings.Current.Port))));

    void Describe()
    {
        var access = services.Phone.Access;
        status.Text = approval is not null ? Strings.Access_Setup_Approve
            : settingUp ? Strings.Access_Setup_Busy
            : PhoneText.Describe(access);
        warning.Text = access.Funnel ? Strings.Access_Funnel : "";

        setUp.Enabled = !settingUp && access.State is PhoneState.NotSetUp or PhoneState.NeedsRepair;
        setUp.Text = access.State == PhoneState.NeedsRepair ? Strings.Access_Repair : Strings.Access_SetUp;
        approve.Visible = approval is not null;
        openTailscale.Visible = access.State is PhoneState.NotRunning or PhoneState.SignedOut;
        download.Visible = access.State == PhoneState.NotInstalled;

        var link = access.State == PhoneState.Working ? access.Address!.AbsoluteUri : "";
        address.Text = link.Length > 0 ? link : Strings.Access_NoAddress;
        address.Enabled = copy.Enabled = link.Length > 0;
        if (link == qrText) return;
        qrText = link;
        var old = qr.Image;
        qr.Image = link.Length > 0 ? QrPicture.Draw(link, LogicalToDeviceUnits(QrModule)) : null;
        old?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            services.Phone.Changed -= OnChanged;
            timer.Dispose();
            closing.Cancel(); // Also stops a setup command that is still waiting for approval.
            qr.Image?.Dispose();
        }
        base.Dispose(disposing);
    }
}
