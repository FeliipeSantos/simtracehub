using System.Buffers.Binary;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources.F1;

/// <summary>
/// Decoder for the EA SPORTS F1 25 UDP telemetry ("F1 25 Telemetry Output Structures", packed, little-endian).
/// The 2024 UDP format (selectable in F1 25) uses the same layouts for the packets read here. The 2026 format (2026
/// Season Pack) has 24 cars and other sizes per car: the fields read here keep their place, except the team.
/// Keeps the latest state of the player's car and produces a frame on each car-telemetry packet.
/// </summary>
public sealed class F1Parser
{
    public const int HeaderSize = 29;
    public const int MotionCarSize = 60;
    public const int LapDataSize = 57;
    public const int TelemetryCarSize = 60;
    public const int ParticipantSize = 57;
    public const int CarStatusSize = 55;

    public const byte PacketMotion = 0;
    public const byte PacketSession = 1;
    public const byte PacketLapData = 2;
    public const byte PacketParticipants = 4;
    public const byte PacketCarTelemetry = 6;
    public const byte PacketCarStatus = 7;
    public const byte PacketCarDamage = 10;
    public const byte PacketMotionEx = 13;

    /// <summary>What changes between the formats for the packets read here.</summary>
    public sealed record Layout(int Cars, int Motion, int Participant, int Telemetry, int Status, bool WideIds);

    public static readonly Layout Format2025 = new(22, MotionCarSize, ParticipantSize, TelemetryCarSize, CarStatusSize, false);
    /// <summary>16-bit ids, 16-bit g-forces, 8-bit engine temperature and one more ERS value.</summary>
    public static readonly Layout Format2026 = new(24, 54, 60, 59, 59, true);

    private static Layout? LayoutOf(ushort format) => format switch
    {
        2024 or 2025 => Format2025,
        2026 => Format2026,
        _ => null,
    };

    // Session
    private ulong _sessionUid;
    private int _trackId = -1;
    private int _sessionType;
    private int _formula = -1;
    private int _teamId = -1;
    /// <summary>0 clear, 1 light cloud, 2 overcast, 3 light rain, 4 heavy rain, 5 storm.</summary>
    private int _weather = -1;
    /// <summary>Visual tyre compound of the player (16 soft, 17 medium, 18 hard, 7 inter, 8 wet).</summary>
    private int _visualCompound = -1;
    private sbyte? _trackTemp;
    private sbyte? _airTemp;

    // Lap data (player)
    private int _lap;
    private int _lastLapMs;
    private bool _lapInvalid;
    private int _sector1Ms;
    private int _sector2Ms;
    private float? _lapDistance;
    /// <summary>0 none, 1 pitting, 2 in the pit area.</summary>
    private int? _pitStatus;
    /// <summary>FIA flag shown to the player: 3 yellow.</summary>
    private int _flag;
    /// <summary>0 none, 1 full, 2 virtual, 3 formation lap.</summary>
    private int _safetyCar;

    // Motion (player)
    private float? _x, _y, _z;

    private float? _gLat, _gLong, _yaw, _fuelKg;
    // RL, RR, FL, FR, as in the packets.
    private float[]? _wear, _wheelSpeed;
    private Layout? _layout;

    private long _tick;

    public DateTimeOffset LastPacketAt { get; private set; } = DateTimeOffset.MinValue;
    public ushort? LastFormat { get; private set; }

