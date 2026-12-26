using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Windows.Graphics.Capture;

// Never writes pictures or window titles anywhere.
static class Program
{
    static readonly string[] Methods = ["SURF", "PW2", "PW0", "WGC"];

    [STAThread]
    static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(-4);
        var name = args.ElementAtOrDefault(1) ?? "PowerManager";
        switch (args.FirstOrDefault())
        {
            case "samples": Samples.Run(); return 0;
            case "hung": Samples.RunHung(); return 0;
            case "state": State(); return 0;
            case "auto": State(); Auto(); State(); return 0;
            case "hangtest": HangTest(); return 0;
            case "probe": Probe(name); return 0;
            case "park": foreach (var h in Find(name)) Console.WriteLine($"{h}: {Parking.Park(h)}"); return 0;
            case "recover": Parking.Recover(); return 0;
            case "border": Border(name); return 0;
            case "remote": Remote(name, double.Parse(args[2]), double.Parse(args[3])); return 0;
            case "watch": Watch(name, int.Parse(args.ElementAtOrDefault(2) ?? "75")); return 0;
        }
        Console.WriteLine("Commands: state | auto | hangtest | probe APP | park APP | recover | border APP | watch APP MINUTES");
        return 1;
    }

    // Lock, display and input state. Capture results mean little without these.
    static void State()
    {
        if (Native.Display == "unknown") { Native.WatchDisplay(); Thread.Sleep(500); }
        Console.WriteLine($"state: {Native.LockState()}, session {Native.Session()}, display {Native.Display}, last input {Native.IdleSeconds()} s ago");
    }

    static List<IntPtr> Find(string name)
    {
        var ids = Process.GetProcessesByName(name).Select(p => (uint)p.Id).ToHashSet();
        var found = Native.WindowsOf(ids.Contains);
        if (found.Count == 0) Console.WriteLine($"No open window for {name}");
        return found;
    }

    // Returns "ok", or why not, plus a hash of the pixels.
    static (string Result, string Hash) Take(IntPtr h, string method)
    {
        try
        {
            if (method == "SURF")
            {
                if (Stikibeek.SurfaceCapturer.Take(h) is not { } image) return ("none", "");
                return ("ok", Convert.ToHexString(SHA256.HashData(image.Pixels)));
            }
            using var bitmap = method == "WGC" ? GraphicsCapture.Take(h) : Print(h, method == "PW2" ? 2u : 0u);
            if (bitmap is null) return ("none", "");
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var pixels = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            bitmap.UnlockBits(data);
            return (IsBlack(pixels, bitmap.Width, bitmap.Height) ? "black" : "ok",
                Convert.ToHexString(SHA256.HashData(pixels)));
        }
        catch (Exception e) { return ($"0x{e.HResult:X8}", ""); }
    }

    static Bitmap? Print(IntPtr h, uint flags)
    {
        var r = Native.RectOf(h);
        if (r.Right <= r.Left || r.Bottom <= r.Top) return null;
        var bitmap = new Bitmap(r.Right - r.Left, r.Bottom - r.Top, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bitmap);
        var dc = g.GetHdc();
        var ok = Native.PrintWindow(h, dc, flags);
        var error = Marshal.GetLastPInvokeError();
        g.ReleaseHdc(dc);
        if (ok) return bitmap;
        bitmap.Dispose();
        throw new System.ComponentModel.Win32Exception(error) { HResult = error };
    }

    // Ignores the outer 10%, because a title bar can draw even when the content fails.
    static bool IsBlack(byte[] pixels, int width, int height)
    {
        for (int y = height / 10; y < height * 9 / 10; y++)
            for (int x = width / 10; x < width * 9 / 10; x++)
            {
                int i = (y * width + x) * 4;
                if ((pixels[i] | pixels[i + 1] | pixels[i + 2]) != 0) return false;
            }
        return true;
    }

    // Three rounds, over a second apart. "live" means every round differed.
    static Dictionary<(IntPtr, string), string> Sample(IEnumerable<IntPtr> windows)
    {
        var rounds = new List<Dictionary<(IntPtr, string), (string Result, string Hash)>>();
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) Thread.Sleep(1200);
            // A method that already failed keeps its result, so timeouts are not paid three times.
            var previous = rounds.LastOrDefault();
            rounds.Add(windows.SelectMany(h => Methods.Select(m => (h, m))).ToDictionary(k => k, k =>
                previous is not null && previous[k].Result != "ok" ? previous[k] : Take(k.h, k.m)));
        }
        return rounds[0].Keys.ToDictionary(k => k, k =>
        {
            var results = rounds.Select(r => r[k]).ToList();
            var bad = results.FirstOrDefault(r => r.Result != "ok").Result;
            if (bad is not null) return bad;
            return results.Select(r => r.Hash).Distinct().Count() switch { 3 => "live", 1 => "FROZEN", _ => "partly" };
        });
    }

    static void Print(string state, Dictionary<IntPtr, string> windows)
    {
        var results = Sample(windows.Keys);
        foreach (var (h, name) in windows)
            Console.WriteLine($"{state,-15} {name,-20} " +
                string.Join("  ", Methods.Select(m => $"{m}={results[(h, m)],-10}")));
    }

    static void Auto()
    {
        var (process, windows) = Samples.Start("samples");
        var (_, chromium) = Samples.StartChromium();
        foreach (var (h, n) in chromium) windows[h] = n;
        using var cover = new System.Windows.Forms.Form
        {
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, BackColor = Color.Gray,
            StartPosition = System.Windows.Forms.FormStartPosition.Manual, ShowInTaskbar = false
        };
        try
        {
            Thread.Sleep(3000);
            var sampleSet = windows.Keys.ToHashSet();
            int steals = 0;
            var watching = true;
            var focus = new Thread(() =>
            {
                var last = Native.GetForegroundWindow();
                while (Volatile.Read(ref watching))
                {
                    var now = Native.GetForegroundWindow();
                    if (now != last && sampleSet.Contains(now)) Interlocked.Increment(ref steals);
                    last = now;
                    Thread.Sleep(2);
                }
            }) { IsBackground = true };
            focus.Start();

            Print("visible", windows);

            Native.SetWindowPos(cover.Handle, Native.TopMost, 0, 0, 1500, 1200, Native.NoActivate | 0x40);
            System.Windows.Forms.Application.DoEvents();
            Thread.Sleep(3000);
            Print("covered", windows);
            cover.Hide();

            foreach (var h in windows.Keys) Native.ShowWindow(h, Native.ShowMinNoActive);
            Thread.Sleep(3000);
            Print("minimized", windows);
            Interlocked.Exchange(ref steals, 0);

            foreach (var h in windows.Keys)
            {
                Native.ShowWindow(h, Native.ShowNoActivate);
                Native.SetWindowPos(h, Native.Bottom, 0, 0, 0, 0, Native.NoMove | Native.NoSize | Native.NoActivate);
            }
            Thread.Sleep(3000);
            Print("restored-behind", windows);

            foreach (var h in windows.Keys) Native.ShowWindow(h, Native.ShowMinNoActive);
            Thread.Sleep(1000);
            foreach (var (h, n) in windows) Console.WriteLine($"park {n}: {Parking.Park(h)}");
            Thread.Sleep(3000);
            Print("parked", windows);
            Thread.Sleep(10000);
            Print("parked+10s", windows);
            var right = System.Windows.Forms.SystemInformation.VirtualScreen.Right;
            Console.WriteLine($"still parked: {windows.Keys.Count(h => Native.RectOf(h).Left >= right)}/{windows.Count}");
            Parking.Recover();
            Volatile.Write(ref watching, false);
            Console.WriteLine($"times a sample took focus during restore, park and recover: {steals}");
        }
        finally { Stop(process, chromium.Keys); }
    }

    static void Stop(Process samples, IEnumerable<IntPtr> chromium)
    {
        samples.StandardInput.Close();
        foreach (var h in chromium)
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            if (!Native.IsWindow(h) || pid == 0) continue;
            using var edge = Process.GetProcessById((int)pid);
            edge.Kill(entireProcessTree: true); // Our own throwaway profile, never the user's browser.
        }
    }

    static void HangTest()
    {
        var (process, windows) = Samples.Start("hung");
        var h = windows.Keys.First();
        process.StandardOutput.ReadLine(); // HANGING
        Thread.Sleep(300);
        foreach (var method in new[] { "WGC", "PW2" })
        {
            var hung = Native.IsHungAppWindow(h);
            var watch = Stopwatch.StartNew();
            var result = Take(h, method).Result;
            Console.WriteLine($"{method}: {result} after {watch.ElapsedMilliseconds} ms (IsHungAppWindow beforehand: {hung})");
        }
    }

    static void Probe(string name)
    {
        var windows = Find(name).ToDictionary(h => h, h => $"{h} {Native.ClassOf(h)}");
        foreach (var h in windows.Keys)
        {
            Native.GetWindowDisplayAffinity(h, out var affinity);
            var r = Native.RectOf(h);
            Console.WriteLine($"{h}: {r.Right - r.Left}x{r.Bottom - r.Top} minimized={Native.IsIconic(h)} affinity={affinity}");
        }
        if (windows.Count > 0) Print("now", windows);
    }

    // Holds a capture open so a person can look for a coloured border.
    static void Border(string name)
    {
        foreach (var h in Find(name).Take(1))
        {
            Console.WriteLine("borderless access: " +
                GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless).AsTask().Result);
            Console.WriteLine("Capturing repeatedly for 15 seconds. Look for a border around the window.");
            for (var end = Environment.TickCount64 + 15000; Environment.TickCount64 < end; Thread.Sleep(100)) Take(h, "WGC");
        }
    }

    static volatile bool stop;

    // Run over Remote Desktop. Waits for the user to disconnect, watches that state, then optionally
    // attaches the session to the PC's own screen, locks it, and watches again. The last part needs admin rights.
    static void Remote(string name, double disconnectedMinutes, double consoleMinutes)
    {
        Console.WriteLine($"admin: {Environment.IsPrivilegedProcess}");
        State();
        foreach (var h in Find(name))
        {
            Console.WriteLine($"{name} park: {Parking.Park(h)}");
            Parking.Recover();
        }
        new Thread(() =>
        {
            Thread.Sleep(45000); // Time to sample the connected state.
            Console.Error.WriteLine("\nDisconnect Remote Desktop now. Do not sign out.");
            for (int i = 0; i < 600 && Native.Session() != "disconnected"; i++) Thread.Sleep(1000);
            if (Native.Session() != "disconnected") { Console.WriteLine("never disconnected"); stop = true; return; }
            Thread.Sleep(TimeSpan.FromMinutes(disconnectedMinutes));
            if (consoleMinutes > 0 && Native.Session() == "disconnected")
            {
                var start = new ProcessStartInfo("tscon.exe", $"{Process.GetCurrentProcess().SessionId} /dest:console")
                    { RedirectStandardError = true, UseShellExecute = false };
                using var tscon = Process.Start(start)!;
                var error = tscon.StandardError.ReadToEnd().Trim();
                tscon.WaitForExit();
                // Lock straight away, so the PC is not left open to anyone near it.
                var locked = Native.LockWorkStation();
                Console.WriteLine($"tscon exit={tscon.ExitCode} {error}; lock requested={locked}");
                Thread.Sleep(3000);
                State();
                Thread.Sleep(TimeSpan.FromMinutes(consoleMinutes));
            }
            stop = true;
        }) { IsBackground = true }.Start();
        Watch(name, 30);
        State();
    }

    // Logs capture results across lock and monitor-off, with ticking windows as controls.
    static void Watch(string name, int minutes)
    {
        Native.WatchDisplay();
        Native.SetThreadExecutionState(0x80000001); // Keep the PC awake; the display may still turn off.
        var (process, windows) = Samples.Start("samples");
        var (_, chromium) = Samples.StartChromium();
        foreach (var (h, n) in chromium) windows[h] = n;
        foreach (var h in windows.Where(w => w.Value is "all-black" or "layered").Select(w => w.Key).ToList())
            windows.Remove(h);
        var parkedWpf = windows.First(w => w.Value == "wpf").Key;
        Console.WriteLine($"wpf: {Parking.Park(parkedWpf)}");
        windows[parkedWpf] = "wpf-parked";
        foreach (var h in Find(name)) windows[h] = name;

        var path = Path.Combine(AppContext.BaseDirectory, $"watch-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        using var log = new StreamWriter(path) { AutoFlush = true };
        log.WriteLine("time,lock,session,display,window,method,result,changed");
        Console.WriteLine($"Logging to {path}\nLock the PC now. Press Ctrl+C here when finished.");
        var last = new Dictionary<(IntPtr, string), string>();
        var end = DateTime.Now.AddMinutes(minutes);
        var tally = new SortedDictionary<string, (int Ok, int Changed, int Total)>();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop = true; };
        try
        {
            while (DateTime.Now < end && !stop)
            {
                foreach (var (h, n) in windows)
                    foreach (var m in Methods)
                    {
                        var (result, hash) = Take(h, m);
                        var changed = last.TryGetValue((h, m), out var old) && old != hash;
                        last[(h, m)] = hash;
                        var key = $"{Native.LockState()}, {Native.Session()}, display {Native.Display} | {n} {m}";
                        var t = tally.GetValueOrDefault(key);
                        tally[key] = (t.Ok + (result == "ok" ? 1 : 0), t.Changed + (changed ? 1 : 0), t.Total + 1);
                        log.WriteLine($"{DateTime.Now:HH:mm:ss},{Native.LockState()},{Native.Session()},{Native.Display},{n},{m},{result},{changed}");
                    }
                for (int i = 0; i < 40 && !stop; i++) Thread.Sleep(500);
            }
        }
        finally { Parking.Recover(); Stop(process, chromium.Keys); }
        foreach (var (key, t) in tally) Console.WriteLine($"{key}: {t.Ok}/{t.Total} ok, {t.Changed} changed");
        Console.WriteLine("Finished.");
    }
}
