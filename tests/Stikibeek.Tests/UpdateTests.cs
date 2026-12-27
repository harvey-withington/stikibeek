using System.Xml.Linq;
using Stikibeek.Helper;

namespace Stikibeek.Tests;

public sealed class ReleasesTests
{
    static string Json(string tag, bool draft = false, bool prerelease = false, string? setup = null, bool checksums = true)
    {
        var root = $"https://github.com/harvey-withington/stikibeek/releases/download/{tag}";
        var sums = checksums ? $$""",{"name":"SHA256SUMS.txt","browser_download_url":"{{root}}/SHA256SUMS.txt"}""" : "";
        return $$"""
            {"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},
             "assets":[{"name":"Stikibeek-Setup.exe","browser_download_url":"{{setup ?? $"{root}/Stikibeek-Setup.exe"}}"}{{sums}}]}
            """;
    }

    [Fact]
    public void The_highest_finished_version_is_chosen()
    {
        var newest = Releases.Newest($"[{Json("v1.9.0")},{Json("v1.10.0")},{Json("v1.2.0")},{Json("v3.0.0", draft: true)},{Json("v2.0.0", prerelease: true)}]");
        Assert.Equal(new Version(1, 10, 0), newest?.Version);
        Assert.EndsWith("/v1.10.0/Stikibeek-Setup.exe", newest!.Setup.AbsoluteUri);
    }

    [Theory]
    [InlineData("v1.2")]
    [InlineData("1.2.3")]
    [InlineData("v1.2.3-beta")]
    [InlineData("v1.2.3/../../evil")]
    public void Other_tags_do_not_count(string tag) => Assert.Null(Releases.Newest($"[{Json(tag)}]"));