    /// <summary>Feeds one UDP datagram. Returns a frame when a car-telemetry packet for the player arrives.</summary>
    public TelemetryFrame? Accept(ReadOnlySpan<byte> packet, DateTimeOffset receivedAt)
    {
        if (packet.Length < HeaderSize) return null;
        var format = BinaryPrimitives.ReadUInt16LittleEndian(packet);
        if (LayoutOf(format) is not { } layout) return null;

        LastFormat = format;
        _layout = layout;
        LastPacketAt = receivedAt;

        var packetId = packet[6];
        var sessionUid = BinaryPrimitives.ReadUInt64LittleEndian(packet[7..]);
        var playerIndex = packet[27];
        if (playerIndex >= layout.Cars) return null;

        if (sessionUid != _sessionUid)
        {
            _sessionUid = sessionUid;
            ResetLapState();
        }

        var body = packet[HeaderSize..];
        switch (packetId)
        {
            case PacketSession when body.Length >= 9:
                _weather = body[0];
                _trackTemp = unchecked((sbyte)body[1]);
                _airTemp = unchecked((sbyte)body[2]);
                _sessionType = body[6];
                _trackId = unchecked((sbyte)body[7]);
                _formula = body[8];
                _safetyCar = body.Length > 124 ? body[124] : 0;
                return null;

            case PacketLapData when body.Length >= (playerIndex + 1) * LapDataSize:
                ReadLapData(body.Slice(playerIndex * LapDataSize, LapDataSize));
                return null;

            case PacketMotion when body.Length >= (playerIndex + 1) * layout.Motion:
                var motion = body.Slice(playerIndex * layout.Motion, layout.Motion);
                _x = BinaryPrimitives.ReadSingleLittleEndian(motion);
                _y = BinaryPrimitives.ReadSingleLittleEndian(motion[4..]);
                _z = BinaryPrimitives.ReadSingleLittleEndian(motion[8..]);
                // 2026: thousandths of g.
                _gLat = layout.WideIds ? BinaryPrimitives.ReadInt16LittleEndian(motion[36..]) / 1000f : BinaryPrimitives.ReadSingleLittleEndian(motion[36..]);
                _gLong = layout.WideIds ? BinaryPrimitives.ReadInt16LittleEndian(motion[38..]) / 1000f : BinaryPrimitives.ReadSingleLittleEndian(motion[40..]);
                return null;

            case PacketParticipants when body.Length >= 1 + (playerIndex + 1) * layout.Participant:
                var participant = body.Slice(1 + playerIndex * layout.Participant, layout.Participant);
                _teamId = layout.WideIds ? BinaryPrimitives.ReadUInt16LittleEndian(participant[5..]) : participant[3];
                return null;

            case PacketCarStatus when body.Length >= (playerIndex + 1) * layout.Status:
                _visualCompound = body[playerIndex * layout.Status + 26];
                _fuelKg = BinaryPrimitives.ReadSingleLittleEndian(body[(playerIndex * layout.Status + 5)..]);
                _flag = unchecked((sbyte)body[playerIndex * layout.Status + 28]);
                return null;

            case PacketCarTelemetry when body.Length >= (playerIndex + 1) * layout.Telemetry:
                return BuildFrame(body.Slice(playerIndex * layout.Telemetry, layout.Telemetry));

            // The size per car differs between 2024 and later; the wear comes first in all of them.
            case PacketCarDamage when body.Length >= layout.Cars * 16 && body.Length % layout.Cars == 0:
                _wear = Four(body[(playerIndex * (body.Length / layout.Cars))..]);
                return null;

            // Player only: suspension (3 × 4 floats), wheel speed, …, angular velocity.
            case PacketMotionEx when body.Length >= 156:
                _wheelSpeed = Four(body[48..]);
                _yaw = BinaryPrimitives.ReadSingleLittleEndian(body[148..]);
                return null;

            default:
                return null;
        }
    }

    private static float[] Four(ReadOnlySpan<byte> d) =>
    [
        BinaryPrimitives.ReadSingleLittleEndian(d), BinaryPrimitives.ReadSingleLittleEndian(d[4..]),
        BinaryPrimitives.ReadSingleLittleEndian(d[8..]), BinaryPrimitives.ReadSingleLittleEndian(d[12..]),
    ];

    /// <summary>FL, FR, RL, RR → position in the packets (RL, RR, FL, FR).</summary>
    private static int At(int wheel) => (wheel + 2) % 4;

    private void ReadLapData(ReadOnlySpan<byte> d)
    {
        _lastLapMs = (int)BinaryPrimitives.ReadUInt32LittleEndian(d);
        _sector1Ms = BinaryPrimitives.ReadUInt16LittleEndian(d[8..]) + d[10] * 60_000;
        _sector2Ms = BinaryPrimitives.ReadUInt16LittleEndian(d[11..]) + d[13] * 60_000;
        var distance = BinaryPrimitives.ReadSingleLittleEndian(d[20..]);
        _lapDistance = float.IsFinite(distance) && distance >= 0 ? distance : null;
        _lap = d[33];
        _pitStatus = d[34];
        _lapInvalid = d[37] != 0;
    }

