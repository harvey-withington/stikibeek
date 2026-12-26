using System.Runtime.InteropServices;

namespace Stikibeek.Helper;

/// <summary>A memory bitmap the size of a window, also compiled into the main app.</summary>
static class WindowBitmap
{
    /// <summary>The whole window, or the part inside its frame. X and Y are measured from the window's corner.</summary>
    public readonly record struct Area(int X, int Y, int Width, int Height);

    /// <summary>Returns BGRA pixels, top row first, or null if the window can't be measured or drawn.</summary>
    /// <param name="draw">Draws the area into the given device context, and says whether it worked.</param>
    public static (int Width, int Height, byte[] Pixels)? Take(IntPtr window, bool insideFrame, Func<IntPtr, Area, bool> draw)
    {
        if (InOwnScale(window, () => Measure(window, insideFrame)) is not { } area) return null;
        var (_, _, width, height) = area;
        if (width is <= 0 or > Protocol.MaxSide || height is <= 0 or > Protocol.MaxSide) return null;

        // Negative height means the rows run from top to bottom.
        var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = CreateDIBSection(dc, in info, 0, out var bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero)
        {
            DeleteDC(dc);
            return null;
        }
        var previous = SelectObject(dc, bitmap);
        try
        {
            if (!draw(dc, area)) return null;
            GdiFlush();
            var pixels = new byte[width * height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return (width, height, pixels);
        }
        finally
        {
            SelectObject(dc, previous);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    /// <summary>
    /// Runs an action in the window's own scale. Windows enlarges older apps on high-resolution screens, but
    /// they draw at their original size, which would leave the rest of the picture black.
    /// </summary>
    public static T InOwnScale<T>(IntPtr window, Func<T> action)
    {
        var ours = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(window));
        try { return action(); }
        finally { if (ours != IntPtr.Zero) SetThreadDpiAwarenessContext(ours); }
    }

    static Area? Measure(IntPtr window, bool insideFrame)
    {
        if (!GetWindowRect(window, out var outer)) return null;
        if (!insideFrame) return new Area(0, 0, outer.Right - outer.Left, outer.Bottom - outer.Top);
        var corner = new Point();
        if (!GetClientRect(window, out var inner) || !ClientToScreen(window, ref corner)) return null;
        return new Area(corner.X - outer.Left, corner.Y - outer.Top, inner.Right, inner.Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPerMeter, YPerMeter, Used, Important, Colors;
    }

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr dc, in BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
