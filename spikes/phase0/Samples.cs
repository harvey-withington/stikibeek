using System.Diagnostics;
using System.Drawing;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

// Windows that tick four times a second, so a frozen picture is obvious.
// Prints "handle name" for each, then READY. Exits when stdin closes.
static class Samples
{
    sealed class Quiet : Forms.Form
    {
        protected override bool ShowWithoutActivation => true;
        public Quiet() => DoubleBuffered = true;
    }

    public static void Run()
    {
        int index = 0;
        Point Next() => new(60 + index % 3 * 440, 60 + index++ / 3 * 340);

        Quiet Make(string name, bool tick = true)
        {
            var form = new Quiet
            {
                Text = "Lab " + name, StartPosition = Forms.FormStartPosition.Manual,
                Location = Next(), Size = new Size(420, 320), BackColor = Color.SteelBlue
            };
            if (tick)
            {
                form.Paint += (_, e) => e.Graphics.DrawString($"{name}\n{Environment.TickCount64}",
                    new Font("Segoe UI", 20), Brushes.White, 10, 60);
                var timer = new Forms.Timer { Interval = 250, Enabled = true };
                timer.Tick += (_, _) => form.Invalidate();
            }
            return form;
        }

        void Show(Quiet form, string name)
        {
            form.Show();
            Console.WriteLine($"{form.Handle} {name}");
        }

        Show(Make("gdi"), "gdi");
        var bare = Make("untitled-borderless");
        bare.FormBorderStyle = Forms.FormBorderStyle.None;
        bare.Text = "";
        Show(bare, "untitled-borderless");
        var layered = Make("layered");
        layered.Opacity = 0.9;
        Show(layered, "layered");
        var black = Make("black", tick: false);
        black.BackColor = Color.Black;
        Show(black, "all-black");
        var blocked = Make("blocked");
        Show(blocked, "capture-blocked");
        Native.SetWindowDisplayAffinity(blocked.Handle, 0x11);

        var text = new Wpf.Controls.TextBlock { FontSize = 26, Foreground = Wpf.Media.Brushes.White };
        var window = new Wpf.Window
        {
            Title = "Lab wpf", Content = text, Background = Wpf.Media.Brushes.DarkGreen, ShowActivated = false
        };
        window.Show();
        var handle = new Wpf.Interop.WindowInteropHelper(window).Handle;
        var at = Next();
        Native.SetWindowPos(handle, 0, at.X, at.Y, 420, 320, Native.NoZOrder | Native.NoActivate);
        var clock = new Wpf.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        clock.Tick += (_, _) => text.Text = $"wpf\n{Environment.TickCount64}";
        clock.Start();
        Console.WriteLine($"{handle} wpf");

        Console.WriteLine("READY");
        new Thread(() => { Console.In.ReadToEnd(); Environment.Exit(0); }) { IsBackground = true }.Start();
        Forms.Application.Run();
    }

    // A window that stops responding for 15 seconds, starting 2 seconds after it is shown.
    public static void RunHung()
    {
        var form = new Quiet { Text = "Lab hung", Size = new Size(420, 320), BackColor = Color.Maroon };
        form.Show();
        Console.WriteLine($"{form.Handle} hung");
        Console.WriteLine("READY");
        var timer = new Forms.Timer { Interval = 2000, Enabled = true };
        timer.Tick += (_, _) => { timer.Stop(); Console.WriteLine("HANGING"); Thread.Sleep(15000); Environment.Exit(0); };
        Forms.Application.Run();
    }

    public static (Process Process, Dictionary<IntPtr, string> Windows) Start(string mode)
    {
        var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, mode)
        {
            RedirectStandardOutput = true, RedirectStandardInput = true, UseShellExecute = false
        })!;
        var windows = new Dictionary<IntPtr, string>();
        while (process.StandardOutput.ReadLine() is { } line && line != "READY")
        {
            var parts = line.Split(' ', 2);
            windows[new IntPtr(long.Parse(parts[0]))] = parts[1];
        }
        return (process, windows);
    }

    // A real Chromium window, standing in for Electron apps. Uses its own throwaway profile.
    public static (string Profile, Dictionary<IntPtr, string> Windows) StartChromium()
    {
        var folder = Directory.CreateTempSubdirectory("glance-lab-").FullName;
        var page = Path.Combine(folder, "tick.html");
        File.WriteAllText(page, "<title>Lab chromium</title><body style='background:#639;color:#fff;font:28px sans-serif'>" +
            "chromium<p id=t><script>setInterval(()=>t.textContent=Date.now(),250)</script>");
        var before = Native.WindowsOf(IsEdge).ToHashSet();
        var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            @"Microsoft\Edge\Application\msedge.exe");
        var windows = new Dictionary<IntPtr, string>();
        if (!File.Exists(edge)) return (folder, windows);
        Process.Start(edge, [$"--user-data-dir={folder}\\profile", "--no-first-run", "--no-default-browser-check",
            "--window-position=60,740", "--window-size=420,320", $"--app={new Uri(page)}"]);
        for (int i = 0; i < 40 && windows.Count == 0; i++)
        {
            Thread.Sleep(250);
            foreach (var h in Native.WindowsOf(IsEdge)) if (!before.Contains(h)) windows[h] = "chromium";
        }
        return (folder, windows);
    }

    static bool IsEdge(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName == "msedge"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
