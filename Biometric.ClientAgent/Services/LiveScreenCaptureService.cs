using System.Buffers;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Biometric.ClientAgent.Services;

/// <summary>
/// Captures a designated display via DXGI Desktop Duplication (IDXGIOutputDuplication).
/// No Windows Graphics Capture (WGC), no picker popup, no yellow capture border.
/// Uses a single reusable D3D11 staging texture and pooled BGRA buffer to minimize overhead.
/// Fails closed on DXGI_ERROR_ACCESS_LOST (e.g., lock screen, UAC/Secure Desktop, mode switch).
/// </summary>
internal sealed class LiveScreenCaptureService
{
    private static readonly Guid IID_IDXGIOutput1 = new("00cddea8-939b-4b83-a340-a685226666cc");
    private static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private const int D3D_DRIVER_TYPE_UNKNOWN = 0;
    private const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;
    private const uint D3D11_SDK_VERSION = 7;

    private const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
    private const uint D3D11_USAGE_STAGING = 3;
    private const uint D3D11_CPU_ACCESS_READ = 0x20000;
    private const uint D3D11_MAP_READ = 1;

    private const int DXGI_ERROR_WAIT_TIMEOUT = unchecked((int)0x887A0027);
    private const int DXGI_ERROR_ACCESS_LOST = unchecked((int)0x887A0026);
    private const int DXGI_ERROR_INVALID_CALL = unchecked((int)0x887A0001);

    public static async Task CaptureAsync(
        DxgiDisplayInfo target,
        Stream destination,
        int fps,
        CancellationToken ct)
    {
        if (target.Width <= 0 || target.Height <= 0 || target.Width > 7680 || target.Height > 4320)
            throw new InvalidOperationException($"Unsupported display dimensions: {target.Width}x{target.Height}.");

        IntPtr factory = IntPtr.Zero;
        IntPtr adapter = IntPtr.Zero;
        IntPtr output = IntPtr.Zero;
        IntPtr output1 = IntPtr.Zero;
        IntPtr d3dDevice = IntPtr.Zero;
        IntPtr d3dContext = IntPtr.Zero;
        IntPtr duplication = IntPtr.Zero;
        IntPtr stagingTexture = IntPtr.Zero;

        int rowBytes = checked(target.Width * 4);
        int frameBytes = checked(rowBytes * target.Height);
        byte[] rentedBuffer = ArrayPool<byte>.Shared.Rent(frameBytes);
        bool hasLastFrame = false;

        try
        {
            var factoryIid = DxgiDisplayEnumerator.IID_IDXGIFactory1;
            Marshal.ThrowExceptionForHR(DxgiDisplayEnumerator.CreateDXGIFactory1(ref factoryIid, out factory));

            var enumAdapters1 = DxgiDisplayEnumerator.GetVTableDelegate<DxgiDisplayEnumerator.EnumAdapters1Delegate>(factory, 12);
            Marshal.ThrowExceptionForHR(enumAdapters1(factory, (uint)target.AdapterIndex, out adapter));

            var enumOutputs = DxgiDisplayEnumerator.GetVTableDelegate<DxgiDisplayEnumerator.EnumOutputsDelegate>(adapter, 7);
            Marshal.ThrowExceptionForHR(enumOutputs(adapter, (uint)target.OutputIndex, out output));

            // Create D3D11 device on the exact adapter that owns the target display.
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(
                adapter,
                D3D_DRIVER_TYPE_UNKNOWN,
                IntPtr.Zero,
                D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                IntPtr.Zero,
                0,
                D3D11_SDK_VERSION,
                out d3dDevice,
                out _,
                out d3dContext));

            var output1Iid = IID_IDXGIOutput1;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(output, in output1Iid, out output1));

            var duplicateOutput = DxgiDisplayEnumerator.GetVTableDelegate<DuplicateOutputDelegate>(output1, 22);
            Marshal.ThrowExceptionForHR(duplicateOutput(output1, d3dDevice, out duplication));

            // Single reusable CPU-readable staging texture.
            var texDesc = new D3D11_TEXTURE2D_DESC
            {
                Width = (uint)target.Width,
                Height = (uint)target.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleCount = 1,
                SampleQuality = 0,
                Usage = D3D11_USAGE_STAGING,
                BindFlags = 0,
                CPUAccessFlags = D3D11_CPU_ACCESS_READ,
                MiscFlags = 0
            };

