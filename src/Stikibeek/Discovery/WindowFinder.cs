using System.Text;

namespace Stikibeek;

/// <summary>Lists the windows a person would recognize as open.</summary>
sealed class WindowFinder : IWindowSource
{
    const int CloakedAttribute = 14, MinWidth = 100, MinHeight = 60;

    // Windows' own surfaces, not apps.
    static readonly HashSet<string> SkippedClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    public IReadOnlyList<WindowInfo> List()
    {
        var windows = new List<WindowInfo>();
        var processes = new Dictionary<uint, ProcessDetails?>();
        Native.EnumWindows((handle, _) =>
        {
            if (Describe(handle, processes) is { } window) windows.Add(window);
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    static WindowInfo? Describe(IntPtr handle, Dictionary<uint, ProcessDetails?> processes)
    {
        if (!Native.IsWindowVisible(handle)) return null;
        // Cloaked windows are hidden by Windows, such as suspended Store apps.
        if (Native.DwmGetWindowAttribute(handle, CloakedAttribute, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
            return null;

        var minimized = Native.IsIconic(handle);
        if (!Native.GetWindowRect(handle, out var rect)) return null;
        // Skip small helper windows. Don't require a title: some apps draw their own title bar and have none.
        if (!minimized && (rect.Width < MinWidth || rect.Height < MinHeight)) return null;
        if (SkippedClasses.Contains(Native.ClassName(handle))) return null;

        var id = Native.OwnerOf(handle);
        if (id == Environment.ProcessId) return null;
        if (!processes.TryGetValue(id, out var process)) processes[id] = process = ProcessDetails.Read(id);
        if (process is null) return null;

        // GetWindowText reads the stored title, so it can't hang on another process's window.
        var title = new StringBuilder(512);
        Native.GetWindowText(handle, title, title.Capacity);
        return new WindowInfo(handle, id, process.Name, process.Path, title.ToString(),
            minimized, process.Elevated, rect.Width, rect.Height);
    }
}
