using System.Runtime.InteropServices;
using System.Text.Json;

// Moves windows off-screen without focus. Saves where they were first, so "recover" works after a crash.
static class Parking
{
    record Saved(long Handle, int Flags, int ShowCmd, int Left, int Top, int Right, int Bottom);

    static readonly string FilePath = Path.Combine(Path.GetTempPath(), "glance-lab-parked.json");

    static List<Saved> Load() => File.Exists(FilePath)
        ? JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(FilePath)) ?? [] : [];

    public static string Park(IntPtr h)
    {
        var p = new Native.Placement { Length = Marshal.SizeOf<Native.Placement>() };
        Native.GetWindowPlacement(h, ref p);
        var saved = Load();
        if (saved.All(s => s.Handle != h))
        {
            saved.Add(new Saved(h, p.Flags, p.ShowCmd, p.Normal.Left, p.Normal.Top, p.Normal.Right, p.Normal.Bottom));
            File.WriteAllText(FilePath, JsonSerializer.Serialize(saved));
        }

        if (Native.IsIconic(h)) Native.ShowWindow(h, Native.ShowNoActivate);
        var error = 0;
        var screen = System.Windows.Forms.SystemInformation.VirtualScreen;
        if (!Native.SetWindowPos(h, Native.Bottom, screen.Right + 200, screen.Top, 0, 0,
                Native.NoSize | Native.NoActivate))
            error = Marshal.GetLastPInvokeError();
        Thread.Sleep(300);
        var r = Native.RectOf(h);
        if (Native.IsIconic(h)) return $"FAILED: still minimized, error {error}";
        return r.Left >= screen.Right ? $"parked at {r.Left},{r.Top}" : $"FAILED: at {r.Left},{r.Top}, error {error}";
    }

    public static void Recover()
    {
        foreach (var s in Load())
        {
            var h = new IntPtr(s.Handle);
            if (!Native.IsWindow(h)) { Console.WriteLine($"{h}: gone"); continue; }
            var p = new Native.Placement
            {
                Length = Marshal.SizeOf<Native.Placement>(), Flags = s.Flags,
                // Back to minimized if it was, otherwise shown without focus.
                ShowCmd = s.ShowCmd is 2 or 6 or 7 ? Native.ShowMinNoActive : Native.ShowNoActivate,
                Normal = new Native.Rect { Left = s.Left, Top = s.Top, Right = s.Right, Bottom = s.Bottom }
            };
            var ok = Native.SetWindowPlacement(h, ref p);
            Thread.Sleep(300);
            var now = new Native.Placement { Length = p.Length };
            Native.GetWindowPlacement(h, ref now);
            var same = now.Normal.Left == s.Left && now.Normal.Top == s.Top
                && now.Normal.Right == s.Right && now.Normal.Bottom == s.Bottom;
            Console.WriteLine($"{h}: ok={ok} exact={same} minimized={Native.IsIconic(h)}");
        }
        File.Delete(FilePath);
    }
}
