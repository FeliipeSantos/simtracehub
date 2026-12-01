using SimTraceHub.Agent.Core.Memory;
using SimTraceHub.Agent.Core.Model;
using O = SimTraceHub.Agent.Core.Sources.Kunos.KunosOffsets;

namespace SimTraceHub.Agent.Core.Sources.Kunos;

public enum KunosGame
{
    /// <summary>Assetto Corsa Competizione.</summary>
    Acc,
    /// <summary>Assetto Corsa (original).</summary>
    Ac,
}

/// <summary>
/// Assetto Corsa and Assetto Corsa Competizione. Both use the same mapping names, so the running process decides
/// which layout applies (their graphics pages diverge after normalizedCarPosition).
/// </summary>
public sealed class KunosSource : SharedMemorySource
{
    private static readonly string?[] SessionTypes =
        ["practice", "qualifying", "race", "hotlap", "time-attack", "drift", "drag", "hotstint", "superpole"];

    private readonly KunosGame _game;
    // Raw values of "lastSectorTime" captured at each sector change of the lap in progress.
    private readonly List<int> _splits = [];
    // Splits of the lap that just finished, waiting for the game to publish its lap time.
    private List<int>? _finishedLapSplits;
    private int _finishedLapBaseline;
    private int _framesSinceLapEnd;
    private int _previousLastLapRaw = -1;
    private int _lastSectorIndex = -1;
    private int _lastCompletedLaps = -1;
    private int[]? _lastLapSectors;
    /// <summary>AC only (ACC reports the lap validity): a lap is spoiled by having the four tyres off the track.</summary>
    private readonly LapVerdict _verdict = new();
    private int _outTick;
    private int _outReads;
    private int _lapClock;

    public KunosSource(KunosGame game, Func<string, IMemoryRegion?>? opener = null, Func<bool>? processCheck = null)
        : base(opener, processCheck ?? DefaultProcessCheck(game))
    {
        _game = game;
    }

    private static Func<bool> DefaultProcessCheck(KunosGame game) => game == KunosGame.Acc
        ? () => SourceUtil.IsProcessRunning("AC2-Win64-Shipping")
        : () => SourceUtil.IsProcessRunning("acs", "acs_x86");

    public override string Code => _game == KunosGame.Acc ? "acc" : "ac";
    public override string DisplayName => _game == KunosGame.Acc ? "Assetto Corsa Competizione" : "Assetto Corsa";
    protected override IReadOnlyList<string> MappingNames => [O.Physics, O.Graphics, O.Static];

    private IMemoryRegion Physics => Region(0);
    private IMemoryRegion Graphics => Region(1);
    private IMemoryRegion Static => Region(2);

    protected override void OnConnected()
    {
        ResetLapState();
        _verdict.Reset();
        _outReads = 0;
    }

    private void UpdateVerdict(int completedLaps, bool driving)
    {
        // The lap clock going back without a new lap is a restart of the same lap.
        var clock = Graphics.ReadInt32(O.GICurrentTime);
        if (clock < _lapClock && completedLaps == _verdict.Lap) _verdict.Reset();
        _lapClock = clock;
        _verdict.Update(completedLaps, LeftTrack(driving));
    }

    /// <summary>Two different physics updates in a row with the four tyres out, while driving.</summary>
    private bool LeftTrack(bool driving)
    {
        var tick = Physics.ReadInt32(O.PPacketId);
        if (!driving || Physics.ReadInt32(O.PTyresOut) < 4) _outReads = 0;
        else if (tick != _outTick) _outReads++;
        _outTick = tick;
        return _outReads >= 2;
    }

