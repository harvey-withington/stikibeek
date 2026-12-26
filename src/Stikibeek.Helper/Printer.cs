using System.Runtime.InteropServices;

namespace Stikibeek.Helper;

/// <summary>Takes one picture of a window with PrintWindow.</summary>
static class Printer
{
    public static (HelperReply Result, int Width, int Height, byte[] Pixels) Print(IntPtr window, uint flags)
    {
        if (GetWindowDisplayAffinity(window, out var affinity) && affinity != 0)
            return (HelperReply.Blocked, 0, 0, []);
        return WindowBitmap.Take(window, insideFrame: false, (dc, _) => PrintWindow(window, dc, flags)) is var (width, height, pixels)
            ? (HelperReply.Ok, width, height, pixels)
            : (HelperReply.Failed, 0, 0, []);
    }

    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
}
