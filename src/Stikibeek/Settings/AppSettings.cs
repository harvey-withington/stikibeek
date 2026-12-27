using System.Text.Json.Serialization;

namespace Stikibeek;

/// <summary>Leave it and say so, open it again behind other windows, or open it again outside all displays.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WhenMinimized>))]
enum WhenMinimized { Tell, Behind, Park }

/// <summary>An app the user has registered. Path is null only until an imported app is next seen running.</summary>
/// <param name="PhoneName">What the phone calls it, or null for its usual name.</param>
/// <param name="Seconds">How often the phone asks for a new picture.</param>
sealed record RegisteredApp(Guid Id, string ProcessName, string? Path, WhenMinimized WhenMinimized = WhenMinimized.Tell,
    string? PhoneName = null, int Seconds = RegisteredApp.UsualSeconds)
{
    public const int UsualSeconds = 2;

    [JsonIgnore] public string Name => PhoneName ?? ProcessName;
}

/// <summary>What to do about new releases.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpdateChoice>))]
enum UpdateChoice { Tell, Automatic, Off }

/// <summary>The colors of the settings window. The phone page follows the phone.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Appearance>))]
enum Appearance { System, Light, Dark }

/// <summary>The one Tailscale serve entry this app created, exactly as it was set.</summary>
sealed record ServeEntry(int HttpsPort, string Target);

/// <summary>A phone the user has allowed to see the shared apps. It may only look.</summary>
/// <param name="KeyHash">SHA-256 of the key the phone keeps.</param>
sealed record PairedPhone(Guid Id, string Name, string KeyHash, DateTimeOffset PairedAt);

sealed record AppSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public int Port { get; init; } = 8787;
    public bool Paused { get; init; }
    public bool KeepAwake { get; init; }
    /// <summary>Starting with Windows is turned on once. After that the choice is the user's.</summary>
    public bool StartupOffered { get; init; }
    public Appearance Appearance { get; init; }
    public UpdateChoice Updates { get; init; }
    /// <summary>The latest update result the user was told about, so they are told once.</summary>
    public string? ToldUpdate { get; init; }
    public ServeEntry? Serve { get; init; }
    public IReadOnlyList<RegisteredApp> Apps { get; init; } = [];
    public IReadOnlyList<PairedPhone> Phones { get; init; } = [];
}
