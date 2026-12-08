namespace Biometric.ClientAgent.Models;

public static class BrowserActivityState
{
    private static readonly object Sync = new();

    private sealed record BrowserSnapshot(
        string Browser,
        string? Url,
        string? Title,
        bool Focused,
        DateTime ObservedAtUtc);

    private static readonly Dictionary<string, BrowserSnapshot> States =
        new(StringComparer.OrdinalIgnoreCase);

    public static void Update(
        string? browser,
        string? url,
        string? title,
        bool focused,
        DateTime observedAtUtc)
    {
        var key = NormalizeBrowser(browser);

        if (key == null)
            return;

        var now = DateTime.UtcNow;

        if (observedAtUtc == default ||
            observedAtUtc > now.AddSeconds(5))
        {
            return;
        }

        lock (Sync)
        {
            // Ignore delayed messages that would overwrite newer state.
            if (States.TryGetValue(key, out var existing) &&
                observedAtUtc < existing.ObservedAtUtc)
            {
                return;
            }

            States[key] = new BrowserSnapshot(
                key,
                focused ? url : null,
                focused ? title : null,
                focused,
                observedAtUtc);
        }
    }

    public static (
        string? Browser,
        string? Url,
        string? Title,
        bool Focused,
        DateTime ObservedAtUtc)
        GetSnapshot(string? browser)
    {
        var key = NormalizeBrowser(browser);

        if (key == null)
            return (null, null, null, false, default);

        lock (Sync)
        {
            if (!States.TryGetValue(key, out var state))
                return (null, null, null, false, default);

            return (
                state.Browser,
                state.Url,
                state.Title,
                state.Focused,
                state.ObservedAtUtc);
        }
    }

    private static string? NormalizeBrowser(string? browser)
    {
        return browser?.Trim().ToLowerInvariant() switch
        {
            "chrome" or "google chrome" => "chrome",
            "msedge" or "microsoft edge" => "msedge",
            _ => null
        };
    }
}