using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;

namespace Stikibeek.Tests;

public sealed class WebServerTests : IAsyncLifetime
{
    const string Key = "test key";

    readonly TempFolder folder = new();
    readonly FakeWindows windows = new();
    readonly FakeCapturer capturer = new();
    readonly FakePc pc = new();
    readonly ManualClock clock = new();
    readonly HttpClient http = new();
    readonly SettingsStore settings;
    readonly AppRegistry registry;
    readonly Pairing pairing;
    readonly WebServer server;
    UpdateNews news = NoUpdates.News;

    public WebServerTests()
    {
        settings = new SettingsStore(folder.Path);
        registry = new AppRegistry(settings, windows);
        pairing = new Pairing(settings, clock);
        server = new WebServer(settings, registry, new FrameStore(capturer, clock), pairing, pc, clock, () => news);
        windows.Open.AddRange([
            FakeWindows.Window(1, @"C:\Apps\Ups.exe", "Battery"), FakeWindows.Window(2, @"C:\Apps\Bank.exe", "Private")]);
        registry.Register(windows.Open[0]);
        settings.Update(s => s with { Phones = [new(Guid.NewGuid(), "Test", Pairing.HashOf(Key), clock.Now)] });
        http.DefaultRequestHeaders.Authorization = new("Bearer", Key);
    }

    public async Task InitializeAsync()
    {
        await server.StartAsync(0);
        http.BaseAddress = new Uri($"http://127.0.0.1:{server.Port}");
    }

    public async Task DisposeAsync()
    {
        http.Dispose();
        await server.StopAsync();
        folder.Dispose();
    }

    [Fact]
    public async Task Only_shared_windows_are_listed_or_shown()
    {
        var state = await http.GetStringAsync("/api/state");
        Assert.Contains("Battery", state);
        Assert.DoesNotContain("Private", state);
        Assert.DoesNotContain("Bank", state);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/frame/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/frame/2")).StatusCode);
    }

