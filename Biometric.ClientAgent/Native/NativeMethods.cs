using System.Runtime.InteropServices;
using System.Text;

namespace Biometric.ClientAgent.Native;

/// <summary>
/// P/Invoke declarations for the Win32 APIs needed by the ClientAgent.
/// All methods are thin wrappers — no logic lives here.
/// </summary>
internal static class NativeMethods
{
    // ── Foreground window ───────────────────────────────────────────────────

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    // ── Idle detection ──────────────────────────────────────────────────────

    [DllImport("user32.dll")]
    internal static extern bool GetLastInputInfo(ref LastInputInfo plii);

    [StructLayout(LayoutKind.Sequential)]
    internal struct LastInputInfo
    {
        public uint cbSize;
        public uint dwTime; // Tick count of last input event (milliseconds since boot)
    }

    /// <summary>
    /// Returns the number of milliseconds since the last keyboard or mouse input.
    /// </summary>
    internal static uint GetIdleMilliseconds()  //This prevents an unsuccessful Windows API call from producing a false, extremely large idle duration.
    {
        var info = new LastInputInfo
        {
            cbSize = (uint)Marshal.SizeOf<LastInputInfo>()
        };

        if (!GetLastInputInfo(ref info))
        {
            return 0;
        }

        return unchecked(
            (uint)Environment.TickCount - info.dwTime);
    }

    // ── Virtual desktop / session ───────────────────────────────────────────

    [DllImport("kernel32.dll")]
    internal static extern uint GetCurrentThreadId();

    // ── Screen capture ──────────────────────────────────────────────────────
    // Actual capture uses System.Drawing.Graphics.CopyFromScreen — no P/Invoke needed.

    // ── Monitor dimensions ──────────────────────────────────────────────────

    [DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int nIndex);

    internal const int SM_CXSCREEN = 0;
    internal const int SM_CYSCREEN = 1;

    // ── Window state ────────────────────────────────────────────────────────

    [DllImport("user32.dll")]
    internal static extern bool IsIconic(IntPtr hWnd); // Minimised?

    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr hWnd);
}