    protected override TelemetryFrame ReadFrame()
    {
        var status = Graphics.ReadInt32(O.GStatus);
        var session = Graphics.ReadInt32(O.GSession);
        var completedLaps = Graphics.ReadInt32(O.GCompletedLaps);
        var lastLapRaw = Graphics.ReadInt32(O.GILastTime);
        TrackSectors(completedLaps, lastLapRaw);
        if (_game == KunosGame.Ac) UpdateVerdict(completedLaps, status == O.StatusLive);

        var trackName = Static.ReadUtf16(O.STrack, 33);
        var layout = _game == KunosGame.Ac ? Static.ReadUtf16(O.STrackConfiguration, 33) : string.Empty;
        var trackLength = Static.ReadSingle(O.STrackLength);
        var normalized = Graphics.ReadSingle(O.GNormalizedPosition);

        var (x, y, z) = PlayerCoordinates();
        var lastLapMs = Graphics.ReadInt32(O.GILastTime);
        var gear = Physics.ReadInt32(O.PGear);

        return new TelemetryFrame
        {
            Simulator = Code,
            Track = Codes.Slug(string.IsNullOrEmpty(layout) ? trackName : $"{trackName} {layout}"),
            Car = Codes.Slug(Static.ReadUtf16(O.SCarModel, 33)),
            SessionType = session >= 0 && session < SessionTypes.Length ? SessionTypes[session] : null,
            IsDriving = status == O.StatusLive,
            SimTick = Physics.ReadInt32(O.PPacketId),
            Lap = Math.Max(0, completedLaps) + 1,
            LastLapTimeMs = lastLapMs is > 0 and < 3_600_000 ? lastLapMs : null,
            CurrentLapInvalid = _game == KunosGame.Acc ? Graphics.ReadInt32(O.AccIsValidLap) == 0 : _verdict.Invalid,
            InPit = Graphics.ReadInt32(O.GIsInPit) == 1 || Graphics.ReadInt32(_game == KunosGame.Acc ? O.AccIsInPitLane : O.AcIsInPitLane) == 1,
            // AC_FLAG_TYPE: 2 yellow.
            Caution = Graphics.ReadInt32(_game == KunosGame.Acc ? O.AccFlag : O.AcFlag) == 2,
            LastLapValid = _game == KunosGame.Acc ? null : _verdict.LastValid,
            // Sector times are only known for certain once the lap time is published (see TrackSectors).
            CurrentLapSectorsMs = null,
            LastLapSectorsMs = _lastLapSectors,
            TrackCondition = _game == KunosGame.Acc ? AccTrackCondition(Graphics.ReadInt32(O.AccTrackGripStatus), Graphics.ReadInt32(O.AccRainIntensity)) : null,
            AirTempC = Physics.ReadSingle(O.PAirTemp),
            TrackTempC = Physics.ReadSingle(O.PRoadTemp),
            TyreCompound = NullIfEmpty(Graphics.ReadUtf16(O.GTyreCompound, 33)),
            // ACC does not always fill the track length (it can hold garbage close to zero).
            Distance = trackLength is > 100 and < 100_000 && float.IsFinite(normalized) ? normalized * trackLength : null,
            Speed = SourceUtil.Finite(Physics.ReadSingle(O.PSpeedKmh)),
            Throttle = SourceUtil.Clamp01(Physics.ReadSingle(O.PGas)),
            Brake = SourceUtil.Clamp01(Physics.ReadSingle(O.PBrake)),
            Rpm = Physics.ReadInt32(O.PRpm),
            // Kunos gears: 0 = reverse, 1 = neutral, 2 = first.
            Gear = (short)Math.Clamp(gear - 1, -1, 15),
            PosX = x,
            PosY = y,
            PosZ = z,
            TyreTempFl = SourceUtil.TyreTemp(Physics.ReadSingle(O.PTyreCoreTemp)),
            TyreTempFr = SourceUtil.TyreTemp(Physics.ReadSingle(O.PTyreCoreTemp + 4)),
            TyreTempRl = SourceUtil.TyreTemp(Physics.ReadSingle(O.PTyreCoreTemp + 8)),
            TyreTempRr = SourceUtil.TyreTemp(Physics.ReadSingle(O.PTyreCoreTemp + 12)),
            Extra = Extra().Values,
        };
    }

    private Channels Extra()
    {
        var p = Physics;
        var c = new Channels().Add("steerInput", p.ReadSingle(O.PSteerAngle), 4, -2, 2).Add("tyresOut", p.ReadInt32(O.PTyresOut), 0, 0, 4)
            .G(p.ReadSingle(O.PAccG), p.ReadSingle(O.PAccG + 8))
            .Yaw(p.ReadSingle(O.PLocalAngularVelocity + 4))
            .Abs(p.ReadSingle(O.PAbs))
            .Tc(p.ReadSingle(O.PTc))
            .Fuel(p.ReadSingle(O.PFuel))
            .WheelSpeed(i => p.ReadSingle(O.PWheelSpeed + 4 * i))
            .BrakeTemp(i => p.ReadSingle(O.PBrakeTemp + 4 * i))
            .TyrePressure(i => p.ReadSingle(O.PPressure + 4 * i));
        // 100 is a new tyre. ACC does not fill it.
        return _game == KunosGame.Ac ? c.TyreWear(i => 100 - p.ReadSingle(O.PTyreWear + 4 * i)) : c;
    }

