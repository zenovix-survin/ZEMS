namespace Biometric.ClientAgent.Models;

public static class BrowserActivityState
{
    private static readonly object Sync = new();
    private static string? _browser, _url, _title;
    private static DateTime _observedAtUtc;
    private static bool _focused;

    public static void Update(string? browser, string? url, string? title, bool focused, DateTime observedAtUtc)
    {
        lock (Sync)
        {
            _browser = browser; _url = url; _title = title;
            _focused = focused; _observedAtUtc = observedAtUtc;
        }
    }

    public static (string? Browser, string? Url, string? Title, bool Focused, DateTime ObservedAtUtc) GetSnapshot()
    {
        lock (Sync) return (_browser, _url, _title, _focused, _observedAtUtc);
    }
}
