using Xunit.Abstractions;

namespace Stikibeek.Tests;

/// <summary>
/// Changes this PC's real Tailscale serve configuration for about a minute, so it runs only when
/// STIKIBEEK_LIVE_TAILSCALE=1. It needs port 443 taken and 8443 free, and removes only the entry it created.
/// </summary>
public sealed class LiveTailscaleTests(ITestOutputHelper output)
{
    const string OtherEntries = "443";

    [Fact]
    public async Task Real_setup_and_repair_leave_other_entries_alone()
    {
        if (Environment.GetEnvironmentVariable("STIKIBEEK_LIVE_TAILSCALE") != "1") return;

        using var folder = new TempFolder();
        using var http = new HttpClient();
        var cli = new TailscaleCli();
        var settings = new SettingsStore(folder.Path);
        var windows = new FakeWindows();
        WebServer NewServer() => new(settings, new AppRegistry(settings, windows),
            new FrameStore(new FakeCapturer(), TimeProvider.System), new Pairing(settings, TimeProvider.System), new FakePc(), TimeProvider.System, () => NoUpdates.News);
        var phone = new PhoneAccessService(settings, cli, async (address, cancel) =>
        {
            try { return (await http.GetAsync(new Uri(address, "api/state"), cancel)).Headers.Contains(WebServer.PairingHeader); }
            catch (HttpRequestException e) { output.WriteLine(e.Message); return false; }
        });
        Task<string?> SetUp() => phone.SetUpAsync(link => output.WriteLine("Approval wanted"), CancellationToken.None);
        async Task<string> Entries() =>
            (await cli.RunAsync(["serve", "status", "--json"], null, CancellationToken.None)).Output;

        var before = await Entries();
        Assert.Contains($"\"{OtherEntries}\"", before);
        Assert.DoesNotContain("8443", before);

        var first = NewServer();
        var second = NewServer();
        await first.StartAsync(0);
        await second.StartAsync(0);
        try
        {
            settings.Update(s => s with { Port = first.Port });
            Assert.Null(await SetUp());
            output.WriteLine($"Set up: {phone.Access.State}, port {phone.Access.HttpsPort}, reachable {phone.Access.Reachable}");
            Assert.Equal((PhoneState.Working, 8443, true), (phone.Access.State, phone.Access.HttpsPort, phone.Access.Reachable));

            settings.Update(s => s with { Port = second.Port });
            await phone.RefreshAsync(checkAddress: false, CancellationToken.None);
            Assert.Equal(PhoneState.NeedsRepair, phone.Access.State);
            Assert.Null(await SetUp());
            output.WriteLine($"Repaired: {phone.Access.State}, port {phone.Access.HttpsPort}, reachable {phone.Access.Reachable}");
            Assert.Equal((PhoneState.Working, 8443, true), (phone.Access.State, phone.Access.HttpsPort, phone.Access.Reachable));
        }
        finally
        {
            // 8443 was free before, so whatever is there now is ours.
            var off = await cli.RunAsync(["serve", "--https=8443", "off"], null, CancellationToken.None);
            output.WriteLine($"Removed: exit code {off.ExitCode} {off.Error}");
            await first.StopAsync();
            await second.StopAsync();
        }
        Assert.Equal(before, await Entries());
    }
}
