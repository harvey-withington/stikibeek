namespace Stikibeek.Helper;

enum UpdateStep { None, Downloading, Installing, Installed, Failed, WentBack }

/// <summary>
/// How the latest update is going, or went. Written by the updater in Program Files, and read by the app.
/// Also compiled into the main app.
/// </summary>
sealed record UpdateStatus(UpdateStep Step, Version? Version)
{
    public static readonly UpdateStatus None = new(UpdateStep.None, null);

    /// <summary>Everything the updater keeps is in here, where only administrators can change it.</summary>
    public static string Folder(string appFolder) => Path.Combine(appFolder, "update");

    public static UpdateStatus Read(string folder)
    {
        try
        {
            var lines = File.ReadAllLines(Path.Combine(folder, "status.txt"));
            return lines.Length >= 2 && Enum.TryParse<UpdateStep>(lines[0], out var step) && Version.TryParse(lines[1], out var version)
                ? new(step, version) : None;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return None; }
    }

    /// <summary>In UTC. A date long ago if there is nothing yet.</summary>
    public static DateTime WrittenAt(string folder) => File.GetLastWriteTimeUtc(Path.Combine(folder, "status.txt"));

    public void Write(string folder) => File.WriteAllLines(Path.Combine(folder, "status.txt"), [Step.ToString(), $"{Version}"]);
}