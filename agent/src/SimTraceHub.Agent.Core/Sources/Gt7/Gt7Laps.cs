namespace SimTraceHub.Agent.Core.Sources.Gt7;

/// <summary>
/// Decides when a lap time is published and whether the lap counted. GT7 has no "invalid lap" field; what it does report:
/// the surface under each wheel, and the best lap it accepted in the session.
/// </summary>
internal sealed class Gt7Laps(Action<string>? log)
{
    /// <summary>Time for the game to update its best lap after the line (1 s at 60 Hz).</summary>
    private const int SettlePackets = 60;
    /// <summary>All four wheels off the road for this many packets (50 ms) is leaving the track.</summary>
    private const int OffPackets = 3;
    private const float PavedCircuit = 0.7f;

    private int _raw = int.MinValue;
    private int _settle;
    private int _off, _longestOff, _paved, _known;
    private bool _endedOff;
    private int _sinceLine = int.MaxValue;
    private const int MaxPoints = 120_000;
    private List<Gt7Sectors.Point> _lap = [];
    private List<Gt7Sectors.Point> _ended = [];

    /// <summary>Last lap time, published once its verdict is settled.</summary>
    public int? LastLapMs { get; private set; }

    /// <summary>False when the game did not accept it, true when it did, null when nothing can be told.</summary>
    public bool? Valid { get; private set; }

    /// <summary>First two sectors of the last lap (the recorder completes the third), null when unknown.</summary>
    public int[]? SectorsMs { get; private set; }

    public void Reset(in Gt7Packet p)
    {
        _raw = p.LastLapMs;
        LastLapMs = Known(p.LastLapMs);
        Valid = null;
        SectorsMs = null;
        _settle = 0;
        _sinceLine = int.MaxValue;
        ClearLap();
    }

    public void Line()
    {
        _endedOff = LeftTrack;
        _sinceLine = 0;
        _ended = _lap;
        ClearLap();
    }

    public void Push(in Gt7Packet p, bool timeTrial, string? trackName)
    {
        if (p.LapClockMs >= 0 && _lap.Count < MaxPoints) _lap.Add(new Gt7Sectors.Point(p.X, p.Z, p.LapClockMs));
        if (_sinceLine < int.MaxValue) _sinceLine++;
        foreach (var s in (ReadOnlySpan<char>)[p.SurfaceFl, p.SurfaceFr, p.SurfaceRl, p.SurfaceRr])
        {
            if (s is 'T' or 'C') _paved++;
            if (s is 'T' or 'C' || IsLoose(s)) _known++;
        }
        _off = IsLoose(p.SurfaceFl) && IsLoose(p.SurfaceFr) && IsLoose(p.SurfaceRl) && IsLoose(p.SurfaceRr) ? _off + 1 : 0;
        _longestOff = Math.Max(_longestOff, _off);

        if (p.LastLapMs != _raw)
        {
            _raw = p.LastLapMs;
            if (Known(_raw) is null)
            {
                LastLapMs = null;
                return;
            }
            // The time may come just before the lap counter moves: then the lap being driven is the one that ended.
            if (_sinceLine > 2 * SettlePackets)
            {
                _endedOff = LeftTrack;
                _ended = _lap;
            }
            _settle = SettlePackets;
        }
        if (_settle == 0) return;
        if (p.BestLapMs != _raw && --_settle > 0) return;
        _settle = 0;

        Valid = _endedOff ? false
            : p.BestLapMs == _raw ? true
            : p.BestLapMs > 0 && p.BestLapMs < _raw ? null       // slower than the best: the game says nothing about it
            : timeTrial ? false                                 // faster than the best, yet not taken as the best
            : null;
        LastLapMs = _raw;
        SectorsMs = trackName is null ? null : Gt7Sectors.FirstTwo(trackName, _ended, _raw);
        log?.Invoke($"GT7 lap {_raw} ms: best={p.BestLapMs} laps={p.LapsInRace} offTrack={_endedOff} sectors={(SectorsMs is null ? "-" : string.Join('/', SectorsMs))} -> valid={Valid?.ToString() ?? "unknown"}");
    }

    private bool LeftTrack => _longestOff >= OffPackets && _known > 0 && _paved > _known * PavedCircuit;

    private void ClearLap()
    {
        _off = _longestOff = _paved = _known = 0;
        _lap = [];
    }

    /// <summary>Grass, dirt, sand and snow. Kerbs are concrete; run-off areas of tarmac cannot be told from the road.</summary>
    private static bool IsLoose(char s) => s is 'G' or 'D' or 'S' or 'W';

    private static int? Known(int ms) => ms is > 0 and < 3_600_000 ? ms : null;
}
