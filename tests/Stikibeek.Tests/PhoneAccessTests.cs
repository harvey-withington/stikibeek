using System.Text.Json.Nodes;

namespace Stikibeek.Tests;

/// <summary>Imitates tailscale.exe, using the JSON format recorded from version 1.104.7.</summary>
sealed class FakeTailscale : ITailscaleCli
{
    public const string Host = "pc.tail1234.ts.net";

    public bool Installed { get; set; } = true;
    public string Backend { get; set; } = "Running";
    public JsonObject Serve { get; set; } = [];
    public string? ServeStatusOverride { get; set; }
    public List<string> Changes { get; } = [];
    public string[] Lines { get; set; } = [];
    public bool FailSetUp { get; set; }
    public Task WaitForApproval { get; set; } = Task.CompletedTask;

    public string Status => $$"""{"BackendState":"{{Backend}}","Self":{"DNSName":"{{Host}}."},"CertDomains":["{{Host}}"]}""";

    public void Add(int port, string proxy, string path = "/")
    {
        ((JsonObject)(Serve["TCP"] ??= new JsonObject()))[$"{port}"] = new JsonObject { ["HTTPS"] = true };
        ((JsonObject)(Serve["Web"] ??= new JsonObject()))[$"{Host}:{port}"] =
            new JsonObject { ["Handlers"] = new JsonObject { [path] = new JsonObject { ["Proxy"] = proxy } } };
    }

    public async Task<CommandResult> RunAsync(string[] arguments, Action<string>? onLine, CancellationToken cancel)
    {
        var command = string.Join(' ', arguments);
        if (command == "status --json") return new(0, Status, "");
        if (command == "serve status --json") return new(0, ServeStatusOverride ?? Serve.ToJsonString(), "");
        Changes.Add(command);
        foreach (var line in Lines) onLine?.Invoke(line);
        await WaitForApproval.WaitAsync(cancel);
        if (FailSetUp) return new(1, "", "access denied");
        if (arguments is ["serve", var port, "off"])
        {
            ((JsonObject)Serve["TCP"]!).Remove(port.Split('=')[1]);
            ((JsonObject)Serve["Web"]!).Remove($"{Host}:{port.Split('=')[1]}");
            return new(0, "", "");
        }
        Add(int.Parse(arguments[2].Split('=')[1]), arguments[3]);
        return new(0, "", "");
    }
}

public sealed class PhoneAccessTests : IDisposable
{
    const string OurTarget = "http://127.0.0.1:8787";

    readonly TempFolder folder = new();
    readonly FakeTailscale tailscale = new();
    readonly SettingsStore settings;
    readonly PhoneAccessService phone;
    bool reachable = true;

    public PhoneAccessTests()
    {
        settings = new SettingsStore(folder.Path);
        phone = new PhoneAccessService(settings, tailscale, (_, _) => Task.FromResult(reachable));
    }

    public void Dispose() => folder.Dispose();

    async Task<PhoneAccess> Check()
    {
        await phone.RefreshAsync(checkAddress: true, CancellationToken.None);
        return phone.Access;
    }

    Task<string?> SetUp(Action<Uri>? onApproval = null) => phone.SetUpAsync(onApproval ?? (_ => { }), CancellationToken.None);

    [Fact]
    public async Task Not_installed_not_running_and_signed_out_are_told_apart()
    {
        tailscale.Backend = "Stopped";
        Assert.Equal(PhoneState.NotRunning, (await Check()).State);
        tailscale.Backend = "NeedsLogin";
        Assert.Equal(PhoneState.SignedOut, (await Check()).State);
        tailscale.Installed = false;
        Assert.Equal(PhoneState.NotInstalled, (await Check()).State);
        await SetUp();
        Assert.Empty(tailscale.Changes);
    }