    [Fact]
    public void Files_must_be_complete_and_ours()
    {
        Assert.Null(Releases.Newest($"[{Json("v1.0.0", checksums: false)}]"));
        Assert.Null(Releases.Newest($"[{Json("v1.0.0", setup: "https://evil.example/Stikibeek-Setup.exe")}]"));
        Assert.Null(Releases.Newest($"[{Json("v1.0.0", setup: "https://github.com/someone/stikibeek/releases/download/v1.0.0/Stikibeek-Setup.exe")}]"));
        foreach (var odd in new[] { "", "not json", "{}", "[{}]", "[]" }) Assert.Null(Releases.Newest(odd));
    }

    [Fact]
    public void The_checksum_is_found_by_exact_name()
    {
        var hash = new string('a', 64);
        Assert.Equal(new string('A', 64), Releases.HashOf("Stikibeek-Setup.exe", $"{new string('b', 64)}  other.exe\r\n{hash}  Stikibeek-Setup.exe\r\n"));
        Assert.Equal(new string('A', 64), Releases.HashOf("Stikibeek-Setup.exe", $"{hash} *Stikibeek-Setup.exe"));
        Assert.Null(Releases.HashOf("Stikibeek-Setup.exe", $"{hash}  Not-Stikibeek-Setup.exe"));
        Assert.Null(Releases.HashOf("Stikibeek-Setup.exe", "1234  Stikibeek-Setup.exe"));
    }
}

public sealed class UpdaterTests
{
    static readonly Uri Any = new("https://x/");

    sealed class FakeActions : IUpdateActions
    {
        public readonly List<string> Did = [];
        public Version Installed { get; set; } = new(1, 0, 0);
        public Version Newest { get; set; } = new(1, 1, 0);
        public bool AppRunning { get; set; } = true;
        public bool AppReady { get; set; } = true;
        public bool ChecksumOk { get; set; } = true;
        public bool InstallWorks { get; set; } = true;
        public bool NewRuns { get; set; } = true;
        public bool NewReady { get; set; } = true;
        public Exception? DownloadFails { get; set; }
        bool restored;

        public Release? FindNewest() => new(Newest, Any, Any, Any);
        public string? Download(Release release) => DownloadFails is { } e ? throw e : ChecksumOk ? "setup" : null;
        public void Backup() => Did.Add("backup");
        public bool Install(string setup) { Did.Add("install"); AppRunning = AppReady = false; return InstallWorks; }
        public void StartApp() { Did.Add("start"); AppRunning = restored || NewRuns; AppReady = restored || NewReady; }
        public void StopApp() { Did.Add("stop"); AppRunning = AppReady = false; }
        public void Restore() { Did.Add("restore"); restored = true; }
        public void Report(UpdateStep step, Version version) => Did.Add(step.ToString());
        public void CleanUp() => Did.Add("clean");
        public void Wait(TimeSpan time) { }
    }

    readonly FakeActions pc = new();

    [Fact]
    public void A_newer_version_is_installed_and_started()
    {
        Assert.Equal(UpdateStep.Installed, new Updater(pc).Run());
        Assert.Equal(["Downloading", "Installing", "backup", "install", "start", "Installed", "clean"], pc.Did);
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("0.9.9")]
    public void The_same_or_an_older_version_is_never_installed(string newest)
    {
        pc.Newest = Version.Parse(newest);
        Assert.Equal(UpdateStep.None, new Updater(pc).Run());
        Assert.Empty(pc.Did);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_bad_download_changes_nothing(bool damaged)
    {
        if (damaged) pc.ChecksumOk = false;
        else pc.DownloadFails = new HttpRequestException();
        Assert.Equal(UpdateStep.Failed, new Updater(pc).Run());
        Assert.Equal(["Downloading", "Failed", "clean"], pc.Did);
    }

    [Theory]
    [InlineData("install")]
    [InlineData("run")]
    [InlineData("serve")]
    public void A_version_that_does_not_work_is_undone(string broken)
    {
        if (broken == "install") pc.InstallWorks = false;
        if (broken == "run") pc.NewRuns = pc.NewReady = false;
        if (broken == "serve") pc.NewReady = false;
        Assert.Equal(UpdateStep.WentBack, new Updater(pc).Run());
        Assert.Equal(["stop", "restore", "start", "WentBack", "clean"], pc.Did[^5..]);
        Assert.True(pc.AppReady);
    }

    [Fact]
    public void The_new_version_is_held_only_to_what_the_old_one_managed()
    {
        pc.AppReady = pc.NewReady = false; // Such as when another program has the port.
        Assert.Equal(UpdateStep.Installed, new Updater(pc).Run());
    }

    [Fact]
    public void An_app_that_was_not_running_stays_closed()
    {
        pc.AppRunning = pc.AppReady = false;
        Assert.Equal(UpdateStep.Installed, new Updater(pc).Run());
        Assert.DoesNotContain("start", pc.Did);
    }

    [Fact]
    public void Undo_puts_the_real_files_back()
    {
        using var app = new TempFolder();
        string At(string name) => Path.Combine(app.Path, name);
        Directory.CreateDirectory(At("inner"));
        Directory.CreateDirectory(UpdateStatus.Folder(app.Path));
        File.WriteAllText(At("app.dll"), "old");
        File.WriteAllText(At(@"inner\more.dll"), "old");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), At(Stikibeek.Helper.Protocol.AppProgram)); // Any program with a version.
        const string place = @"Software\StikibeekUndoTest";
        using var registry = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(place);
        using var listed = registry.CreateSubKey(UpdateActions.InstalledApps);
        listed.SetValue("DisplayVersion", "2.0.0.0");
        using var actions = new UpdateActions(app.Path, registry);
        actions.Backup();
        File.WriteAllText(At("app.dll"), "new");
        File.Delete(At(@"inner\more.dll"));
        actions.Restore();
        Assert.Equal("old", File.ReadAllText(At("app.dll")));
        Assert.Equal("old", File.ReadAllText(At(@"inner\more.dll")));
        Assert.Equal($"{actions.Installed}.0", listed.GetValue("DisplayVersion"));
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(place);
        actions.Report(UpdateStep.WentBack, new Version(2, 0, 0));
        Assert.Equal(new(UpdateStep.WentBack, new Version(2, 0, 0)), UpdateStatus.Read(UpdateStatus.Folder(app.Path)));
        actions.CleanUp();
        Assert.False(Directory.Exists(Path.Combine(UpdateStatus.Folder(app.Path), "previous")));
    }

    [Theory]
    [InlineData(TaskRights.User, "S-1-5-21-1", "LeastPrivilege")]
    [InlineData(TaskRights.UserAsAdministrator, "S-1-5-21-1", "HighestAvailable")]
    [InlineData(TaskRights.Windows, "S-1-5-18", "HighestAvailable")]
    internal void Tasks_have_the_right_owner_and_only_administrators_can_change_them(TaskRights rights, string user, string level)
    {
        var xml = XDocument.Parse(Tasks.Xml(@"C:\Program Files\A & B\x.exe", "--x", "S-1-5-21-1", rights));
        string Value(string name) => xml.Descendants().Single(e => e.Name.LocalName == name).Value;
        Assert.Equal(user, Value("UserId"));
        Assert.Equal(level, Value("RunLevel"));
        Assert.Equal(@"C:\Program Files\A & B\x.exe", Value("Command"));
        Assert.Equal("D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;S-1-5-21-1)", Value("SecurityDescriptor"));
    }
}

public sealed class UpdateServiceTests : IDisposable
{
    readonly TempFolder folder = new();
    readonly ManualClock clock = new();
    readonly SettingsStore settings;
    readonly UpdateService updates;
    Release? newest = new(new Version(99, 0, 0), new("https://x/"), new("https://x/"), new("https://x/"));
    bool busy, offline, starts = true;
    int asked, started;

    public UpdateServiceTests()
    {
        settings = new SettingsStore(folder.Path);
        updates = new UpdateService(settings, folder.Path, clock, _ =>
        {
            asked++;
            return offline ? throw new HttpRequestException() : Task.FromResult<Release?>(newest);
        }, () => { started++; return starts; }, () => busy, installed: true);
    }

    public void Dispose() => folder.Dispose();

    void Choose(UpdateChoice choice) => settings.Update(s => s with { Updates = choice });
    Task Round() => updates.RoundAsync(CancellationToken.None);

    [Fact]
    public async Task By_default_the_user_is_told_and_nothing_is_installed()
    {
        Assert.Equal(UpdateChoice.Tell, settings.Current.Updates);
        await Round();
        Assert.Equal(new Version(99, 0, 0), updates.News.Newer?.Version);
        Assert.Contains("99.0.0", UpdateText.Describe(updates.News, installed: true));
        Assert.Equal(0, started);
    }

    [Fact]
    public async Task Off_never_asks_github()
    {
        Choose(UpdateChoice.Off);
        await Round();
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task It_asks_every_six_hours()
    {
        await Round();
        await Round();
        Assert.Equal(1, asked);
        clock.Now += TimeSpan.FromHours(6);
        await Round();
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task Automatic_waits_until_nobody_is_viewing_and_starts_once()
    {
        Choose(UpdateChoice.Automatic);
        busy = true;
        await Round();
        Assert.Equal(0, started);
        busy = false;
        await Round();
        await Round();
        Assert.Equal(1, started);
    }

    [Fact]
    public async Task A_version_that_was_undone_is_not_installed_by_itself_again()
    {
        new UpdateStatus(UpdateStep.WentBack, new Version(99, 0, 0)).Write(folder.Path);
        Choose(UpdateChoice.Automatic);
        await Round();
        Assert.Equal(0, started);
        newest = newest! with { Version = new Version(99, 0, 1) };
        clock.Now += TimeSpan.FromHours(6);
        await Round();
        Assert.Equal(1, started);
    }

    async Task Until(Func<UpdateNews, bool> wanted)
    {
        for (var i = 0; i < 100 && !wanted(updates.News); i++) await Task.Delay(50);
        Assert.True(wanted(updates.News), updates.News.ToString());
    }

    [Fact]
    public async Task An_update_shows_as_running_even_after_one_that_failed()
    {
        var version = new Version(99, 0, 0);
        new UpdateStatus(UpdateStep.WentBack, version).Write(folder.Path);
        await Round();
        Assert.NotEqual("", UpdateText.Problem(updates.News));

        updates.Install();
        updates.Install(); // An impatient second click.
        Assert.Equal(1, started);
        await Round();
        Assert.True(updates.News.Running);
        Assert.Equal("", UpdateText.Problem(updates.News));

        new UpdateStatus(UpdateStep.Downloading, version).Write(folder.Path);
        await Until(n => n.Last.Step == UpdateStep.Downloading);
        Assert.Contains("99.0.0", UpdateText.Describe(updates.News, installed: true));
        new UpdateStatus(UpdateStep.WentBack, version).Write(folder.Path); // The same result as last time.
        await Until(n => !n.Running);
        Assert.NotEqual("", UpdateText.Problem(updates.News));
    }

    [Fact]
    public void An_update_that_cannot_start_says_so()
    {
        starts = false;
        updates.Install();
        Assert.False(updates.News.Running);
        Assert.Equal(Strings.Update_CantStart, UpdateText.Problem(updates.News));
    }

    [Fact]
    public async Task The_new_version_waits_for_the_updater_to_finish()
    {
        clock.Now = DateTimeOffset.UtcNow;
        new UpdateStatus(UpdateStep.Installing, new Version(1, 0, 0)).Write(folder.Path);
        await Round();
        using var closing = new CancellationTokenSource();
        var running = updates.RunAsync(closing.Token);
        Assert.True(updates.News.Running);
        new UpdateStatus(UpdateStep.Installed, new Version(1, 0, 0)).Write(folder.Path);
        await Until(n => !n.Running && n.Last.Step == UpdateStep.Installed);
        closing.Cancel();
        await running;
    }

    [Fact]
    public async Task An_update_cut_short_long_ago_is_not_running()
    {
        clock.Now = DateTimeOffset.UtcNow.AddHours(1);
        new UpdateStatus(UpdateStep.Installing, new Version(1, 0, 0)).Write(folder.Path);
        await Round();
        using var closing = new CancellationTokenSource();
        var running = updates.RunAsync(closing.Token);
        Assert.False(updates.News.Running);
        closing.Cancel();
        await running;
    }

    [Fact]
    public void Versions_before_1_0_are_called_beta()
    {
        Assert.Equal("0.9.4 beta", UpdateText.Name(new Version(0, 9, 4)));
        Assert.Equal("1.0.0", UpdateText.Name(new Version(1, 0, 0)));
    }

    [Fact]
    public async Task An_older_release_is_no_news_and_being_offline_is_said()
    {
        newest = newest! with { Version = new Version(0, 0, 1) };
        await Round();
        Assert.Null(updates.News.Newer);
        offline = true;
        await updates.CheckAsync(CancellationToken.None);
        Assert.True(updates.News.CheckFailed);
        Assert.Contains("GitHub", UpdateText.Describe(updates.News, installed: true));
    }
}