            var createTexture2D = DxgiDisplayEnumerator.GetVTableDelegate<CreateTexture2DDelegate>(d3dDevice, 5);
            Marshal.ThrowExceptionForHR(createTexture2D(d3dDevice, ref texDesc, IntPtr.Zero, out stagingTexture));

            var acquireNextFrame = DxgiDisplayEnumerator.GetVTableDelegate<AcquireNextFrameDelegate>(duplication, 8);
            var releaseFrame = DxgiDisplayEnumerator.GetVTableDelegate<ReleaseFrameDelegate>(duplication, 14);
            var copyResource = DxgiDisplayEnumerator.GetVTableDelegate<CopyResourceDelegate>(d3dContext, 47);
            var map = DxgiDisplayEnumerator.GetVTableDelegate<MapDelegate>(d3dContext, 14);
            var unmap = DxgiDisplayEnumerator.GetVTableDelegate<UnmapDelegate>(d3dContext, 15);

            var intervalMs = Math.Max(16, (int)Math.Round(1000d / Math.Clamp(fps, 1, 30)));
            var timeoutMs = (uint)Math.Clamp(intervalMs, 16, 100);
            var keepaliveEvery = TimeSpan.FromMilliseconds(Math.Max(250, intervalMs * 2));
            var lastWriteUtc = DateTime.MinValue;

