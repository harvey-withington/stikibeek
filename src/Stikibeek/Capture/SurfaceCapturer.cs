using System.Runtime.InteropServices;
using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>
/// Copies what Windows already holds for a window, without asking the app to do anything. It can't hang on
/// an unresponsive app, works for apps that run as administrator, and keeps working after Remote Desktop is
/// closed. It includes details an app adds outside its normal painting, which PrintWindow misses.
/// Parts drawn by the graphics card, and the frame Windows draws, are missing. So it covers only the inside of
/// the window, and gives up if much of that is blank.
/// </summary>
static class SurfaceCapturer
{
    const uint SourceCopy = 0x00CC0020;

    /// <summary>Above this share of pure black, assume something is missing and let another method try.</summary>
    const double MostBlack = 0.1;

    public static RawImage? Take(IntPtr window) => WindowBitmap.InOwnScale(window, () => Copy(window));

    static RawImage? Copy(IntPtr window)
    {
        var source = GetWindowDC(window);
        if (source == IntPtr.Zero) return null;
        try
        {
            var copy = WindowBitmap.Take(window, insideFrame: true, (dc, area) =>
                BitBlt(dc, 0, 0, area.Width, area.Height, source, area.X, area.Y, SourceCopy));
            if (copy is not var (width, height, pixels)) return null;
            var image = new RawImage(width, height, pixels);
            return image.BlackShare() > MostBlack ? null : image;
        }
        finally { ReleaseDC(window, source); }
    }

    [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")]
    static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
}
