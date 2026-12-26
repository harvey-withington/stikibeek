using System.Text.Json;
using System.Text.RegularExpressions;

namespace Stikibeek.Helper;

/// <summary>A published version that can be installed.</summary>
sealed record Release(Version Version, Uri Setup, Uri Checksums, Uri Page);

/// <summary>Reads the app's GitHub releases. Also compiled into the main app, which only looks.</summary>
static partial class Releases
{
    public const string SetupName = "Stikibeek-Setup.exe", ChecksumsName = "SHA256SUMS.txt";
    const string Repository = "harvey-withington/stikibeek";
    static readonly Uri List = new($"https://api.github.com/repos/{Repository}/releases?per_page=20");

    public static HttpClient NewClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Stikibeek"); // GitHub refuses requests without one.
        return http;
    }

    /// <exception cref="HttpRequestException">GitHub couldn't be reached.</exception>
    public static async Task<Release?> FindNewestAsync(HttpClient http, CancellationToken cancel) =>
        Newest(await http.GetStringAsync(List, cancel));

    /// <summary>The highest finished version that has both files. Drafts, pre-releases and other tags don't count.</summary>
    public static Release? Newest(string json)
    {
        try
        {
            using var releases = JsonDocument.Parse(json);
            return releases.RootElement.EnumerateArray().Select(Read).OfType<Release>().MaxBy(r => r.Version);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    static Release? Read(JsonElement release)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!TagPattern().IsMatch(tag) || !Version.TryParse(tag[1..], out var version)) return null;
        Uri? Asset(string name) => release.GetProperty("assets").EnumerateArray()
            .Where(a => a.GetProperty("name").GetString() == name)
            .Select(a => a.GetProperty("browser_download_url").GetString())
            // Only from our own releases, whatever the answer says.
            .Where(u => u == $"https://github.com/{Repository}/releases/download/{tag}/{name}")
            .Select(u => new Uri(u!)).FirstOrDefault();
        return Asset(SetupName) is { } setup && Asset(ChecksumsName) is { } checksums
            ? new Release(version, setup, checksums, new Uri($"https://github.com/{Repository}/releases/tag/{tag}")) : null;
    }

    /// <summary>Finds a file's SHA-256 in the output of sha256sum, or null.</summary>
    public static string? HashOf(string name, string checksums) => checksums.Split('\n')
        .Select(line => line.Trim().Split([' ', '*'], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Where(parts => parts.Length == 2 && parts[1].TrimStart('*') == name && HashPattern().IsMatch(parts[0]))
        .Select(parts => parts[0].ToUpperInvariant()).FirstOrDefault();

    [GeneratedRegex(@"^v\d{1,5}\.\d{1,5}\.\d{1,5}$")] private static partial Regex TagPattern();
    [GeneratedRegex("^[0-9a-fA-F]{64}$")] private static partial Regex HashPattern();
}