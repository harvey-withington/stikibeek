using System.Collections;
using System.Globalization;
using System.Net;

namespace Stikibeek;

/// <summary>
/// The phone page and its data. Listens on loopback only; tailscale serve makes it reachable from the phone.
/// Apps and pictures are only for paired phones. The only thing a visitor can change is to ask to be paired.
/// </summary>
/// <param name="news">What the page says about versions.</param>
sealed class WebServer(SettingsStore settings, AppRegistry registry, FrameStore frames, Pairing pairing, IPcState pc,
    TimeProvider clock, Func<UpdateNews> news)
{
    /// <summary>On every refusal, so a phone knows whether to wait, and the app can recognize its own page.</summary>
    public const string PairingHeader = "X-Stikibeek-Pairing";
    const int LargestRequest = 4096;
    const string KeyPrefix = "Bearer ";

    static readonly TimeSpan SuspiciouslyStill = TimeSpan.FromSeconds(60);
    static readonly Dictionary<string, string> PageFiles = new()
    {
        ["/phone.js"] = "phone.js", ["/viewer.js"] = "viewer.js", ["/pair.js"] = "pair.js",
        ["/phone.css"] = "phone.css"
    };

    WebApplication? app;

    /// <summary>When a phone last asked for a picture. The app checks its own address too, but never asks for one.</summary>
    public DateTimeOffset LastViewed { get; private set; } = DateTimeOffset.MinValue;

    /// <summary>The port in use, which differs from the setting only in tests.</summary>
    public int Port { get; private set; }

    /// <exception cref="IOException">The port is already in use.</exception>
    public async Task StartAsync(int port)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders(); // Never log requests, titles or pictures.
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.AddServerHeader = false;
            o.Limits.MaxRequestBodySize = LargestRequest;
            o.Listen(IPAddress.Loopback, port);
        });
        var next = builder.Build();
        next.Use(Guard);
        next.MapGet("/", Page);
        foreach (var (path, file) in PageFiles) next.MapGet(path, () => PageFile(file));
        foreach (var (path, png) in Icons()) next.MapGet(path, () => Results.Bytes(png, "image/png"));
        next.MapGet("/manifest.webmanifest", Manifest);
        next.MapGet("/strings.json", PhoneStrings);
        next.MapPost("/api/pair", Pair);
        next.MapGet("/api/state", State).AddEndpointFilter(PairedOnly);
        next.MapGet("/api/frame/{id:long}", FrameAsync).AddEndpointFilter(PairedOnly);
        try { await next.StartAsync(); }
        catch
        {
            await next.DisposeAsync();
            throw;
        }
        app = next;
        Port = new Uri(next.Urls.First()).Port;
    }

    public async Task StopAsync()
    {
        if (app is null) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await app.StopAsync(limit.Token);
        await app.DisposeAsync();
        app = null;
    }

    /// <summary>Rejects unexpected host names, which protects against DNS rebinding.</summary>
    static Task Guard(HttpContext context, RequestDelegate next)
    {
        var host = context.Request.Host.Host;
        if (host is not ("localhost" or "127.0.0.1") && !host.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' blob:; frame-ancestors 'none'; base-uri 'none'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers.CacheControl = "no-store";
        return next(context);
    }

    /// <summary>
    /// The key comes in a header, not a cookie, so other websites can't make the phone send it, and other programs
    /// published at the same address never receive it.
    /// </summary>
    ValueTask<object?> PairedOnly(EndpointFilterInvocationContext call, EndpointFilterDelegate next)
    {
        var sent = call.HttpContext.Request.Headers.Authorization.ToString();
        var standing = pairing.StandingOf(sent.StartsWith(KeyPrefix, StringComparison.Ordinal) ? sent[KeyPrefix.Length..] : null);
        if (standing == Standing.Paired) return next(call);
        call.HttpContext.Response.Headers[PairingHeader] = standing.ToString();
        return ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status401Unauthorized));
    }

    sealed record PairRequest(string? Code, string? Name);

    IResult Pair(PairRequest request) =>
        pairing.Ask(request.Code, request.Name) is { } key ? Results.Json(new { key }) : Results.BadRequest();

    static IResult Page()
    {
        using var reader = new StreamReader(typeof(WebServer).Assembly.GetManifestResourceStream("page/index.html")!);
        return Results.Content(reader.ReadToEnd().Replace("{{AppName}}", Strings.AppName), "text/html; charset=utf-8");
    }

    static Dictionary<string, byte[]> Icons() => new()
    {
        ["/icon-192.png"] = AppIcon.Png(192, fillCorners: false), ["/icon-512.png"] = AppIcon.Png(512, fillCorners: false),
        ["/icon-full.png"] = AppIcon.Png(512, fillCorners: true)
    };

    /// <summary>Lets the phone add the page to its home screen, where it opens like an app.</summary>
    static IResult Manifest() => Results.Json(new
    {
        name = Strings.AppName, short_name = Strings.AppName, id = "/", start_url = "/", display = "standalone",
        background_color = ColorTranslator.ToHtml(Theme.Working), theme_color = ColorTranslator.ToHtml(Theme.Working),
        icons = new[]
        {
            new { src = "/icon-192.png", sizes = "192x192", type = "image/png", purpose = "any" },
            new { src = "/icon-512.png", sizes = "512x512", type = "image/png", purpose = "any" },
            new { src = "/icon-full.png", sizes = "512x512", type = "image/png", purpose = "maskable" }
        }
    }, contentType: "application/manifest+json");

    static IResult PageFile(string name) => Results.Stream(
        typeof(WebServer).Assembly.GetManifestResourceStream($"page/{name}")!,
        Path.GetExtension(name) switch
        {
            ".js" => "text/javascript; charset=utf-8",
            _ => "text/css; charset=utf-8"
        });

    static IResult PhoneStrings() => Results.Json(
        Strings.ResourceManager.GetResourceSet(CultureInfo.CurrentUICulture, true, true)!
            .Cast<DictionaryEntry>()
            .Where(e => ((string)e.Key).StartsWith("Phone_", StringComparison.Ordinal))
            .ToDictionary(e => ((string)e.Key)["Phone_".Length..], e => (string)e.Value!));

    IResult State()
    {
        var version = UpdateText.Name(news().Current);
        var newer = news().Newer?.Version.ToString();
        if (settings.Current.Paused) return Results.Json(new { paused = true, version, newer });
        var open = registry.SharedWithApps();
        return Results.Json(new
        {
            paused = false, version, newer,
            windows = open.Select(w => new
            {
                id = w.Window.Handle.ToInt64().ToString(CultureInfo.InvariantCulture),
                name = NameOf(w, alone: open.Count(o => o.App == w.App) == 1), seconds = w.App.Seconds
            }),
            notRunning = registry.WithoutWindow([.. open.Select(w => w.Window)]).Select(a => a.Name)
        });
    }

    /// <summary>The user's own name for the app wins. Several windows of one app also need their titles.</summary>
    static string NameOf(SharedWindow shared, bool alone)
    {
        var title = shared.Window.Title;
        if (shared.App.PhoneName is not { } chosen) return title.Length > 0 ? title : shared.Window.ProcessName;
        return alone || title.Length == 0 ? chosen : $"{chosen}: {title}";
    }

    /// <param name="known">Tag of the picture the page already has, so an unchanged one isn't sent again.</param>
    async Task<IResult> FrameAsync(long id, string? known, HttpContext context)
    {
        // Checked on every request: only registered apps, and nothing while paused.
        if (settings.Current.Paused || registry.FindShared(id) is not { } window) return Results.NotFound();
        LastViewed = clock.GetUtcNow();
        var frame = await frames.GetAsync(window, context.RequestAborted);

        // Ages rather than times, because the phone's clock may differ.
        var now = clock.GetUtcNow();
        var headers = context.Response.Headers;
        headers["X-Stikibeek-Status"] = frame.Status.ToString();
        if (frame.CapturedAt is { } captured) headers["X-Stikibeek-Captured-Ago"] = Seconds(now - captured);
        if (frame.ChangedAt is { } changed) headers["X-Stikibeek-Changed-Ago"] = Seconds(now - changed);
        if (frame.Tag is not null) headers["X-Stikibeek-Tag"] = frame.Tag;
        // Modern apps stop drawing when there is no screen, yet capture still succeeds with an old picture.
        var still = frame.ChangedAt is null || now - frame.ChangedAt > SuspiciouslyStill;
        if (still && (pc.Disconnected || pc.DisplayOff)) headers["X-Stikibeek-May-Be-Frozen"] = "1";
        return frame.Png is null || frame.Tag == known ? Results.NoContent() : Results.Bytes(frame.Png, "image/png");
    }

    static string Seconds(TimeSpan age) =>
        ((long)Math.Max(0, age.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
}