    [Fact]
    public async Task Setup_creates_and_records_our_entry()
    {
        Assert.Equal(PhoneState.NotSetUp, (await Check()).State);
        Assert.Null(await SetUp());
        Assert.Equal(["serve --bg --https=443 http://127.0.0.1:8787"], tailscale.Changes);
        Assert.Equal(new PhoneAccess(PhoneState.Working, new Uri($"https://{FakeTailscale.Host}/"), 443, false, true), phone.Access);
        Assert.Equal(new ServeEntry(443, OurTarget), new SettingsStore(folder.Path).Current.Serve);
    }

    [Fact]
    public async Task An_existing_entry_that_leads_here_is_used_but_not_claimed()
    {
        tailscale.Add(443, OurTarget);
        Assert.Equal(PhoneState.Working, (await Check()).State);
        await SetUp();
        Assert.Empty(tailscale.Changes);
        Assert.Null(settings.Current.Serve);
    }

    [Theory]
    [InlineData("http://127.0.0.1:3000", "/")]
    [InlineData("http://127.0.0.1:3000", "/other")]
    public async Task Another_programs_entry_is_left_alone(string proxy, string path)
    {
        tailscale.Add(443, proxy, path);
        var before = tailscale.Serve["Web"]![$"{FakeTailscale.Host}:443"]!.ToJsonString();
        Assert.Equal(8443, (await Check()).HttpsPort);
        await SetUp();
        Assert.Equal(["serve --bg --https=8443 http://127.0.0.1:8787"], tailscale.Changes);
        Assert.Equal(before, tailscale.Serve["Web"]![$"{FakeTailscale.Host}:443"]!.ToJsonString());
        Assert.Equal($"https://{FakeTailscale.Host}:8443/", phone.Access.Address!.AbsoluteUri);
    }

    [Fact]
    public async Task Entries_from_a_running_terminal_command_count_as_taken()
    {
        tailscale.Serve = (JsonObject)JsonNode.Parse("""{"Foreground":{"abc":{"TCP":{"443":{"HTTPS":true}}}},"TCP":{"8443":{"TCPForward":"127.0.0.1:22"}}}""")!;
        Assert.Equal(10000, (await Check()).HttpsPort);
        ((JsonObject)tailscale.Serve["TCP"]!)["10000"] = new JsonObject();
        Assert.Equal(PhoneState.NoFreePort, (await Check()).State);
        await SetUp();
        Assert.Empty(tailscale.Changes);
    }

    [Fact]
    public async Task Our_entry_is_repaired_after_our_port_changes()
    {
        await SetUp();
        settings.Update(s => s with { Port = 9000 });
        Assert.Equal(PhoneState.NeedsRepair, (await Check()).State);
        await SetUp();
        Assert.Equal("serve --bg --https=443 http://127.0.0.1:9000", tailscale.Changes[^1]);
        Assert.Equal(PhoneState.Working, phone.Access.State);
    }

    [Fact]
    public async Task An_entry_someone_changed_is_no_longer_ours()
    {
        await SetUp();
        tailscale.Add(443, "http://127.0.0.1:3000");
        var access = await Check();
        Assert.Equal((PhoneState.NotSetUp, 8443), (access.State, access.HttpsPort));
    }

    [Fact]
    public async Task Uninstalling_removes_our_entry_and_no_other()
    {
        tailscale.Add(443, "http://127.0.0.1:3000");
        await SetUp();
        await phone.RemoveAsync(CancellationToken.None);
        Assert.Equal("serve --https=8443 off", tailscale.Changes[^1]);
        Assert.Null(settings.Current.Serve);
        Assert.NotNull(tailscale.Serve["Web"]![$"{FakeTailscale.Host}:443"]);
    }

