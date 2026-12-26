using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Net.Http.Headers;

// Per-monitor DPI awareness, so window sizes are real pixels.
Native.SetProcessDpiAwarenessContext(new IntPtr(-4));

var configPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "WindowGlance", "apps.json");
var gate = new object();
var selected = LoadSelection();

var builder = WebApplication.CreateBuilder(args);
// Loopback only. `tailscale serve` is what makes this reachable from the phone.
builder.WebHost.UseUrls("http://127.0.0.1:8787");
var app = builder.Build();

// Reject unexpected host names (protects against DNS rebinding).
app.Use(async (ctx, next) =>
{
    var host = ctx.Request.Host.Host;
    if (host is "localhost" or "127.0.0.1" ||
        host.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase))
        await next();
    else
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
});

app.MapGet("/", () => Results.Stream(
    typeof(Native).Assembly.GetManifestResourceStream("index.html")!, "text/html; charset=utf-8"));

// Selected apps only: this is all the phone can see.
app.MapGet("/api/state", (HttpContext ctx) =>
{
    var chosen = Selection();
    var windows = WindowList.All().Where(w => chosen.Contains(w.App)).ToList();
    var notRunning = chosen.Where(a => windows.All(w =>
        !w.App.Equals(a, StringComparison.OrdinalIgnoreCase))).ToList();
    return Results.Json(new { local = IsLocal(ctx), windows, notRunning });
});

// Choosing apps is only allowed in a browser on the PC itself.
app.MapGet("/api/apps", (HttpContext ctx) =>
{
    if (!IsLocal(ctx)) return Results.StatusCode(403);
    var chosen = Selection();
    var running = WindowList.All();
    var names = running.Select(w => w.App).Concat(chosen)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);
    return Results.Json(names.Select(n => new
    {
        name = n,
        selected = chosen.Contains(n),
        titles = running.Where(w => w.App.Equals(n, StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Title)
    }));
});

app.MapPost("/api/apps", (HttpContext ctx, Choice choice) =>
{
    if (!IsLocal(ctx)) return Results.StatusCode(403);
    if (string.IsNullOrWhiteSpace(choice.Name)) return Results.BadRequest();
    lock (gate)
    {
        if (choice.Selected) selected.Add(choice.Name);
        else selected.Remove(choice.Name);
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        File.WriteAllText(configPath, JsonSerializer.Serialize(selected));
    }
    return Results.NoContent();
});

app.MapGet("/api/frame/{id:long}", (long id, HttpContext ctx) =>
{
    var chosen = Selection();
    var window = WindowList.All().FirstOrDefault(w => w.Id == id && chosen.Contains(w.App));
    if (window is null) return Results.Text("Window closed", statusCode: 404);
    if (window.Minimized) return Results.Text("Minimized on the PC", statusCode: 409);

    // Respect apps that ask Windows not to let them be captured.
    if (Native.GetWindowDisplayAffinity(new IntPtr(id), out var affinity) && affinity != 0)
        return Results.Text("This app blocks screen capture", statusCode: 403);

    var (png, detail) = Capture.Take(new IntPtr(id));
    if (png is null) return Results.Text($"No usable picture ({detail})", statusCode: 503);

    // The ETag means an unchanged window costs only a small 304 response.
    ctx.Response.Headers.CacheControl = "private, no-cache";
    var tag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(png))}\"");
    return Results.File(png, "image/png", entityTag: tag);
});

app.Run();

// tailscale serve adds X-Forwarded-For, so proxied requests are not "local".
static bool IsLocal(HttpContext ctx) =>
    ctx.Request.Host.Host is "localhost" or "127.0.0.1" &&
    !ctx.Request.Headers.ContainsKey("X-Forwarded-For");

HashSet<string> Selection()
{
    lock (gate) return new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
}

HashSet<string> LoadSelection()
{
    try
    {
        var names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(configPath)) ?? [];
        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }
    catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
    {
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }
}

record Choice(string Name, bool Selected);
record WindowInfo(long Id, string App, string Title, bool Minimized);

static class WindowList
{
    public static List<WindowInfo> All()
    {
        var result = new List<WindowInfo>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;

            // Skip "cloaked" windows, such as suspended Store apps.
            if (Native.DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0)
                return true;

            var minimized = Native.IsIconic(h);
            var text = new StringBuilder(512);
            var untitled = Native.GetWindowText(h, text, text.Capacity) == 0;

            // Apps with custom title bars often have no title. Keep those windows,
            // but skip tiny untitled helper windows.
            if (untitled && !minimized &&
                (!Native.GetWindowRect(h, out var r) ||
                 r.Right - r.Left < 100 || r.Bottom - r.Top < 60))
                return true;

            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == Environment.ProcessId) return true;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                var name = process.ProcessName;
                result.Add(new WindowInfo(h.ToInt64(), name,
                    untitled ? $"{name} (untitled window)" : text.ToString(), minimized));
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                // The process exited while we were listing windows.
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    public delegate bool EnumProc(IntPtr h, IntPtr param);

    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr param);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr h, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr h, StringBuilder text, int max);
    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
}
