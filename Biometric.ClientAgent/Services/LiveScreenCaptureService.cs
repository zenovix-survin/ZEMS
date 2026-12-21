using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Biometric.ClientAgent.Services;

// Only a locally selected GraphicsCaptureItem is accepted. No remote
// monitor selection, no desktop capture fallback, no border suppression.
internal sealed class LiveScreenCaptureService
{
    public static async Task<GraphicsCaptureItem?> SelectAsync(Form owner)
    {
        if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("Windows Graphics Capture unavailable.");
        var picker = new GraphicsCapturePicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, owner.Handle);
        return await picker.PickSingleItemAsync();
    }

    public static async Task CaptureAsync(GraphicsCaptureItem item, Stream destination, int fps, int width, int height, CancellationToken ct)
    {
        var size = item.Size;
        if (size.Width != width || size.Height != height || size.Width <= 0 || size.Height <= 0 || size.Width > 7680 || size.Height > 4320)
            throw new InvalidOperationException("Unsupported capture size.");
        using var device = CreateDevice();
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device,
            DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
        using var session = pool.CreateCaptureSession(item);
        var bytes = new byte[checked(size.Width * size.Height * 4)];
        var buffer = new Windows.Storage.Streams.Buffer((uint)bytes.Length);
        session.StartCapture();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1d / fps));
        while (await timer.WaitForNextTickAsync(ct))
        {
            using var frame = pool.TryGetNextFrame();
            if (frame == null) continue;
            if (frame.ContentSize.Width != size.Width || frame.ContentSize.Height != size.Height)
                throw new InvalidOperationException("Capture source resized. Select it again.");
            using var copy = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
            using var bitmap = SoftwareBitmap.Convert(copy, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
            bitmap.CopyToBuffer(buffer);
            using var reader = DataReader.FromBuffer(buffer);
            reader.ReadBytes(bytes);
            await destination.WriteAsync(bytes.AsMemory(), ct);
        }
    }

    private static IDirect3DDevice CreateDevice()
    {
        IntPtr d3d = IntPtr.Zero, dxgi = IntPtr.Zero, inspectable = IntPtr.Zero, context = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20,
                IntPtr.Zero, 0, 7, out d3d, out _, out context));
            var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, ref iid, out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out inspectable));
            return WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            if (inspectable != IntPtr.Zero) Marshal.Release(inspectable);
            if (dxgi != IntPtr.Zero) Marshal.Release(dxgi);
            if (context != IntPtr.Zero) Marshal.Release(context);
            if (d3d != IntPtr.Zero) Marshal.Release(d3d);
        }
    }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelsCount, uint sdkVersion, out IntPtr device,
        out int featureLevel, out IntPtr immediateContext);

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);
}
