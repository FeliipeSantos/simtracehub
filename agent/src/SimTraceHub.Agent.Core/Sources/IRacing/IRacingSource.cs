using System.Text;
using System.Text.RegularExpressions;
using SimTraceHub.Agent.Core.Memory;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources.IRacing;

/// <summary>
/// iRacing via the iRacing SDK memory map ("Local\IRSDKMemMapFileName"). Variables are self-describing: the header
/// lists name/type/offset of each one, so they are looked up by name instead of fixed offsets.
/// </summary>
public sealed partial class IRacingSource(Func<string, IMemoryRegion?>? opener = null, Func<bool>? processCheck = null)
    : SharedMemorySource(opener, processCheck ?? (() => SourceUtil.IsProcessRunning("iRacingSim64DX11", "iRacingSim64")))
{
    // irsdk_header
    private const int HStatus = 4;
    private const int HSessionInfoUpdate = 12;
    private const int HSessionInfoLen = 16;
    private const int HSessionInfoOffset = 20;
    private const int HNumVars = 24;
    private const int HVarHeaderOffset = 28;
    private const int HNumBuf = 32;
    private const int HVarBuf = 48;     // irsdk_varBuf[4] { int tickCount; int bufOffset; int pad[2]; }
    private const int VarBufSize = 16;
    private const int VarHeaderSize = 144; // type, offset, count, countAsTime(+3 pad), name[32], desc[64], unit[32]
    private const int StatusConnected = 1;
    /// <summary>irsdk_Flags: yellow, yellowWaving, caution, cautionWaving.</summary>
    private const int YellowFlags = 0x8 | 0x100 | 0x4000 | 0x8000;

    private enum VarType { Char = 0, Bool = 1, Int = 2, BitField = 3, Float = 4, Double = 5 }

    private readonly record struct Var(VarType Type, int Offset);

    private readonly Dictionary<string, Var> _vars = new(StringComparer.Ordinal);
    private int _sessionInfoVersion = -1;
    private readonly LapVerdict _verdict = new();
    private int? _incidents;
    private string? _verdictKey;
    private string _track = "unknown";
    private string _car = "unknown";
    private readonly Dictionary<int, string> _sessionTypes = [];

    public override string Code => "iracing";
    public override string DisplayName => "iRacing";
    protected override IReadOnlyList<string> MappingNames => ["Local\\IRSDKMemMapFileName"];

    protected override bool IsCompatible() => (Region(0).ReadInt32(HStatus) & StatusConnected) != 0;

    protected override void OnConnected()
    {
        _vars.Clear();
        _sessionInfoVersion = -1;
        _verdict.Reset();
        _incidents = null;
    }

    /// <summary>A lap is clean when it adds no incident points (off track, loss of control, contact).</summary>
    private bool NewIncident(IMemoryRegion m, int buffer, int sessionNum)
    {
        if (Int(m, buffer, "PlayerCarMyIncidentCount") is not { } count) return false;
        var key = $"{_sessionInfoKey}:{sessionNum}";
        if (key != _verdictKey) (_verdictKey, _incidents) = (key, null);
        var more = count > _incidents;
        _incidents = count;
        return more;
    }

    protected override TelemetryFrame ReadFrame()
    {
        var m = Region(0);
        var connected = (m.ReadInt32(HStatus) & StatusConnected) != 0;
        if (_vars.Count == 0) LoadVarHeaders(m);
        RefreshSessionInfo(m);

        for (var attempt = 0; ; attempt++)
        {
            var (tick, buffer) = LatestBuffer(m);
            var frame = Build(m, buffer, tick, connected);
            var (tickAfter, _) = LatestBuffer(m);
            if (tickAfter == tick || attempt >= 3) return frame;
        }
    }

    private TelemetryFrame Build(IMemoryRegion m, int buffer, int tick, bool connected)
    {
        var sessionNum = Int(m, buffer, "SessionNum") ?? -1;
        var onTrack = Bool(m, buffer, "IsOnTrack") ?? false;
        var replay = Bool(m, buffer, "IsReplayPlaying") ?? false;
        var steerRad = Float(m, buffer, "SteeringWheelAngle");
        var lap = Math.Max(0, Int(m, buffer, "Lap") ?? 0);
        var counted = _vars.ContainsKey("PlayerCarMyIncidentCount");
        if (counted && onTrack && !replay) _verdict.Update(lap, NewIncident(m, buffer, sessionNum));

        return new TelemetryFrame
        {
            Simulator = Code,
            Track = _track,
            Car = _car,
            SessionType = _sessionTypes.GetValueOrDefault(sessionNum),
            SessionKey = $"{_sessionInfoKey}:{sessionNum}",
            IsDriving = connected && onTrack && !replay,
            SimTick = tick,
            Lap = lap,
            CurrentLapInvalid = counted ? _verdict.Invalid : null,
            LastLapValid = counted ? _verdict.LastValid : null,
            InPit = Bool(m, buffer, "OnPitRoad"),
            Caution = ((Int(m, buffer, "SessionFlags") ?? 0) & YellowFlags) != 0,
            LastLapTimeMs = Float(m, buffer, "LapLastLapTime") is { } last ? SourceUtil.SecondsToMs(last) : null,
            // irsdk_TrackWetness: 1 dry, 2 mostly dry, 3..7 lightly wet to extremely wet (0 = unknown).
            TrackCondition = Int(m, buffer, "TrackWetness") switch { 1 or 2 => "dry", >= 3 and <= 7 => "wet", _ => null },
            AirTempC = Float(m, buffer, "AirTemp"),
            TrackTempC = Float(m, buffer, "TrackTempCrew") ?? Float(m, buffer, "TrackTemp"),
            Distance = Float(m, buffer, "LapDist"),
            Speed = Float(m, buffer, "Speed") * 3.6f,
            Throttle = Float(m, buffer, "Throttle") is { } t ? SourceUtil.Clamp01(t) : null,
            Brake = Float(m, buffer, "Brake") is { } b ? SourceUtil.Clamp01(b) : null,
            Rpm = Float(m, buffer, "RPM"),
            Gear = Int(m, buffer, "Gear") is { } g ? (short)Math.Clamp(g, -1, 15) : null,
            // iRacing reports the steering wheel angle in radians (positive = left).
            Steering = steerRad is { } s ? -s * 180f / MathF.PI : null,
            Extra = new Channels()
                .G(Float(m, buffer, "LatAccel") / Channels.Gravity, Float(m, buffer, "LongAccel") / Channels.Gravity)
                .Yaw(Float(m, buffer, "YawRate"))
                .Abs(Bool(m, buffer, "BrakeABSactive") switch { true => 1, false => 0, null => null })
                .Fuel(Float(m, buffer, "FuelLevel"))
                .Values,
        };
    }

    private string _sessionInfoKey = "0";

    private static (int Tick, int Buffer) LatestBuffer(IMemoryRegion m)
    {
        var count = Math.Clamp(m.ReadInt32(HNumBuf), 1, 4);
        var bestTick = int.MinValue;
        var bestOffset = 0;
        for (var i = 0; i < count; i++)
        {
            var tick = m.ReadInt32(HVarBuf + i * VarBufSize);
            if (tick > bestTick)
            {
                bestTick = tick;
                bestOffset = m.ReadInt32(HVarBuf + i * VarBufSize + 4);
            }
        }
        return (bestTick, bestOffset);
    }

    private void LoadVarHeaders(IMemoryRegion m)
    {
        var count = m.ReadInt32(HNumVars);
        var offset = m.ReadInt32(HVarHeaderOffset);
        for (var i = 0; i < count && i < 4096; i++)
        {
            var at = offset + i * VarHeaderSize;
            var name = m.ReadUtf8(at + 16, 32);
            _vars[name] = new Var((VarType)m.ReadInt32(at), m.ReadInt32(at + 4));
        }
    }

    private float? Float(IMemoryRegion m, int buffer, string name)
    {
        if (!_vars.TryGetValue(name, out var v)) return null;
        var value = v.Type switch
        {
            VarType.Float => m.ReadSingle(buffer + v.Offset),
            VarType.Double => (float)m.ReadDouble(buffer + v.Offset),
            VarType.Int or VarType.BitField => m.ReadInt32(buffer + v.Offset),
            _ => float.NaN,
        };
        return float.IsFinite(value) ? value : null;
    }

    private int? Int(IMemoryRegion m, int buffer, string name) =>
        _vars.TryGetValue(name, out var v) && v.Type is VarType.Int or VarType.BitField ? m.ReadInt32(buffer + v.Offset) : null;

    private bool? Bool(IMemoryRegion m, int buffer, string name) =>
        _vars.TryGetValue(name, out var v) && v.Type == VarType.Bool ? m.ReadByte(buffer + v.Offset) != 0 : null;

    /// <summary>Parses the few fields needed from the session info YAML (only when the game updates it).</summary>
    private void RefreshSessionInfo(IMemoryRegion m)
    {
        var version = m.ReadInt32(HSessionInfoUpdate);
        if (version == _sessionInfoVersion) return;
        _sessionInfoVersion = version;

        var length = Math.Clamp(m.ReadInt32(HSessionInfoLen), 0, 1_048_576);
        var bytes = new byte[length];
        m.Read(m.ReadInt32(HSessionInfoOffset), bytes);
        var end = Array.IndexOf(bytes, (byte)0);
        var yaml = Encoding.Latin1.GetString(bytes, 0, end < 0 ? length : end);
        ApplySessionInfo(yaml);
    }

    internal void ApplySessionInfo(string yaml)
    {
        var track = TrackName().Match(yaml).Groups[1].Value;
        var config = TrackConfig().Match(yaml).Groups[1].Value;
        _track = Codes.Slug(string.IsNullOrWhiteSpace(config) ? track : $"{track} {config}");

        var carIdx = DriverCarIdx().Match(yaml) is { Success: true } idx ? idx.Groups[1].Value : null;
        if (carIdx is not null)
        {
            // Find the player's entry in DriverInfo.Drivers, then its CarPath before the next "- CarIdx:" entry.
            var entry = Regex.Match(yaml, @"^\s*-\s*CarIdx:\s*" + carIdx + @"\s*$", RegexOptions.Multiline);
            if (entry.Success)
            {
                var start = entry.Index + entry.Length;
                var next = Regex.Match(yaml[start..], @"^\s*-\s*CarIdx:", RegexOptions.Multiline);
                var body = next.Success ? yaml.Substring(start, next.Index) : yaml[start..];
                _car = Codes.Slug(CarPath().Match(body).Groups[1].Value);
            }
        }

        _sessionInfoKey = SessionId().Match(yaml) is { Success: true } s ? s.Groups[1].Value : "0";

        _sessionTypes.Clear();
        foreach (Match session in SessionBlock().Matches(yaml))
        {
            var type = session.Groups["type"].Value.Trim().ToLowerInvariant();
            _sessionTypes[int.Parse(session.Groups["num"].Value)] = type switch
            {
                "practice" or "open practice" or "lone practice" => "practice",
                "qualify" or "open qualify" or "lone qualify" => "qualifying",
                "race" => "race",
                "warmup" => "warmup",
                _ => Codes.Slug(type),
            };
        }
    }

    internal string Track => _track;
    internal string Car => _car;
    internal IReadOnlyDictionary<int, string> SessionTypes => _sessionTypes;

    [GeneratedRegex(@"^\s*TrackName:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex TrackName();

    [GeneratedRegex(@"^\s*TrackConfigName:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex TrackConfig();

    [GeneratedRegex(@"^\s*DriverCarIdx:\s*(\d+)\s*$", RegexOptions.Multiline)]
    private static partial Regex DriverCarIdx();

    [GeneratedRegex(@"^\s*CarPath:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex CarPath();

    [GeneratedRegex(@"^\s*SubSessionID:\s*(\d+)\s*$", RegexOptions.Multiline)]
    private static partial Regex SessionId();

    [GeneratedRegex(@"SessionNum:\s*(?<num>\d+)[\s\S]*?SessionType:\s*(?<type>[^\n]+)")]
    private static partial Regex SessionBlock();
}
