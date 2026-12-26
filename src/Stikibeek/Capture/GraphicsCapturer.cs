using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace Stikibeek;

/// <summary>Takes one picture of a window from the desktop compositor (Windows.Graphics.Capture).</summary>
sealed class GraphicsCapturer
{
    const int WaitMilliseconds = 1000, HardwareDriver = 1, SoftwareDriver = 5;

    readonly Lock gate = new();
    IDirect3DDevice? device;

    /// <summary>Returns null if Windows supplies no frame in time, or capture fails.</summary>
    public RawImage? Take(IntPtr window)
    {
        lock (gate)
        {
            try { return TakeFrame(window); }
            catch (Exception e) when (e is COMException or ArgumentException or InvalidOperationException or InvalidCastException)
            {
                device = null; // Recreate it next time, in case the graphics device was lost.
                return null;
            }
        }
    }

    RawImage? TakeFrame(IntPtr window)
    {
        device ??= CreateDevice();
        var item = CreateItem(window);
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, item.Size);
        using var session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        // Hides the coloured border where Windows allows it.
        try { session.IsBorderRequired = false; }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException) { }
        session.StartCapture();

        for (var end = Environment.TickCount64 + WaitMilliseconds; Environment.TickCount64 < end; Thread.Sleep(15))
        {
            using var frame = pool.TryGetNextFrame();
            if (frame is null) continue;
            using var picture = SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface).AsTask().GetAwaiter().GetResult();
            var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
            picture.CopyToBuffer(pixels.AsBuffer());
            return new RawImage(picture.PixelWidth, picture.PixelHeight, pixels);
        }
        return null;
    }

    static IDirect3DDevice CreateDevice()
    {
        var result = CreateD3D(HardwareDriver, out var d3d);
        if (result < 0) result = CreateD3D(SoftwareDriver, out d3d);
        Marshal.ThrowExceptionForHR(result);

        IntPtr dxgi = 0, inspectable = 0;
        try
        {
            var dxgiId = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, in dxgiId, out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out inspectable));
            return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            if (inspectable != 0) Marshal.Release(inspectable);
            if (dxgi != 0) Marshal.Release(dxgi);
            Marshal.Release(d3d);
        }
    }

    static int CreateD3D(int driver, out IntPtr d3d) =>
        D3D11CreateDevice(0, driver, 0, 0x20 /* BGRA support */, 0, 0, 7, out d3d, 0, 0);

    static GraphicsCaptureItem CreateItem(IntPtr window)
    {
        const string name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        var interopId = typeof(IGraphicsCaptureItemInterop).GUID;
        var itemId = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var text));
        IntPtr factory = 0, item = 0;
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(text, ref interopId, out factory));
            var interop = (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(factory);
            Marshal.ThrowExceptionForHR(interop.CreateForWindow(window, ref itemId, out item));
            return GraphicsCaptureItem.FromAbi(item);
        }
        finally
        {
            if (item != 0) Marshal.Release(item);
            if (factory != 0) Marshal.Release(factory);
            WindowsDeleteString(text);
        }
    }

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphicsCaptureItemInterop
    {
        [PreserveSig] int CreateForWindow(IntPtr window, ref Guid id, out IntPtr result);
        [PreserveSig] int CreateForMonitor(IntPtr monitor, ref Guid id, out IntPtr result);
    }

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels,
        uint levelCount, uint sdkVersion, out IntPtr device, IntPtr level, IntPtr context);
    [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr result);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    static extern int WindowsCreateString(string text, int length, out IntPtr result);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr text);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, ref Guid id, out IntPtr factory);
}
