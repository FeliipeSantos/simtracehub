namespace SimTraceHub.Agent.Core.Recording;

/// <summary>
/// Tells the laps that measure pace from the others, from what the game reports (pits, flags), never from how slow they
/// are. Times are seconds driven: pauses do not count, as in the lap clock of the games.
/// </summary>
internal sealed class LapKinds
{
    public const string Pace = "pace", Out = "out", In = "in", Pit = "pit", Start = "start", Caution = "caution";

    /// <summary>Nothing is recorded while the game is paused: a longer hole is not driving time.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);
    /// <summary>How close to the line counts as being at it.</summary>
    private const double Edge = 1;

    private readonly List<(double From, double To)> _pit = [];
    private readonly List<(double From, double To)> _caution = [];
    private DateTimeOffset? _last;
    private bool _pitKnown;

    /// <summary>Seconds driven since the recording began.</summary>
    public double Driven { get; private set; }

    public void Push(DateTimeOffset now, bool? inPit, bool caution)
    {
        if (_last is { } last && now - last is var step && step > TimeSpan.Zero && step <= Pause) Driven += step.TotalSeconds;
        _last = now;
        _pitKnown |= inPit is not null;
        if (inPit == true) Extend(_pit);
        if (caution) Extend(_caution);
    }

    private void Extend(List<(double From, double To)> list)
    {
        if (list.Count > 0 && Driven - list[^1].To <= 0.5) list[^1] = (list[^1].From, Driven);
        else list.Add((Driven, Driven));
    }

    /// <param name="end">Driven time when the lap crossed the line.</param>
    /// <param name="lapTimeMs">Only the last <paramref name="lapTimeMs"/> belong to the lap: some games count the out lap and the first timed lap as one.</param>
    /// <param name="raceStart">First lap of a race.</param>
    public string? Of(double end, int? lapTimeMs, bool raceStart)
    {
        if (lapTimeMs is not > 0) return null;
        if (raceStart) return Start;
        var from = end - lapTimeMs.Value / 1000.0;
        if (Any(_pit, from, end))
        {
            var left = Any(_pit, from, from + Edge);
            var entered = Any(_pit, end - Edge, end);
            return left == entered ? Pit : left ? Out : In;
        }
        if (Any(_caution, from, end)) return Caution;
        // Not followed from its start, or a game that does not report the pits: not enough to call it a pace lap.
        return _pitKnown && from >= -Pause.TotalSeconds ? Pace : null;
    }

    private static bool Any(List<(double From, double To)> list, double from, double to) => list.Any(x => x.From <= to && x.To >= from);
}
