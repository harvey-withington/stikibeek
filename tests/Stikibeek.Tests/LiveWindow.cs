using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Stikibeek.Tests;

/// <summary>Shows a real window on its own thread, and closes it on disposal.</summary>
sealed class LiveWindow : IDisposable
{
    // An older app that Windows enlarges, and a modern one that handles scaling itself.
    public const int Unaware = -1, PerMonitor = -4;

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    readonly Thread thread;
    QuietForm? form;
    public IntPtr Handle { get; private set; }

    public LiveWindow(int scaling = Unaware, Color? color = null)
    {
        using var ready = new ManualResetEventSlim();
        thread = new Thread(() =>
        {
            SetThreadDpiAwarenessContext(scaling);
            form = new QuietForm { BackColor = color ?? Color.Red, Size = new Size(300, 200), ShowInTaskbar = false };
            // A control in the corner, because child windows are drawn separately.
            form.Controls.Add(new Panel { BackColor = Color.Blue, Size = new Size(30, 30) });
            form.Shown += (_, _) => { Handle = form.Handle; ready.Set(); };
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    public void Do(Action<Form> action) => form!.Invoke(() => action(form));

    /// <summary>Adds a blue square outside normal painting, as Power Manager II does with its gauges.</summary>
    public void AddDetail() => Do(f =>
    {
        using var g = f.CreateGraphics();
        g.FillRectangle(Brushes.Blue, f.ClientSize.Width / 4, f.ClientSize.Height / 4,
            f.ClientSize.Width / 2, f.ClientSize.Height / 2);
    });

    public void Hang(ManualResetEventSlim until)
    {
        using var hanging = new ManualResetEventSlim();
        form!.BeginInvoke(() =>
        {
            hanging.Set();
            // Sleep, because waiting on an event here would keep handling window messages.
            while (!until.IsSet) Thread.Sleep(50);
        });
        hanging.Wait();
    }

    public void Dispose()
    {
        form!.BeginInvoke(form.Close);
        thread.Join();
    }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
