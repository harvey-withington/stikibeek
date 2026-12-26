using System.Text.Json;

namespace Stikibeek;

enum PhoneState { Checking, NotInstalled, NotRunning, SignedOut, NotSetUp, NeedsRepair, NoFreePort, Working, Unreadable }

/// <summary>What Tailscale currently does for the phone page.</summary>
/// <param name="HttpsPort">The port in use when working, otherwise the one that setup would use.</param>
/// <param name="Funnel">The address is open to the public internet. The app never turns this on.</param>
/// <param name="Reachable">Result of requesting the address, or null if not tried.</param>
sealed record PhoneAccess(PhoneState State, Uri? Address = null, int HttpsPort = 0, bool Funnel = false, bool? Reachable = null)
{
    /// <summary>The HTTPS ports to try, in order.</summary>
    static readonly int[] Ports = [443, 8443, 10000];

    public static string Target(int localPort) => $"http://127.0.0.1:{localPort}";

    /// <summary>
    /// Works out the state from the output of "tailscale status --json" and "tailscale serve status --json".
    /// All knowledge of their format is here.
    /// </summary>
    /// <param name="ours">The entry this app created, if any. Any other entry must be left alone.</param>
    public static PhoneAccess Read(string statusJson, string serveJson, int localPort, ServeEntry? ours)
    {
        try
        {
            using var status = JsonDocument.Parse(statusJson);
            var backend = Text(status.RootElement, "BackendState");
            if (backend is "NeedsLogin" or "NeedsMachineAuth") return new(PhoneState.SignedOut);
            if (backend != "Running") return new(PhoneState.NotRunning);
            var host = Property(status.RootElement, "Self") is { } self ? Text(self, "DNSName")?.TrimEnd('.') : null;
            if (string.IsNullOrEmpty(host)) return new(PhoneState.Unreadable);

            using var serve = JsonDocument.Parse(string.IsNullOrWhiteSpace(serveJson) ? "{}" : serveJson);
            return Read(serve.RootElement, host, localPort, ours);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return new(PhoneState.Unreadable);
        }
    }

    /// <summary>True if our entry is there, says what we set, and nobody has added other paths to its port.</summary>
    public static bool IsUntouched(string statusJson, string serveJson, ServeEntry ours)
    {
        try
        {
            using var status = JsonDocument.Parse(statusJson);
            using var serve = JsonDocument.Parse(serveJson);
            return Property(status.RootElement, "Self") is { } self && Text(self, "DNSName")?.TrimEnd('.') is { } host
                && Property(serve.RootElement, "Web") is { } web && Property(web, $"{host}:{ours.HttpsPort}") is { } entry
                && RootProxy(entry) == ours.Target && Entries(entry, "Handlers").Count() == 1;
        }
        catch (JsonException) { return false; }
    }

    static PhoneAccess Read(JsonElement serve, string host, int localPort, ServeEntry? ours)
    {
        PhoneAccess At(PhoneState state, int port) => new(state, AddressOf(host, port), port,
            Property(serve, "AllowFunnel") is { } funnel && Property(funnel, $"{host}:{port}") is { ValueKind: JsonValueKind.True });

        // Any entry that already leads here will do, whoever created it.
        var leadingHere = Entries(serve, "Web")
            .Where(e => e.Name.StartsWith(host + ":", StringComparison.OrdinalIgnoreCase) && LeadsTo(RootProxy(e.Value), localPort))
            .Select(e => int.Parse(e.Name[(host.Length + 1)..]))
            .Order().ToList();
        if (leadingHere.Count > 0) return At(PhoneState.Working, leadingHere[0]);

        // Ours only if it still says exactly what we set. Otherwise someone has changed it, and it is theirs.
        if (ours is not null && Property(serve, "Web") is { } web
            && Property(web, $"{host}:{ours.HttpsPort}") is { } entry && RootProxy(entry) == ours.Target)
            return At(PhoneState.NeedsRepair, ours.HttpsPort);

        var taken = UsedPorts(serve).ToHashSet();
        var free = Ports.FirstOrDefault(p => !taken.Contains(p));
        return free == 0 ? new(PhoneState.NoFreePort) : At(PhoneState.NotSetUp, free) with { Address = null };
    }

    /// <summary>Includes entries from "tailscale serve" commands still running in a terminal.</summary>
    static IEnumerable<int> UsedPorts(JsonElement serve) =>
        Entries(serve, "TCP").Select(e => int.Parse(e.Name))
            .Concat(Entries(serve, "Web").Select(e => int.Parse(e.Name[(e.Name.LastIndexOf(':') + 1)..])))
            .Concat(Entries(serve, "Foreground").SelectMany(e => UsedPorts(e.Value)));

    static Uri AddressOf(string host, int port) => new(port == 443 ? $"https://{host}/" : $"https://{host}:{port}/");

    static bool LeadsTo(string? proxy, int localPort) =>
        proxy?.TrimEnd('/') is { } p && (p == Target(localPort) || p == $"http://localhost:{localPort}");

    static string? RootProxy(JsonElement entry) =>
        Property(entry, "Handlers") is { } handlers && Property(handlers, "/") is { } root ? Text(root, "Proxy") : null;

    static JsonElement? Property(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value : null;

    static string? Text(JsonElement parent, string name) =>
        Property(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    static IEnumerable<JsonProperty> Entries(JsonElement parent, string name) =>
        Property(parent, name) is { ValueKind: JsonValueKind.Object } map ? map.EnumerateObject() : [];
}
