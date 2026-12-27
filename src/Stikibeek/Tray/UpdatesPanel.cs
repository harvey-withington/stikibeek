namespace Stikibeek;

/// <summary>What to do about new releases, whether there is one, and how the last update went.</summary>
sealed class UpdatesPanel : SectionPanel
{
    readonly Services services;
    readonly ComboBox choice = PageParts.List();
    readonly Label status = PageParts.Words();
    readonly Label problem = PageParts.Words(warning: true);
    readonly BusyBar progress = new() { AccessibleName = Strings.Update_Running };
    readonly Button check, install, whatsNew;
    readonly CancellationTokenSource closing = new();
    bool updating;

    public UpdatesPanel(Services services)
    {
        this.services = services;
        // In the order of the enum.
        choice.Items.AddRange([Strings.Update_Choice_Tell, Strings.Update_Choice_Automatic, Strings.Update_Choice_Off]);
        choice.AccessibleName = Strings.Update_Choice;
        check = PageParts.Action(Strings.Update_Check, async (_, _) => await CheckAsync());
        install = PageParts.Action(Strings.Update_Install, async (_, _) =>
        {
            problem.Text = "";
            await Task.Run(services.Updates.Install); // Shows itself as running at once.
        });
        whatsNew = PageParts.Action(Strings.Update_WhatsNew, (_, _) =>
        {
            if (services.Updates.News.Newer is { } newer && !Shell.Open(newer.Page.AbsoluteUri))
                problem.Text = string.Format(Strings.Access_CantOpenPage, newer.Page);
        });
        Controls.Add(PageParts.Column(PageParts.Heading(Strings.Update_Heading), status, progress, problem,
            PageParts.Row(new Label { AutoSize = true, Text = Strings.Update_Choice, Anchor = AnchorStyles.Left, Margin = Theme.Gap }, choice),
            PageParts.Row(install, check, whatsNew)));

        choice.SelectedIndexChanged += (_, _) => Choose((UpdateChoice)choice.SelectedIndex);
        services.Updates.Changed += OnChanged;
        Describe();
    }

    void OnChanged()
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(Describe);
    }

    void Choose(UpdateChoice wanted)
    {
        if (updating) return;
        problem.Text = "";
        try { services.Settings.Update(s => s with { Updates = wanted }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem.Text = string.Format(Strings.Problem_Save, e.Message);
        }
        Describe();
    }

    async Task CheckAsync()
    {
        check.Enabled = false;
        problem.Text = "";
        status.Text = Strings.Update_Checking;
        try { await services.Updates.CheckAsync(closing.Token); }
        catch (OperationCanceledException) { return; } // The window closed.
        Describe();
    }

    void Describe()
    {
        var news = services.Updates.News;
        updating = true;
        choice.SelectedIndex = (int)services.Settings.Current.Updates;
        updating = false;
        status.Text = UpdateText.Describe(news, services.Updates.Installed);
        if (UpdateText.Problem(news) is { Length: > 0 } wrong) problem.Text = wrong;
        progress.Visible = news.Running;
        check.Enabled = !news.Running;
        install.Enabled = !news.Running && news.Newer is not null && services.Updates.Installed;
        whatsNew.Enabled = news.Newer is not null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            services.Updates.Changed -= OnChanged;
            closing.Cancel();
        }
        base.Dispose(disposing);
    }
}