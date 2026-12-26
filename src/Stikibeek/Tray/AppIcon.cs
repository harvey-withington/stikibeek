using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Stikibeek;

enum TrayState { Working, Attention, Paused }

/// <summary>A nosy bird. The background shows the state, and it sleeps while sharing is paused.</summary>
static class AppIcon
{
    /// <summary>All positions below are on a grid of this size.</summary>
    const float Grid = 32;
    /// <summary>Phones may crop an icon to a circle, so the bird must stay inside this part of it.</summary>
    const float SafePart = 0.72f;
    const int TraySize = 32;
    static readonly int[] ProgramSizes = [16, 20, 24, 32, 48, 64, 256];

    /// <summary>Each state is drawn once and lives until the app exits.</summary>
    public static Icon Draw(TrayState state)
    {
        using var bitmap = Draw(state, TraySize, fillCorners: false);
        return Icon.FromHandle(bitmap.GetHicon());
    }

    /// <param name="fillCorners">For phones that cut out their own shape.</param>
    public static byte[] Png(int size, bool fillCorners)
    {
        using var bitmap = Draw(TrayState.Working, size, fillCorners);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>Writes the program's icon file, which holds a PNG for each size.</summary>
    public static void WriteProgramIcon(string file)
    {
        var pictures = ProgramSizes.Select(s => Png(s, fillCorners: false)).ToList();
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write((short)0);
        writer.Write((short)1); // Icon, not cursor.
        writer.Write((short)pictures.Count);
        var offset = 6 + 16 * pictures.Count;
        foreach (var (size, png) in ProgramSizes.Zip(pictures))
        {
            writer.Write((byte)size); // 256 is written as 0.
            writer.Write((byte)size);
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(png.Length);
            writer.Write(offset);
            offset += png.Length;
        }
        foreach (var png in pictures) writer.Write(png);
    }

    static Bitmap Draw(TrayState state, int size, bool fillCorners)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / Grid, size / Grid);
        using var back = new SolidBrush(state switch
        {
            TrayState.Working => Theme.Working, TrayState.Attention => Theme.Attention, _ => Theme.Paused
        });
        if (fillCorners)
        {
            g.Clear(back.Color);
            g.TranslateTransform(Grid * (1 - SafePart) / 2, Grid * (1 - SafePart) / 2);
            g.ScaleTransform(SafePart, SafePart);
        }
        else g.FillEllipse(back, 0, 0, Grid, Grid);
        DrawBird(g, asleep: state == TrayState.Paused);
        return bitmap;
    }

    static void DrawBird(Graphics g, bool asleep)
    {
        using var bird = new SolidBrush(Theme.Bird);
        using var beak = new SolidBrush(Theme.Beak);
        using var eye = new SolidBrush(Theme.Eye);
        g.FillPolygon(bird, [new PointF(7, 9), new PointF(5, 3), new PointF(12, 7)]); // A tuft.
        g.FillEllipse(bird, 4, 6, 18, 18);
        g.FillPolygon(beak, [new PointF(19.5f, 10), new PointF(31, 18), new PointF(18.5f, 20)]);
        if (asleep)
        {
            using var lid = new Pen(Theme.Eye, 2);
            g.DrawArc(lid, 10, 10, 6, 5, 20, 140);
            return;
        }
        g.FillEllipse(eye, 10.5f, 10, 6.5f, 6.5f);
        g.FillEllipse(bird, 14, 11, 2, 2);
    }
}