    [Fact]
    public async Task Unsharing_and_pausing_take_effect_at_once()
    {
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/frame/1")).StatusCode);
        settings.Update(s => s with { Paused = true });
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/frame/1")).StatusCode);
        Assert.DoesNotContain("Battery", await http.GetStringAsync("/api/state"));

        settings.Update(s => s with { Paused = false });
        registry.Unregister(settings.Current.Apps[0].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/frame/1")).StatusCode);
    }

    [Theory]
    [InlineData("evil.example", HttpStatusCode.Forbidden)]
    [InlineData("ts.net.evil.example", HttpStatusCode.Forbidden)]
    [InlineData("pc.tail1234.ts.net", HttpStatusCode.OK)]
    [InlineData("localhost", HttpStatusCode.OK)]
    public async Task Unexpected_host_names_are_refused(string host, HttpStatusCode expected)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/state") { Headers = { Host = host } };
        Assert.Equal(expected, (await http.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/state")]
    [InlineData("/api/frame/1")]
    [InlineData("/api/apps")]
    public async Task Nothing_can_be_changed_over_the_web(string path)
    {
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch })
        {
            var response = await http.SendAsync(new HttpRequestMessage(method, path));
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound });
        }
    }

    [Fact]
    public async Task Listens_on_loopback_only()
    {
        var others = (await Dns.GetHostAddressesAsync(Dns.GetHostName(), AddressFamily.InterNetwork))
            .Where(a => !IPAddress.IsLoopback(a));
        foreach (var address in others)
        {
            using var client = new TcpClient();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var error = await Record.ExceptionAsync(async () => await client.ConnectAsync(address, server.Port, limit.Token));
            Assert.NotNull(error);
        }
    }

    [Fact]
    public async Task An_unchanged_picture_is_not_sent_again()
    {
        var first = await http.GetAsync("/api/frame/1");
        var tag = first.Headers.GetValues("X-Stikibeek-Tag").Single();
        clock.Now += TimeSpan.FromSeconds(4);
        var again = await http.GetAsync($"/api/frame/1?known={tag}");
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal("0", again.Headers.GetValues("X-Stikibeek-Captured-Ago").Single());
        Assert.False(again.Headers.Contains("X-Stikibeek-Changed-Ago"));
    }

    [Fact]
    public async Task An_old_picture_says_so()
    {
        await http.GetAsync("/api/frame/1");
        capturer.Next = new CaptureResult(CaptureStatus.Minimized);
        clock.Now += TimeSpan.FromSeconds(90);
        var response = await http.GetAsync("/api/frame/1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Minimized", response.Headers.GetValues("X-Stikibeek-Status").Single());
        Assert.Equal("90", response.Headers.GetValues("X-Stikibeek-Captured-Ago").Single());
    }

    [Fact]
    public async Task A_still_picture_is_doubted_only_when_the_pc_has_no_screen()
    {
        Assert.False((await http.GetAsync("/api/frame/1")).Headers.Contains("X-Stikibeek-May-Be-Frozen"));
        pc.Disconnected = true;
        Assert.True((await http.GetAsync("/api/frame/1")).Headers.Contains("X-Stikibeek-May-Be-Frozen"));
        capturer.Next = FakeCapturer.Picture(2);
        clock.Now += TimeSpan.FromSeconds(5);
        Assert.False((await http.GetAsync("/api/frame/1")).Headers.Contains("X-Stikibeek-May-Be-Frozen"));
    }

    [Fact]
    public async Task The_page_and_its_words_are_served()
    {
        Assert.Contains($"<title>{Strings.AppName}</title>", await http.GetStringAsync("/"));
        Assert.Equal("text/javascript", (await http.GetAsync("/phone.js")).Content.Headers.ContentType?.MediaType);
        var words = JsonSerializer.Deserialize<Dictionary<string, string>>(await http.GetStringAsync("/strings.json"))!;
        Assert.Contains("captured", words);
        Assert.DoesNotContain("Settings_Title", words);
    }

    [Fact]
    public async Task The_phone_uses_the_chosen_name_and_interval()
    {
        async Task<(string? Name, int Seconds)[]> Windows()
        {
            using var state = JsonDocument.Parse(await http.GetStringAsync("/api/state"));
            return [.. state.RootElement.GetProperty("windows").EnumerateArray()
                .Select(w => (w.GetProperty("name").GetString(), w.GetProperty("seconds").GetInt32()))];
        }
        Assert.Equal([("Battery", 2)], await Windows());

        registry.Change(settings.Current.Apps[0].Id, a => a with { PhoneName = "Home UPS", Seconds = 30 });
        Assert.Equal([("Home UPS", 30)], await Windows());

        windows.Open.Add(FakeWindows.Window(3, @"C:\Apps\Ups.exe", "Events"));
        Assert.Equal([("Home UPS: Battery", 30), ("Home UPS: Events", 30)], await Windows());

        windows.Open.Clear();
        Assert.Contains("\"notRunning\":[\"Home UPS\"]", await http.GetStringAsync("/api/state"));
    }

    [Fact]
    public async Task The_page_can_be_added_to_the_home_screen()
    {
        using var manifest = JsonDocument.Parse(await http.GetStringAsync("/manifest.webmanifest"));
        Assert.Equal(Strings.AppName, manifest.RootElement.GetProperty("name").GetString());
        foreach (var icon in manifest.RootElement.GetProperty("icons").EnumerateArray())
        {
            using var picture = System.Drawing.Image.FromStream(await http.GetStreamAsync(icon.GetProperty("src").GetString()));
            Assert.Equal(icon.GetProperty("sizes").GetString(), $"{picture.Width}x{picture.Height}");
        }
    }

    [Fact]
    public async Task The_phone_is_told_about_a_newer_version()
    {
        Assert.Contains("\"version\":\"1.0.0\",\"newer\":null", await http.GetStringAsync("/api/state"));
        news = news with { Newer = new(new Version(1, 2, 0), new("https://x/"), new("https://x/"), new("https://x/")) };
        Assert.Contains("\"newer\":\"1.2.0\"", await http.GetStringAsync("/api/state"));
        settings.Update(s => s with { Paused = true });
        Assert.Contains("\"newer\":\"1.2.0\"", await http.GetStringAsync("/api/state"));
    }

    [Fact]
    public async Task Only_pictures_count_as_viewing()
    {
        await http.GetStringAsync("/api/state"); // The app asks for this itself, to check the address.
        Assert.Equal(DateTimeOffset.MinValue, server.LastViewed);
        await http.GetAsync("/api/frame/1");
        Assert.Equal(clock.Now, server.LastViewed);
    }

    [Fact]
    public async Task Only_paired_phones_see_anything()
    {
        async Task<string?> Refusal(string path, string? key)
        {
            using var stranger = new HttpClient { BaseAddress = http.BaseAddress };
            if (key is not null) stranger.DefaultRequestHeaders.Authorization = new("Bearer", key);
            var response = await stranger.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
            return response.Headers.GetValues(WebServer.PairingHeader).Single();
        }
        foreach (var path in new[] { "/api/state", "/api/frame/1" })
        {
            Assert.Equal("Unknown", await Refusal(path, null));
            Assert.Equal("Unknown", await Refusal(path, "wrong"));
            Assert.Equal("Unknown", await Refusal(path, settings.Current.Phones[0].KeyHash));
        }
        Assert.Equal(DateTimeOffset.MinValue, server.LastViewed);

        pairing.Remove(settings.Current.Phones[0].Id);
        Assert.Equal("Unknown", await Refusal("/api/frame/1", Key));
    }

    [Fact]
    public async Task A_phone_is_let_in_after_the_pc_allows_it()
    {
        pairing.Start();
        Task<HttpResponseMessage> Ask(string code) => http.PostAsJsonAsync("/api/pair", new { code, name = "My phone" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask("WRONG")).StatusCode);
        var answer = await Ask(pairing.Code!.Value);
        var key = (await answer.Content.ReadFromJsonAsync<Dictionary<string, string>>())!["key"];

        http.DefaultRequestHeaders.Authorization = new("Bearer", key);
        var waiting = await http.GetAsync("/api/state");
        Assert.Equal(HttpStatusCode.Unauthorized, waiting.StatusCode);
        Assert.Equal("Waiting", waiting.Headers.GetValues(WebServer.PairingHeader).Single());
        Assert.True(pairing.Allow(pairing.Waiting!.Id));
        Assert.Contains("Battery", await http.GetStringAsync("/api/state"));
    }

    [Fact]
    public async Task Other_websites_cannot_ask_to_pair()
    {
        // Without asking the server first, a page elsewhere can only send types like this one.
        pairing.Start();
        var body = new StringContent($"{{\"code\":\"{pairing.Code!.Value}\",\"name\":\"x\"}}", null, "text/plain");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await http.PostAsync("/api/pair", body)).StatusCode);
        Assert.Null(pairing.Waiting);
    }

    [Fact]
    public async Task A_busy_port_is_reported()
    {
        var second = new WebServer(settings, registry, new FrameStore(capturer, clock), pairing, pc, clock, () => news);
        await Assert.ThrowsAnyAsync<IOException>(() => second.StartAsync(server.Port));
    }
}
