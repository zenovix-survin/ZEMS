using System.Runtime.InteropServices;

namespace Biometric.ClientAgent.Services;

/// <summary>
/// Pure DXGI display enumerator using COM vtable interop (no WGC / no extra NuGet deps).
/// Tracks (AdapterIndex, OutputIndex) so multi-GPU systems duplicate from the owning adapter.
/// </summary>
internal static class DxgiDisplayEnumerator
{
    internal static readonly Guid IID_IDXGIFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    internal const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);
    internal const int DXGI_ADAPTER_FLAG_SOFTWARE = 2;

    public static IReadOnlyList<DxgiDisplayInfo> Enumerate()
    {
        var results = new List<DxgiDisplayInfo>();
        IntPtr factory = IntPtr.Zero;
        try
        {
            var iid = IID_IDXGIFactory1;
            var hr = CreateDXGIFactory1(ref iid, out factory);
            if (hr < 0 || factory == IntPtr.Zero) return results;

            var enumAdapters1 = GetVTableDelegate<EnumAdapters1Delegate>(factory, 12);
            int monitorIndex = 0;

            for (uint adapterIdx = 0; ; adapterIdx++)
            {
                hr = enumAdapters1(factory, adapterIdx, out var adapter);
                if (hr == DXGI_ERROR_NOT_FOUND || adapter == IntPtr.Zero) break;
                if (hr < 0) break;

                try
                {
                    var getDesc1 = GetVTableDelegate<GetAdapterDesc1Delegate>(adapter, 10);
                    if (getDesc1(adapter, out var adapterDesc) >= 0 &&
                        (adapterDesc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0)
                    {
                        continue; // Skip WARP / software adapters.
                    }

                    var enumOutputs = GetVTableDelegate<EnumOutputsDelegate>(adapter, 7);
                    for (uint outputIdx = 0; ; outputIdx++)
                    {
                        hr = enumOutputs(adapter, outputIdx, out var output);
                        if (hr == DXGI_ERROR_NOT_FOUND || output == IntPtr.Zero) break;
                        if (hr < 0) break;

                        try
                        {
                            var getOutputDesc = GetVTableDelegate<GetOutputDescDelegate>(output, 7);
                            if (getOutputDesc(output, out var desc) < 0 || desc.AttachedToDesktop == 0)
                                continue;

                            int width = desc.DesktopCoordinates.Right - desc.DesktopCoordinates.Left;
                            int height = desc.DesktopCoordinates.Bottom - desc.DesktopCoordinates.Top;
                            if (width <= 0 || height <= 0) continue;

                            bool isPrimary = desc.DesktopCoordinates.Left == 0 && desc.DesktopCoordinates.Top == 0;
                            string deviceName = string.IsNullOrWhiteSpace(desc.DeviceName)
                                ? $"Display {monitorIndex + 1}"
                                : desc.DeviceName.TrimEnd('\0');

                            results.Add(new DxgiDisplayInfo(
                                MonitorIndex: monitorIndex++,
                                AdapterIndex: (int)adapterIdx,
                                OutputIndex: (int)outputIdx,
                                Name: deviceName,
                                Width: width,
                                Height: height,
                                IsPrimary: isPrimary));
                        }
                        finally
                        {
                            Marshal.Release(output);
                        }
                    }
                }
                finally
                {
                    Marshal.Release(adapter);
                }
            }
        }
        finally
        {
            if (factory != IntPtr.Zero) Marshal.Release(factory);
        }

        // Ensure deterministic ordering with primary display identified clearly.
        return results;
    }

    public static DxgiDisplayInfo ResolveTarget(int requestedMonitorIndex)
    {
        var displays = Enumerate();
        if (displays.Count == 0)
            throw new InvalidOperationException("No active DXGI displays detected.");

        var exact = displays.FirstOrDefault(d => d.MonitorIndex == requestedMonitorIndex);
        if (exact != null) return exact;

        var primary = displays.FirstOrDefault(d => d.IsPrimary);
        return primary ?? displays[0];
    }

    internal static TDelegate GetVTableDelegate<TDelegate>(IntPtr comObject, int slot) where TDelegate : Delegate
    {
        var vtable = Marshal.ReadIntPtr(comObject);
        var methodPtr = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<TDelegate>(methodPtr);
    }

    [DllImport("dxgi.dll", ExactSpelling = true)]
    internal static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int EnumAdapters1Delegate(IntPtr factory, uint adapter, out IntPtr ppAdapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int EnumOutputsDelegate(IntPtr adapter, uint output, out IntPtr ppOutput);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetAdapterDesc1Delegate(IntPtr adapter, out DXGI_ADAPTER_DESC1 pDesc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetOutputDescDelegate(IntPtr output, out DXGI_OUTPUT_DESC pDesc);

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DXGI_OUTPUT_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public RECT DesktopCoordinates;
        public int AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public ulong AdapterLuid;
        public uint Flags;
    }
}
