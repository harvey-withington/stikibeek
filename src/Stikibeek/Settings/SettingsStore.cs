using System.Text.Json;

namespace Stikibeek;

/// <summary>Holds the settings and saves every change to disk before it takes effect.</summary>
sealed class SettingsStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    readonly Lock gate = new();
    readonly string file;
    AppSettings current;

    /// <summary>True if the settings file couldn't be read. The bad file is kept alongside.</summary>
    public bool WasDamaged { get; private set; }

    public event Action? Changed;

    public SettingsStore(string folder)
    {
        Directory.CreateDirectory(folder);
        file = Path.Combine(folder, "settings.json");
        current = Load(Path.Combine(folder, "apps.json"));
    }

    public AppSettings Current { get { lock (gate) return current; } }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (gate)
        {
            var next = change(current);
            if (next == current) return;
            // Write a new file, then swap it in, so a crash can't leave half a file.
            var temporary = file + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(next, Json));
            File.Move(temporary, file, overwrite: true);
            current = next;
        }
        Changed?.Invoke();
    }

    AppSettings Load(string prototypeFile)
    {
        if (!File.Exists(file)) return ImportPrototype(prototypeFile);
        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file));
            if (loaded is { Version: AppSettings.CurrentVersion, Apps: not null, Phones: not null, Port: > 0 and < 65536 }) return loaded;
        }
        catch (JsonException) { }
        WasDamaged = true;
        File.Copy(file, file + ".damaged", overwrite: true);
        return new AppSettings();
    }

    /// <summary>The prototype saved a list of process names. Paths are filled in when each app is next seen.</summary>
    static AppSettings ImportPrototype(string prototypeFile)
    {
        try
        {
            var names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(prototypeFile)) ?? [];
            return new AppSettings
            {
                Apps = [.. names.Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(n => new RegisteredApp(Guid.NewGuid(), n, null))]
            };
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }
}
