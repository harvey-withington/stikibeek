using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

static class Capture
{
    static readonly object Gate = new();

    // Returns a PNG, or null plus a description of what each method did.
    public static (byte[]? Png, string Detail) Take(IntPtr h)
    {
        lock (Gate)
        {
            // PrintWindow can block on an app that has stopped responding.
            if (Native.IsHungAppWindow(h)) return (null, "The app is not responding");
            if (!Native.GetWindowRect(h, out var r)) return (null, "Couldn't read the window size");
            int width = r.Right - r.Left, height = r.Bottom - r.Top;
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
                return (null, $"Unexpected window size {width}x{height}");

            var className = new StringBuilder(256);
            Native.GetClassName(h, className, className.Capacity);
            var notes = new List<string> { $"{width}x{height}", $"class {className}" };

            // 2 includes GPU-drawn content; 0 is the classic GDI path.
            foreach (var flags in new uint[] { 2, 0 })
            {
                using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
                bool ok;
                int error;
                using (var g = Graphics.FromImage(bitmap))
                {
                    var dc = g.GetHdc();
                    try
                    {
                        ok = Native.PrintWindow(h, dc, flags);
                        error = Marshal.GetLastPInvokeError();
                    }
                    finally { g.ReleaseHdc(dc); }
                }
                if (ok && !IsBlack(bitmap)) return (Encode(bitmap), "");
                notes.Add($"PrintWindow {flags}: " + (ok ? "black" : $"failed, error {error}"));
            }

            try
            {
                using var bitmap = GraphicsCapture.Take(h);
                if (bitmap is not null && !IsBlack(bitmap)) return (Encode(bitmap), "");
                notes.Add("Graphics Capture: " + (bitmap is null ? "no frame" : "black"));
            }
            catch (Exception e)
            {
                notes.Add($"Graphics Capture: {e.GetType().Name} 0x{e.HResult:X8}");
            }
            return (null, string.Join("; ", notes));
        }
    }

    static byte[] Encode(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    // Checks the middle of the window, because the title bar may draw even when content fails.
    static bool IsBlack(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var row = new int[bitmap.Width];
            for (int y = bitmap.Height / 10; y < bitmap.Height * 9 / 10; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = row.Length / 10; x < row.Length * 9 / 10; x++)
                    if ((row[x] & 0xFFFFFF) != 0) return false;
            }
            return true;
        }
        finally { bitmap.UnlockBits(data); }
    }
}
