using System.Text;

namespace SimTraceHub.Agent.Core.Sources.Gt7;

/// <summary>
/// Recognises the GT7 circuit from a driven lap (the game does not report it). Reference lines from zetetos/gt-telemetry
/// (MIT, see agent/THIRD_PARTY.md), compacted by tools/build_gt7_circuits.py.
/// </summary>
public static class Gt7Circuits
{
    public const string ReverseSuffix = " (Reverse)";

    /// <summary>How far from the reference line counts as being on it: track width plus different driving lines.</summary>
    private const float OnLine = 20;
    /// <summary>Part of the lap that may be off the line (excursions, pit lane).</summary>
    private const float Tolerance = 0.06f;
    /// <summary>Steps longer than this are stretches missing from the reference.</summary>
    private const float Gap = 30;
    internal const float MaxClosing = 500;

    public sealed class Circuit
    {
        public required string Name { get; init; }
        public required float[] Points { get; init; } // x0, z0, x1, z1, …
        public required float Missing { get; init; }  // fraction of the length without reference points
        public required float MinX { get; init; }
        public required float MaxX { get; init; }
        public required float MinZ { get; init; }
        public required float MaxZ { get; init; }
    }

    private static readonly Lazy<IReadOnlyList<Circuit>> Loaded = new(Load);

    public static IReadOnlyList<Circuit> All => Loaded.Value;

    private static IReadOnlyList<Circuit> Load()
    {
        using var stream = typeof(Gt7Circuits).Assembly.GetManifestResourceStream("gt7-circuits")!;
        using var r = new BinaryReader(stream);
        var list = new List<Circuit>();
        for (var n = r.ReadInt32(); n > 0; n--)
        {
            var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
            var p = new float[r.ReadUInt16() * 2];
            for (var i = 0; i < p.Length; i++) p[i] = r.ReadInt16() / 2f;
            list.Add(Build(name, p));
        }
        return list;
    }

    private static Circuit Build(string name, float[] p)
    {
        float total = 0, missing = 0, minX = p[0], maxX = p[0], minZ = p[1], maxZ = p[1];
        var n = p.Length / 2;
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            var step = MathF.Sqrt(Sq(p[j * 2] - p[i * 2]) + Sq(p[j * 2 + 1] - p[i * 2 + 1]));
            total += step;
            if (step > Gap) missing += step;
            minX = MathF.Min(minX, p[i * 2]);
            maxX = MathF.Max(maxX, p[i * 2]);
            minZ = MathF.Min(minZ, p[i * 2 + 1]);
            maxZ = MathF.Max(maxZ, p[i * 2 + 1]);
        }
        return new Circuit { Name = name, Points = p, Missing = missing / total, MinX = minX, MaxX = maxX, MinZ = minZ, MaxZ = maxZ };
    }

    private sealed record Candidate(Circuit Circuit, float[] Distances, float Mean);

    /// <param name="lap">x, z of one lap in driving order, about 10 m apart.</param>
    /// <returns>Name of the circuit and layout, or null when no reference matches clearly.</returns>
    public static string? Identify(IReadOnlyList<float> lap)
    {
        if (lap.Count < 60) return null;
        var driven = lap as float[] ?? [.. lap];
        if (Best(driven) is { } forward) return forward;

        // Reverse layouts use the same road the other way round.
        var reversed = new float[driven.Length];
        for (int i = 0, n = driven.Length / 2; i < n; i++)
            (reversed[i * 2], reversed[i * 2 + 1]) = (driven[(n - 1 - i) * 2], driven[(n - 1 - i) * 2 + 1]);
        return Best(reversed) is { } backward ? backward + ReverseSuffix : null;
    }

    private static string? Best(float[] driven)
    {
        var lap = Build("", driven);
        var candidates = All.Select(c => Match(c, driven, lap)).OfType<Candidate>().OrderBy(c => c.Mean).ToList();
        if (candidates.Count == 0) return null;

        // Layouts that only differ in a chicane: decided where they differ, and only when the answer is clear there.
        var best = candidates[0];
        foreach (var other in candidates.Skip(1))
        {
            var (votes, a, b) = Compare(best, other);
            if (votes < 3) return null;
            if (b < a) (best, a, b) = (other, b, a);
            if (a > 12 || a > b * 0.5f) return null;
        }
        return best.Circuit.Name;
    }

    /// <summary>Mean distance of the lap to each circuit, counting only the points where they disagree.</summary>
    private static (int Votes, float A, float B) Compare(Candidate a, Candidate b)
    {
        float da = 0, db = 0;
        var n = 0;
        for (var i = 0; i < a.Distances.Length; i++)
        {
            if (MathF.Abs(a.Distances[i] - b.Distances[i]) < 10) continue;
            da += a.Distances[i];
            db += b.Distances[i];
            n++;
        }
        return n == 0 ? (0, 0, 0) : (n, da / n, db / n);
    }

    private static Candidate? Match(Circuit c, float[] driven, Circuit lap)
    {
        const float margin = 150; // run-off areas and pit lanes outside the reference
        if (MathF.Abs(c.MinX - lap.MinX) > margin || MathF.Abs(c.MaxX - lap.MaxX) > margin
            || MathF.Abs(c.MinZ - lap.MinZ) > margin || MathF.Abs(c.MaxZ - lap.MaxZ) > margin) return null;

        var n = driven.Length / 2;
        var distances = new float[n];
        var on = 0;
        var against = 0;
        float sum = 0;
        for (var i = 0; i < n; i++)
        {
            var next = Math.Min(i + 1, n - 1);
            var prev = Math.Max(i - 1, 0);
            var (d, dot) = Nearest(c.Points, driven[i * 2], driven[i * 2 + 1],
                driven[next * 2] - driven[prev * 2], driven[next * 2 + 1] - driven[prev * 2 + 1]);
            distances[i] = d;
            sum += MathF.Min(d, 100);
            if (d > OnLine) continue;
            on++;
            if (dot < 0) against++;
        }
        if (on < n * (1 - Tolerance - c.Missing) || against > on * 0.1f) return null;

        // The whole circuit was driven, not just part of it.
        var m = c.Points.Length / 2;
        var covered = 0;
        for (var i = 0; i < m; i++)
            if (Nearest(driven, c.Points[i * 2], c.Points[i * 2 + 1], 0, 0).Distance <= OnLine) covered++;
        return covered >= m * (1 - Tolerance) ? new Candidate(c, distances, sum / n) : null;
    }

    /// <summary>Distance to the closed polyline and the direction of its nearest segment relative to (dx, dz).</summary>
    private static (float Distance, float Dot) Nearest(float[] p, float x, float z, float dx, float dz)
    {
        var n = p.Length / 2;
        float best = float.MaxValue, dot = 0;
        for (var i = 0; i < n; i++)
        {
            var j = i + 1 == n ? 0 : i + 1;
            float ax = p[i * 2], az = p[i * 2 + 1], sx = p[j * 2] - ax, sz = p[j * 2 + 1] - az;
            var length = sx * sx + sz * sz;
            if (j == 0 && length > MaxClosing * MaxClosing) continue; // not a loop
            var t = length <= 0 ? 0 : Math.Clamp(((x - ax) * sx + (z - az) * sz) / length, 0, 1);
            var d = Sq(ax + t * sx - x) + Sq(az + t * sz - z);
            if (d >= best) continue;
            best = d;
            dot = sx * dx + sz * dz;
        }
        return (MathF.Sqrt(best), dot);
    }

    private static float Sq(float v) => v * v;
}