    /// <summary>Damp, wet or flooded track, or rain from light upwards, counts as wet. Out-of-range values: unknown.</summary>
    internal static string? AccTrackCondition(int gripStatus, int rainIntensity)
    {
        if (gripStatus is < 0 or > 6 || rainIntensity is < 0 or > 5) return null;
        return gripStatus >= 4 || rainIntensity >= 2 ? "wet" : "dry";
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private (float? X, float? Y, float? Z) PlayerCoordinates()
    {
        long offset;
        if (_game == KunosGame.Ac)
        {
            offset = O.AcCarCoordinates;
        }
        else
        {
            var player = Graphics.ReadInt32(O.AccPlayerCarId);
            var active = Math.Clamp(Graphics.ReadInt32(O.AccActiveCars), 0, 60);
            var index = -1;
            for (var i = 0; i < active; i++)
            {
                if (Graphics.ReadInt32(O.AccCarId + i * 4) == player)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0) return (null, null, null);
            offset = O.AccCarCoordinates + index * 12;
        }
        return (SourceUtil.Finite(Graphics.ReadSingle(offset)), SourceUtil.Finite(Graphics.ReadSingle(offset + 4)),
            SourceUtil.Finite(Graphics.ReadSingle(offset + 8)));
    }

    /// <summary>
    /// Kunos publishes only "lastSectorTime" at each sector change. Real ACC data shows it is the split time from the
    /// start of the lap (cumulative), but this is decided per lap once the lap time is known: cumulative splits must be
    /// increasing and below the lap time, individual sector times must sum to less than it. Anything else (e.g. joining
    /// mid-lap, pit exit, a reset) produces no sector times rather than wrong ones.
    /// </summary>
    private void TrackSectors(int completedLaps, int lastLapRaw)
    {
        var sectorIndex = Graphics.ReadInt32(O.GCurrentSectorIndex);
        var lastSectorTime = Graphics.ReadInt32(O.GLastSectorTime);

        if (_lastCompletedLaps >= 0 && completedLaps > _lastCompletedLaps)
        {
            _finishedLapSplits = [.. _splits];
            // Lap time shown before the line was crossed: the new one is any different value.
            _finishedLapBaseline = _previousLastLapRaw;
            _framesSinceLapEnd = 0;
            _splits.Clear();
            _lastLapSectors = null;
        }
        else if (completedLaps < _lastCompletedLaps)
        {
            ResetLapState();
        }
        else if (_lastSectorIndex >= 0 && sectorIndex == _lastSectorIndex + 1 && lastSectorTime > 0)
        {
            _splits.Add(lastSectorTime);
        }

        // The game publishes the lap time a moment after the lap counter changes.
        // (Fallback after ~5 s at 60 Hz for the unlikely case of an identical lap time.)
        if (_finishedLapSplits is not null && lastLapRaw is > 0 and < 3_600_000 &&
            (lastLapRaw != _finishedLapBaseline || ++_framesSinceLapEnd > 300))
        {
            _lastLapSectors = ResolveSectors(_finishedLapSplits, lastLapRaw, SectorCount());
            _finishedLapSplits = null;
        }

        _lastSectorIndex = sectorIndex;
        _lastCompletedLaps = completedLaps;
        _previousLastLapRaw = lastLapRaw;
    }

    private int SectorCount()
    {
        var count = Static.ReadInt32(O.SSectorCount);
        // Every ACC track has three sectors; the static page is not always filled.
        return count is >= 2 and <= 10 || _game == KunosGame.Ac ? count : 3;
    }

    /// <summary>
    /// Turns the values seen during a lap into individual sector times, or null when they are inconsistent. The first timed
    /// lap also carries the splits of the out lap (the game counts both as one lap): only the last ones belong to it.
    /// </summary>
    internal static int[]? ResolveSectors(IReadOnlyList<int> splits, int lapTimeMs, int sectorCount)
    {
        if (sectorCount < 2 || splits.Count < sectorCount - 1 || splits.Any(v => v <= 0)) return null;
        var withOutLap = splits.Count > sectorCount - 1;
        splits = [.. splits.TakeLast(sectorCount - 1)];

        var increasing = splits.Zip(splits.Skip(1)).All(p => p.Second > p.First);
        if (increasing && splits[^1] < lapTimeMs)
            return [.. SourceUtil.CumulativeToSectors(splits), lapTimeMs - splits[^1]];

        if (withOutLap) return null;
        var sum = splits.Sum();
        if (sum < lapTimeMs) return [.. splits, lapTimeMs - sum];

        return null;
    }

    private void ResetLapState()
    {
        _splits.Clear();
        _finishedLapSplits = null;
        _lastSectorIndex = -1;
        _lastCompletedLaps = -1;
        _lastLapSectors = null;
    }
}