    [Theory]
    [InlineData("not ours")]
    [InlineData("changed")]
    [InlineData("shared")]
    [InlineData("unreadable")]
    public async Task Uninstalling_leaves_an_entry_that_is_not_only_ours(string reason)
    {
        if (reason == "not ours") tailscale.Add(443, OurTarget);
        await SetUp();
        if (reason == "changed") tailscale.Add(443, "http://127.0.0.1:3000");
        if (reason == "shared")
            tailscale.Serve["Web"]![$"{FakeTailscale.Host}:443"]!["Handlers"]!["/other"] = new JsonObject { ["Path"] = @"C:\Files" };
        if (reason == "unreadable") tailscale.ServeStatusOverride = "not json";
        tailscale.Changes.Clear();
        await phone.RemoveAsync(CancellationToken.None);
        Assert.Empty(tailscale.Changes);
    }

    [Fact]
    public async Task Setup_looks_again_before_changing_anything()
    {
        Assert.Equal(443, (await Check()).HttpsPort);
        tailscale.Add(443, "http://127.0.0.1:3000"); // Added after the last check.
        await SetUp();
        Assert.Equal(["serve --bg --https=8443 http://127.0.0.1:8787"], tailscale.Changes);
    }

    [Fact]
    public async Task An_approval_link_is_offered_while_the_command_waits()
    {
        var approved = new TaskCompletionSource();
        tailscale.WaitForApproval = approved.Task;
        tailscale.Lines = ["Serve is not enabled on your tailnet.", "To enable, visit:", "", "         https://login.tailscale.com/f/serve?node=abc"];
        var link = new TaskCompletionSource<Uri>();
        var setUp = SetUp(link.SetResult);
        Assert.Equal("https://login.tailscale.com/f/serve?node=abc", (await link.Task).AbsoluteUri);
        Assert.False(setUp.IsCompleted);
        await phone.RefreshAsync(true, CancellationToken.None); // Must not wait behind setup.
        approved.SetResult();
        Assert.Null(await setUp);
        Assert.Equal(PhoneState.Working, phone.Access.State);
    }

    [Theory]
    [InlineData("https://login.tailscale.com.evil.example/f/serve")]
    [InlineData("http://login.tailscale.com/f/serve")]
    [InlineData("see https://evil.example/https://x")]
    public void Other_links_are_not_offered(string line) => Assert.Null(PhoneAccessService.ApprovalLink(line));

    [Fact]
    public async Task A_failure_is_reported_in_tailscales_words_and_nothing_is_recorded()
    {
        tailscale.FailSetUp = true;
        Assert.Equal("access denied", await SetUp());
        Assert.Null(settings.Current.Serve);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"Web":{"pc.tail1234.ts.net:443":{"Handlers":{"/":{"Proxy":"x"}}}},"TCP":{"what":{}}}""")]
    public async Task Output_we_do_not_understand_never_leads_to_a_change(string output)
    {
        tailscale.ServeStatusOverride = output;
        Assert.Equal(PhoneState.Unreadable, (await Check()).State);
        await SetUp();
        Assert.Empty(tailscale.Changes);
    }

    [Fact]
    public async Task Public_access_and_an_unreachable_address_need_attention()
    {
        tailscale.Add(443, OurTarget);
        Assert.False(PhoneText.NeedsAttention(await Check()));
        tailscale.Serve["AllowFunnel"] = new JsonObject { [$"{FakeTailscale.Host}:443"] = true };
        Assert.True((await Check()).Funnel);
        tailscale.Serve.Remove("AllowFunnel");
        reachable = false;
        Assert.True(PhoneText.NeedsAttention(await Check()));
    }

    [Fact]
    public void Funnel_and_reset_are_never_used() =>
        Assert.DoesNotContain(PhoneAccessService.SetUpArguments(new(443, OurTarget))
            .Concat(PhoneAccessService.RemoveArguments(new(443, OurTarget))), a => a is "funnel" or "reset");

    [Fact]
    public void Every_state_has_words()
    {
        foreach (var state in Enum.GetValues<PhoneState>())
            Assert.False(string.IsNullOrEmpty(PhoneText.Describe(new PhoneAccess(state, HttpsPort: 443))), state.ToString());
    }
}
