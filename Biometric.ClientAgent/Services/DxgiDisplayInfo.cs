namespace Biometric.ClientAgent.Services;

internal sealed record DxgiDisplayInfo(
    int MonitorIndex,
    int AdapterIndex,
    int OutputIndex,
    string Name,
    int Width,
    int Height,
    bool IsPrimary);