    private TelemetryFrame BuildFrame(ReadOnlySpan<byte> t)
    {
        _tick++;
        return new TelemetryFrame
        {
            Simulator = "f1-25",
            Track = _trackId >= 0 ? $"track-{_trackId}" : "unknown",
            Car = _teamId >= 0 ? $"team-{_teamId}" : _formula >= 0 ? $"formula-{_formula}" : "unknown",
            SessionType = _sessionType switch
            {
                >= 1 and <= 4 => "practice",
                >= 5 and <= 14 => "qualifying",
                >= 15 and <= 17 => "race",
                18 => "time-trial",
                _ => null,
            },
            SessionKey = _sessionUid.ToString("x16"),
            IsDriving = true,
            SimTick = _tick,
            Lap = _lap,
            LastLapTimeMs = _lastLapMs is > 0 and < 3_600_000 ? _lastLapMs : null,
            CurrentLapInvalid = _lapInvalid,
            InPit = _pitStatus is { } pit ? pit != 0 : null,
            Caution = _flag == 3 || _safetyCar is 1 or 2,
            CurrentLapSectorsMs = _sector1Ms > 0 ? _sector2Ms > 0 ? [_sector1Ms, _sector2Ms] : [_sector1Ms] : null,
            AirTempC = _airTemp,
            TrackTempC = _trackTemp,
            TrackCondition = _weather switch { >= 0 and <= 2 => "dry", >= 3 and <= 5 => "wet", _ => null },
            TyreCompound = _visualCompound switch
            {
                16 => "soft",
                17 => "medium",
                18 => "hard",
                7 => "intermediate",
                8 => "wet",
                _ => null,
            },
            Distance = _lapDistance,
            Speed = BinaryPrimitives.ReadUInt16LittleEndian(t),
            Throttle = SourceUtil.Clamp01(BinaryPrimitives.ReadSingleLittleEndian(t[2..])),
            Brake = SourceUtil.Clamp01(BinaryPrimitives.ReadSingleLittleEndian(t[10..])),
            Gear = unchecked((sbyte)t[15]),
            Rpm = BinaryPrimitives.ReadUInt16LittleEndian(t[16..]),
            PosX = _x,
            PosY = _y,
            PosZ = _z,
            // Surface temperatures (°C). F1 wheel arrays are ordered RL, RR, FL, FR.
            TyreTempRl = t[30] > 0 ? t[30] : null,
            TyreTempRr = t[31] > 0 ? t[31] : null,
            TyreTempFl = t[32] > 0 ? t[32] : null,
            TyreTempFr = t[33] > 0 ? t[33] : null,
            Extra = Extra(t),
        };
    }

    private Dictionary<string, double> Extra(ReadOnlySpan<byte> t)
    {
        var brakes = new float[4];
        var pressures = new float[4];
        // 2026: the engine temperature before the pressures is one byte shorter.
        var pressureAt = _layout!.WideIds ? 39 : 40;
        for (var i = 0; i < 4; i++)
        {
            brakes[i] = BinaryPrimitives.ReadUInt16LittleEndian(t[(22 + 2 * At(i))..]);
            pressures[i] = BinaryPrimitives.ReadSingleLittleEndian(t[(pressureAt + 4 * At(i))..]);
        }
        // Normalised -1 (full left) .. 1 (full right); the game does not publish the lock in degrees.
        var c = new Channels().Add("steerInput", BinaryPrimitives.ReadSingleLittleEndian(t[6..]), 4, -2, 2).Add("drs", t[18], 0, 0, 1)
            .G(_gLat, _gLong)
            .Yaw(_yaw)
            .Add("fuelKg", _fuelKg, 2, 0, 1000)
            .BrakeTemp(i => brakes[i])
            .TyrePressure(i => pressures[i]);
        if (_wheelSpeed is { } wheels) c.WheelSpeed(i => wheels[At(i)]);
        if (_wear is { } wear) c.TyreWear(i => wear[At(i)]);
        return c.Values;
    }

    private void ResetLapState()
    {
        (_gLat, _gLong, _yaw, _fuelKg, _wear, _wheelSpeed) = (null, null, null, null, null, null);
        _lap = 0;
        _lastLapMs = 0;
        _lapInvalid = false;
        _sector1Ms = 0;
        _sector2Ms = 0;
        _lapDistance = null;
        _pitStatus = null;
        _flag = 0;
        _safetyCar = 0;
        _teamId = -1;
    }
}
