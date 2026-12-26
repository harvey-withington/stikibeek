using System.Text.Json;
using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>A window this app has opened or moved, and where it belongs.</summary>
sealed record MovedWindow(long Handle, uint ProcessId, string? Path, SavedPlacement Before)
{
    /// <summary>Windows reuses handles, so the handle alone isn't enough.</summary>
    public bool Is(WindowInfo window) => window.Handle == Handle && window.ProcessId == ProcessId
        && string.Equals(window.Path, Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>True if the window has closed, even if another program now has its handle.</summary>
    public bool Gone => Native.OwnerOf(new IntPtr(Handle)) != ProcessId;
}

/// <summary>Remembers moved windows on disk, so they can be put back even after a crash.</summary>
sealed class MovedWindows
{
    readonly string file;
    List<MovedWindow> all;

    public MovedWindows(string folder)
    {
        file = Path.Combine(folder, "moved-windows.json");
        all = Load();
    }

    public IReadOnlyList<MovedWindow> All => all;

    /// <summary>Call before moving the window. If this throws, don't move it.</summary>
    /// <exception cref="IOException">It could not be saved.</exception>
    /// <exception cref="UnauthorizedAccessException">It could not be saved.</exception>
    public void Add(MovedWindow window) => Save([.. all, window]);

    /// <summary>Call after the window is back, or gone.</summary>
    public void Remove(MovedWindow window)
    {
        List<MovedWindow> next = [.. all.Where(w => w != window)];
        try { Save(next); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            all = next; // At worst, the window is put back once more after a restart.
        }
    }

    void Save(List<MovedWindow> next)
    {
        var temporary = file + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(next));
        File.Move(temporary, file, overwrite: true);
        all = next;
    }

    List<MovedWindow> Load()
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<List<MovedWindow>>(File.ReadAllText(file)) ?? [];
            return [.. loaded.Where(w => w is { Before: not null })];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return []; // "Bring windows back" also finds off-screen windows that aren't in this list.
        }
    }
}
