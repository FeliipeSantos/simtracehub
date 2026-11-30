using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources;

/// <summary>
/// A game integration. The engine calls <see cref="TryConnect"/> every couple of seconds while idle, then
/// <see cref="Read"/> in a tight loop while connected. Implementations must be cheap and never block the game.
/// </summary>
public interface ITelemetrySource : IDisposable
{
    /// <summary>Simulator code sent to the platform.</summary>
    string Code { get; }

    /// <summary>Human-readable name shown in the agent UI.</summary>
    string DisplayName { get; }

    bool IsConnected { get; }

    /// <summary>Attaches to the game if it is running. Returns false quickly when it is not.</summary>
    bool TryConnect();

    /// <summary>Reads the latest state. Returns null when the game went away (the source disconnects itself).</summary>
    TelemetryFrame? Read();

    void Disconnect();
}

/// <summary>Helpers shared by the game readers.</summary>
internal static class SourceUtil
{
    public static bool IsProcessRunning(params string[] names)
    {
        foreach (var name in names)
        {
            var processes = System.Diagnostics.Process.GetProcessesByName(name);
            var found = processes.Length > 0;
            foreach (var p in processes) p.Dispose();
            if (found) return true;
        }
        return false;
    }

    public static int? SecondsToMs(float seconds) =>
        float.IsFinite(seconds) && seconds > 0 && seconds < 3600 ? (int)Math.Round(seconds * 1000) : null;

    public static int? SecondsToMs(double seconds) =>
        double.IsFinite(seconds) && seconds > 0 && seconds < 3600 ? (int)Math.Round(seconds * 1000) : null;

    public static float? Finite(float v) => float.IsFinite(v) ? v : null;

    public static float? Clamp01(float v) => float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : null;

    /// <summary>Tyre temperature, null when unset (0) or absurd.</summary>
    public static float? TyreTemp(float v) => float.IsFinite(v) && v > 0.5f && v < 500f ? v : null;

    /// <summary>Plausible air/track temperature in °C (zero or garbage when the game has not filled it yet).</summary>
    public static float? AmbientTemp(float? v) => v is { } t && float.IsFinite(t) && t > -40f && t < 90f && t != 0f ? MathF.Round(t, 1) : null;

    /// <summary>Converts cumulative split times (s1, s1+s2, ...) into individual sector times.</summary>
    public static int[] CumulativeToSectors(IReadOnlyList<int> cumulative)
    {
        var result = new int[cumulative.Count];
        var previous = 0;
        for (var i = 0; i < cumulative.Count; i++)
        {
            result[i] = cumulative[i] - previous;
            previous = cumulative[i];
        }
        return result;
    }

    /// <summary>Takes leading positive sector times (stops at the first unset one).</summary>
    public static int[]? KnownSectors(params int?[] times)
    {
        var list = new List<int>();
        foreach (var t in times)
        {
            if (t is null or <= 0) break;
            list.Add(t.Value);
        }
        return list.Count == 0 ? null : list.ToArray();
    }

    public static string? SessionType(string? normalized) => normalized;
}