            bool cursorVisible = false;
            int cursorX = 0;
            int cursorY = 0;

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
            while (await timer.WaitForNextTickAsync(ct))
            {
                IntPtr desktopResource = IntPtr.Zero;
                IntPtr desktopTexture = IntPtr.Zero;
                bool frameAcquired = false;

             

                try
                {
                    int hr = acquireNextFrame(
                    duplication,
                    timeoutMs,
                    out var frameInfo,
                    out desktopResource);

                    if (hr == DXGI_ERROR_WAIT_TIMEOUT)
                    {
                        // Static screen optimization: avoid GPU/staging copy; send cached frame only for keepalive.
                        if (hasLastFrame && DateTime.UtcNow - lastWriteUtc >= keepaliveEvery)
                        {
                            await destination.WriteAsync(rentedBuffer.AsMemory(0, frameBytes), ct);
                            lastWriteUtc = DateTime.UtcNow;
                        }
                        continue;
                    }

                    if (hr == DXGI_ERROR_ACCESS_LOST || hr == DXGI_ERROR_INVALID_CALL)
                        throw new InvalidOperationException("DXGI desktop access lost (lock screen, UAC, or display change).");

                    Marshal.ThrowExceptionForHR(hr);
                    frameAcquired = true;

                    if (frameInfo.LastMouseUpdateTime != 0)
                    {
                        cursorVisible = frameInfo.PointerVisible != 0;

                        cursorX = frameInfo.PointerPosition.X;
                        cursorY = frameInfo.PointerPosition.Y;
                    }

                    var texIid = IID_ID3D11Texture2D;
                    Marshal.ThrowExceptionForHR(Marshal.QueryInterface(desktopResource, in texIid, out desktopTexture));

                    copyResource(d3dContext, stagingTexture, desktopTexture);

                    hr = map(d3dContext, stagingTexture, 0, D3D11_MAP_READ, 0, out var mapped);
                    Marshal.ThrowExceptionForHR(hr);
                    try
                    {
                        unsafe
                        {
                            byte* srcBase = (byte*)mapped.pData;
                            fixed (byte* dstBase = rentedBuffer)
                            {
                                if (mapped.RowPitch == rowBytes)
                                {
                                    Buffer.MemoryCopy(srcBase, dstBase, frameBytes, frameBytes);
                                }
                                else
                                {
                                    for (int y = 0; y < target.Height; y++)
                                    {
                                        Buffer.MemoryCopy(
                                            srcBase + (y * mapped.RowPitch),
                                            dstBase + (y * rowBytes),
                                            rowBytes,
                                            rowBytes);
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        unmap(d3dContext, stagingTexture, 0);
                    }

                    hasLastFrame = true;
                    // Render the separate mouse pointer onto the fresh frame.
                    if (cursorVisible)
                    {
                        DrawMouseCursor(
                            rentedBuffer,
                            target.Width,
                            target.Height,
                            cursorX,
                            cursorY);
                    }

                    // Send the completed frame to FFmpeg.
                    await destination.WriteAsync(
                        rentedBuffer.AsMemory(0, frameBytes),
                        ct);
                    lastWriteUtc = DateTime.UtcNow;
                }
                finally
                {
                    if (desktopTexture != IntPtr.Zero) Marshal.Release(desktopTexture);
                    if (desktopResource != IntPtr.Zero) Marshal.Release(desktopResource);
                    if (frameAcquired)
                    {
                        try { releaseFrame(duplication); } catch { /* ignore release errors during teardown */ }
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rentedBuffer);
            if (stagingTexture != IntPtr.Zero) Marshal.Release(stagingTexture);
            if (duplication != IntPtr.Zero) Marshal.Release(duplication);
            if (output1 != IntPtr.Zero) Marshal.Release(output1);
            if (output != IntPtr.Zero) Marshal.Release(output);
            if (adapter != IntPtr.Zero) Marshal.Release(adapter);
            if (d3dContext != IntPtr.Zero) Marshal.Release(d3dContext);
            if (d3dDevice != IntPtr.Zero) Marshal.Release(d3dDevice);
            if (factory != IntPtr.Zero) Marshal.Release(factory);
        }
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(
        IntPtr pAdapter,
        int driverType,
        IntPtr software,
        uint flags,
        IntPtr pFeatureLevels,
        uint featureLevels,
        uint sdkVersion,
        out IntPtr ppDevice,
        out int pFeatureLevel,
        out IntPtr ppImmediateContext);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DuplicateOutputDelegate(IntPtr output1, IntPtr device, out IntPtr ppOutputDuplication);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTexture2DDelegate(
        IntPtr device,
        ref D3D11_TEXTURE2D_DESC pDesc,
        IntPtr pInitialData,
        out IntPtr ppTexture2D);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int AcquireNextFrameDelegate(
        IntPtr duplication,
        uint timeoutInMilliseconds,
        out DXGI_OUTDUPL_FRAME_INFO pFrameInfo,
        out IntPtr ppDesktopResource);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ReleaseFrameDelegate(IntPtr duplication);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CopyResourceDelegate(IntPtr context, IntPtr pDstResource, IntPtr pSrcResource);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int MapDelegate(
        IntPtr context,
        IntPtr pResource,
        uint subresource,
        uint mapType,
        uint mapFlags,
        out D3D11_MAPPED_SUBRESOURCE pMappedResource);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void UnmapDelegate(IntPtr context, IntPtr pResource, uint subresource);

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_TEXTURE2D_DESC
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CPUAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_MAPPED_SUBRESOURCE
    {
        public IntPtr pData;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_OUTDUPL_FRAME_INFO
    {
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public POINT PointerPosition;
        public int PointerVisible;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorInfo(
        ref CURSORINFO pci);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DrawIconEx(
        IntPtr hdc,
        int xLeft,
        int yTop,
        IntPtr hIcon,
        int cxWidth,
        int cyWidth,
        uint istepIfAniCur,
        IntPtr hbrFlickerFreeDraw,
        uint diFlags);

    private const int CURSOR_SHOWING = 0x00000001;
    private const uint DI_NORMAL = 0x0003;

    private static unsafe void DrawMouseCursor(
        byte[] buffer,
        int width,
        int height,
        int cursorX,
        int cursorY)
    {
        var cursorInfo = new CURSORINFO
        {
            cbSize = Marshal.SizeOf<CURSORINFO>()
        };

        if (!GetCursorInfo(ref cursorInfo))
            return;

        if ((cursorInfo.flags & CURSOR_SHOWING) == 0 ||
            cursorInfo.hCursor == IntPtr.Zero)
            return;

        fixed (byte* bufferPtr = buffer)
        {
            using var bitmap = new Bitmap(
                width,
                height,
                width * 4,
                PixelFormat.Format32bppRgb,
                (IntPtr)bufferPtr);

            using var graphics = Graphics.FromImage(bitmap);

            IntPtr hdc = graphics.GetHdc();

            try
            {
                DrawIconEx(
                    hdc,
                    cursorX,
                    cursorY,
                    cursorInfo.hCursor,
                    0,
                    0,
                    0,
                    IntPtr.Zero,
                    DI_NORMAL);
            }
            finally
            {
                graphics.ReleaseHdc(hdc);
            }
        }
    }
}
