using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

// Takes one picture of a window from the desktop compositor.
static class GraphicsCapture
{
    static IDirect3DDevice? device;

    // Returns null if Windows supplies no frame in time. Callers must not run this concurrently.
    public static Bitmap? Take(IntPtr hwnd)
    {
        try
        {
            device ??= CreateDevice();
            var item = CreateItem(hwnd);
            using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, item.Size);
            using var session = pool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = false;
            // Hides the yellow capture border where Windows allows it.
            try { session.IsBorderRequired = false; } catch (Exception) { }
            session.StartCapture();

            var deadline = Environment.TickCount64 + 1000;
            while (Environment.TickCount64 < deadline)
            {
                using var frame = pool.TryGetNextFrame();
                if (frame is not null) return ToBitmap(frame);
                Thread.Sleep(15);
            }
            return null;
        }
        catch
        {
            device = null; // Recreate next time, in case the graphics device was lost.
            throw;
        }
    }

    static Bitmap ToBitmap(Direct3D11CaptureFrame frame)
    {
        using var source = SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface)
            .AsTask().GetAwaiter().GetResult();
        int width = source.PixelWidth, height = source.PixelHeight;
        var pixels = new byte[width * height * 4];
        source.CopyToBuffer(pixels.AsBuffer());

        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(pixels, y * width * 4, data.Scan0 + y * data.Stride, width * 4);
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    static IDirect3DDevice CreateDevice()
    {
        const uint bgraSupport = 0x20, sdkVersion = 7;
        // 1 = hardware GPU, 5 = software renderer.
        int hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, bgraSupport,
            IntPtr.Zero, 0, sdkVersion, out var d3d, IntPtr.Zero, IntPtr.Zero);
        if (hr < 0)
            hr = D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, bgraSupport,
                IntPtr.Zero, 0, sdkVersion, out d3d, IntPtr.Zero, IntPtr.Zero);
        Marshal.ThrowExceptionForHR(hr);

        IntPtr dxgi = IntPtr.Zero, inspectable = IntPtr.Zero;
        try
        {
            var dxgiId = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, in dxgiId, out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out inspectable));
            return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            if (inspectable != IntPtr.Zero) Marshal.Release(inspectable);
            if (dxgi != IntPtr.Zero) Marshal.Release(dxgi);
            Marshal.Release(d3d);
        }
    }

    static GraphicsCaptureItem CreateItem(IntPtr hwnd)
    {
        const string name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        var interopId = typeof(IGraphicsCaptureItemInterop).GUID;
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var hstring));
        IntPtr factory = IntPtr.Zero, item = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(hstring, ref interopId, out factory));
            var interop = (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(factory);
            var itemId = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            Marshal.ThrowExceptionForHR(interop.CreateForWindow(hwnd, ref itemId, out item));
            return GraphicsCaptureItem.FromAbi(item);
        }
        finally
        {
            if (item != IntPtr.Zero) Marshal.Release(item);
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            WindowsDeleteString(hstring);
        }
    }

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphicsCaptureItemInterop
    {
        [PreserveSig] int CreateForWindow(IntPtr window, ref Guid iid, out IntPtr result);
        [PreserveSig] int CreateForMonitor(IntPtr monitor, ref Guid iid, out IntPtr result);
    }

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, out IntPtr device,
        IntPtr featureLevel, IntPtr context);
    [DllImport("d3d11.dll")]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr result);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    static extern int WindowsCreateString(string text, int length, out IntPtr hstring);
    [DllImport("combase.dll")]
    static extern int WindowsDeleteString(IntPtr hstring);
    [DllImport("combase.dll")]
    static extern int RoGetActivationFactory(IntPtr className, ref Guid iid, out IntPtr factory);
}
