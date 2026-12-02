using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Biometric.AgentService.Services;

internal static class SessionLauncher
{
    private const int WtsActive = 0;

    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint CreateNewProcessGroup = 0x00000200;

    public static IReadOnlyList<uint> GetActiveSessionIds()
    {
        if (!WTSEnumerateSessions(
                IntPtr.Zero,
                0,
                1,
                out IntPtr sessionInfo,
                out int count))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "WTSEnumerateSessions failed.");
        }

        try
        {
            var result = new List<uint>();

            int size = Marshal.SizeOf<WtsSessionInfo>();
            IntPtr current = sessionInfo;

            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<WtsSessionInfo>(current);

                // Session 0 belongs to Windows services.
                if (item.SessionId > 0 && (int)item.State == WtsActive)
                    result.Add((uint)item.SessionId);

                current = IntPtr.Add(current, size);
            }

            return result;
        }
        finally
        {
            WTSFreeMemory(sessionInfo);
        }
    }

    public static void LaunchInSession(
        string exePath,
        uint sessionId)
    {
        if (!File.Exists(exePath))
            throw new FileNotFoundException(
                "ClientAgent executable was not found.",
                exePath);

        if (!WTSQueryUserToken(sessionId, out IntPtr userToken))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                $"WTSQueryUserToken failed for session {sessionId}.");
        }

        IntPtr environment = IntPtr.Zero;

        try
        {
            if (!CreateEnvironmentBlock(
                    out environment,
                    userToken,
                    false))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "CreateEnvironmentBlock failed.");
            }

            var startup = new StartupInfo
            {
                cb = Marshal.SizeOf<StartupInfo>(),
                lpDesktop = @"winsta0\default"
            };

            var commandLine = new StringBuilder($"\"{exePath}\"");

            bool started = CreateProcessAsUser(
                userToken,
                exePath,
                commandLine,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                CreateUnicodeEnvironment | CreateNewProcessGroup,
                environment,
                Path.GetDirectoryName(exePath),
                ref startup,
                out var processInfo);

            if (!started)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    $"CreateProcessAsUser failed for session {sessionId}.");
            }

            CloseHandle(processInfo.hThread);
            CloseHandle(processInfo.hProcess);
        }
        finally
        {
            if (environment != IntPtr.Zero)
                DestroyEnvironmentBlock(environment);

            CloseHandle(userToken);
        }
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(
        IntPtr server,
        int reserved,
        int version,
        out IntPtr sessionInfo,
        out int count);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(
        uint sessionId,
        out IntPtr token);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(
        out IntPtr environment,
        IntPtr token,
        bool inherit);

    [DllImport("userenv.dll")]
    private static extern bool DestroyEnvironmentBlock(
        IntPtr environment);

    [DllImport(
        "advapi32.dll",
        SetLastError = true,
        CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(
        IntPtr token,
        string applicationName,
        StringBuilder commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string? currentDirectory,
        ref StartupInfo startupInfo,
        out ProcessInformation processInfo);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public int SessionId;
        public IntPtr WinStationName;
        public WtsConnectState State;
    }

    private enum WtsConnectState
    {
        Active = 0,
        Connected = 1,
        ConnectQuery = 2,
        Shadow = 3,
        Disconnected = 4,
        Idle = 5,
        Listen = 6,
        Reset = 7,
        Down = 8,
        Init = 9
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public uint dwX;
        public uint dwY;
        public uint dwXSize;
        public uint dwYSize;
        public uint dwXCountChars;
        public uint dwYCountChars;
        public uint dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint ProcessId;
        public uint ThreadId;
    }
}