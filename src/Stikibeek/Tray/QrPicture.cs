using QRCoder;

namespace Stikibeek;

static class QrPicture
{
    /// <summary>Always black on white, in dark mode too, because many phones can't read the reverse.</summary>
    public static Bitmap Draw(string text, int moduleSize)
    {
        using var generator = new QRCodeGenerator();
        using var code = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var modules = code.ModuleMatrix; // Includes the empty border that scanners need.
        var picture = new Bitmap(modules.Count * moduleSize, modules.Count * moduleSize);
        using var g = Graphics.FromImage(picture);
        g.Clear(Theme.QrLight);
        using var dark = new SolidBrush(Theme.QrDark);
        for (int y = 0; y < modules.Count; y++)
            for (int x = 0; x < modules.Count; x++)
                if (modules[y][x]) g.FillRectangle(dark, x * moduleSize, y * moduleSize, moduleSize, moduleSize);
        return picture;
    }
}
