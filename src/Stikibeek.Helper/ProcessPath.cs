using System.Runtime.InteropServices;
using System.Text;

namespace Stikibeek.Helper;

/// <summary>Finds which program a process is running.</summary>
static class ProcessPath
{
    const uint QueryLimited = 0x1000;

    public static string? OfWindow(IntPtr window) =>
        GetWindowThreadProcessId(window, out var id) == 0 ? null : Of(id);

    public static string? Of(uint processId)
    {
        var process = OpenProcess(QueryLimited, false, processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            var path = new StringBuilder(1024);
            var length = (uint)path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref uint length);
}