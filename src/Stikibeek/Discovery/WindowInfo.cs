namespace Stikibeek;

/// <summary>An open window. Title may be empty, and Handle changes whenever the app restarts.</summary>
sealed record WindowInfo(
    IntPtr Handle, uint ProcessId, string ProcessName, string? Path, string Title,
    bool Minimized, bool Elevated, int Width, int Height);

interface IWindowSource
{
    IReadOnlyList<WindowInfo> List();
}
