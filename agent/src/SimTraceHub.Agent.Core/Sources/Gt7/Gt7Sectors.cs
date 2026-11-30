using System.Collections.Concurrent;

namespace SimTraceHub.Agent.Core.Sources.Gt7;

/// <summary>
/// Sector times of a GT7 lap. The game does not report sectors: the circuit is divided in three parts of equal length
/// along the reference line, and the times are the game's own lap clock when the car crosses each division.
/// They are not the sectors shown by the game.
/// </summary>
internal static class Gt7Sectors
{
    public readonly record struct Point(float X, float Z, int ClockMs);

    /// <summary>A division of the lap: position and driving direction (unit vector).</summary>
    private readonly record struct Gate(float X, float Z, float Dx, float Dz);

    /// <summary>How far to the side of the reference line a division reaches.</summary>
    private const float HalfWidth = 60;

    private static readonly ConcurrentDictionary<string, Gate[]> Cache = new();

    /// <returns>Times of the first two sectors, or null when the lap does not cross both divisions in order.</returns>
    public static int[]? FirstTwo(string trackName, IReadOnlyList<Point> lap, int lapMs)
    {
        var gates = Cache.GetOrAdd(trackName, Build);
        if (gates.Length != 2) return null;
        var from = 1;
        var previous = 0;
        var times = new int[2];
        for (var g = 0; g < 2; g++)
        {
            if (Cross(gates[g], lap, ref from) is not { } clock || clock <= previous || clock >= lapMs) return null;
            times[g] = clock - previous;
            previous = clock;
        }
        return times;
    }

    private static int? Cross(Gate gate, IReadOnlyList<Point> lap, ref int from)
    {
        for (var i = from; i < lap.Count; i++)
        {
            Point a = lap[i - 1], b = lap[i];
            float before = Along(gate, a), after = Along(gate, b);
            if (before >= 0 || after < 0 || after - before > HalfWidth || b.ClockMs < a.ClockMs || a.ClockMs < 0) continue;
            if (MathF.Abs((b.Z - gate.Z) * gate.Dx - (b.X - gate.X) * gate.Dz) > HalfWidth) continue;
            from = i + 1;
            return (int)MathF.Round(a.ClockMs + (b.ClockMs - a.ClockMs) * (-before / (after - before)));
        }
        return null;
    }

    private static float Along(Gate g, Point p) => (p.X - g.X) * g.Dx + (p.Z - g.Z) * g.Dz;

    private static Gate[] Build(string trackName)
    {
        var reverse = trackName.EndsWith(Gt7Circuits.ReverseSuffix, StringComparison.Ordinal);
        var name = reverse ? trackName[..^Gt7Circuits.ReverseSuffix.Length] : trackName;
        if (Gt7Circuits.All.FirstOrDefault(c => c.Name == name)?.Points is not { } p) return [];

        var n = p.Length / 2;
        var steps = new float[n]; // the last one closes the loop
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            steps[i] = MathF.Sqrt(MathF.Pow(p[j * 2] - p[i * 2], 2) + MathF.Pow(p[j * 2 + 1] - p[i * 2 + 1], 2));
        }
        if (steps[n - 1] > Gt7Circuits.MaxClosing) steps[n - 1] = 0; // not a loop
        var total = steps.Sum();

        Gate At(float distance)
        {
            var i = 0;
            while (i < n - 1 && distance > steps[i]) distance -= steps[i++];
            var j = (i + 1) % n;
            float dx = (p[j * 2] - p[i * 2]) / steps[i], dz = (p[j * 2 + 1] - p[i * 2 + 1]) / steps[i];
            var sign = reverse ? -1 : 1;
            return new Gate(p[i * 2] + dx * distance, p[i * 2 + 1] + dz * distance, dx * sign, dz * sign);
        }

        return reverse ? [At(total * 2 / 3), At(total / 3)] : [At(total / 3), At(total * 2 / 3)];
    }
}
