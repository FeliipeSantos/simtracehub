using SimTraceHub.Agent.Core.Memory;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources.R3E;

/// <summary>
/// Byte offsets in the "$R3E" shared memory (r3e.h, version 3.x, <c>#pragma pack(push, 1)</c>, so no padding).
/// Computed from the official header in github.com/sector3studios/r3e-api (public domain).
/// </summary>
internal static class R3EOffsets
{
    public const string MappingName = "$R3E";
    public const int SupportedMajor = 3;

    public const int VersionMajor = 0;
    public const int GamePaused = 20;
    public const int GameInMenus = 24;
    public const int GameInReplay = 28;
    public const int PlayerSimulationTicks = 44;   // r3e_playerdata starts at 40: user_id (4), game_simulation_ticks (4)
    public const int PlayerPosition = 56;          // r3e_vec3_f64
    public const int TrackName = 600;              // u8char[64]
    public const int LayoutName = 664;             // u8char[64]
    public const int LayoutLength = 736;
    public const int SessionType = 780;
    public const int InPitLane = 848;              // -1 = N/A
    public const int FlagYellow = 932;             // r3e_flags.yellow, -1 = no data
    public const int CompletedLaps = 1028;
    public const int CurrentLapValid = 1032;
    public const int LapDistance = 1040;
    public const int LapTimePreviousSelf = 1084;
    public const int SectorTimePreviousSelf = 1088; // float[3]
    public const int LapTimeCurrentSelf = 1100;
    public const int SectorTimeCurrentSelf = 1104;  // float[3]
    public const int PrevLapValid = 1180;
    public const int VehicleModelId = 1268;         // vehicle_info (1196) + model_id (72)
    public const int LocalAngularVelocity = 272;    // r3e_vec3_f64
    public const int LocalAcceleration = 1440;      // r3e_vec3_f32: +X left, +Y up, +Z back (m/s²)
    public const int FuelLeft = 1456;               // litres
    public const int Aids = 1536;                   // r3e_aid_settings: abs, tc… (5 = active now, -1 = N/A)
    public const int TireRps = 1632;                // rad/s
    public const int TirePressure = 1712;           // kPa
    public const int BrakeTemp = 1856;              // r3e_brake_temp[4] (16 bytes each): current_temp first
    public const int BrakeTempSize = 16;
    public const int CarSpeed = 1392;               // m/s
    public const int EngineRps = 1396;              // rad/s
    public const int Gear = 1408;                   // -2 N/A, -1 R, 0 N
    public const int Throttle = 1500;
    public const int Brake = 1508;
    public const int SteerInputRaw = 1524;          // -1..1
    public const int SteerWheelRangeDegrees = 1532;
    public const int TireTemp = 1744;               // r3e_tire_temp[4] (24 bytes each): current_temp[3] = left/center/right
    public const int TireTempSize = 24;
    public const int MinimumSize = 2012;
}

/// <summary>RaceRoom Racing Experience.</summary>
public sealed class R3ESource(Func<string, IMemoryRegion?>? opener = null, Func<bool>? processCheck = null)
    : SharedMemorySource(opener, processCheck ?? (() => SourceUtil.IsProcessRunning("RRRE64", "RRRE")))
{
    private static readonly string?[] SessionTypes = ["practice", "qualifying", "race", "warmup"];
    private bool? _cumulativeSectors;

    public override string Code => "r3e";
    public override string DisplayName => "RaceRoom Racing Experience";
    protected override IReadOnlyList<string> MappingNames => [R3EOffsets.MappingName];

    protected override bool IsCompatible() =>
        Region(0).Length >= R3EOffsets.MinimumSize && Region(0).ReadInt32(R3EOffsets.VersionMajor) == R3EOffsets.SupportedMajor;

    protected override TelemetryFrame ReadFrame()
    {
        var m = Region(0);

        var session = m.ReadInt32(R3EOffsets.SessionType);
        var completed = m.ReadInt32(R3EOffsets.CompletedLaps);
        var gear = m.ReadInt32(R3EOffsets.Gear);
        var range = m.ReadInt32(R3EOffsets.SteerWheelRangeDegrees);
        var steer = m.ReadSingle(R3EOffsets.SteerInputRaw);
        var lastLap = SourceUtil.SecondsToMs(m.ReadSingle(R3EOffsets.LapTimePreviousSelf));
        var previousSplits = ReadSplits(m, R3EOffsets.SectorTimePreviousSelf);
        var prevValid = m.ReadInt32(R3EOffsets.PrevLapValid);
        var currentValid = m.ReadInt32(R3EOffsets.CurrentLapValid);

        // Sector arrays are split times from the lap start (cumulative). Confirmed at runtime: the last split of the
        // previous lap must equal its lap time; otherwise they are treated as individual sector times.
        if (lastLap is not null && previousSplits.Length == 3)
            _cumulativeSectors = Math.Abs(previousSplits[2] - lastLap.Value) <= 5;
        var cumulative = _cumulativeSectors ?? true;

        var track = m.ReadUtf8(R3EOffsets.TrackName, 64);
        var layout = m.ReadUtf8(R3EOffsets.LayoutName, 64);

        return new TelemetryFrame
        {
            Simulator = Code,
            Track = Codes.Slug($"{track} {layout}"),
            // The shared memory only exposes numeric car ids; names come from RaceRoom's public data file.
            Car = $"model-{m.ReadInt32(R3EOffsets.VehicleModelId)}",
            SessionType = session >= 0 && session < SessionTypes.Length ? SessionTypes[session] : null,
            IsDriving = m.ReadInt32(R3EOffsets.GamePaused) == 0 && m.ReadInt32(R3EOffsets.GameInMenus) == 0
                        && m.ReadInt32(R3EOffsets.GameInReplay) == 0 && completed >= 0,
            SimTick = m.ReadInt32(R3EOffsets.PlayerSimulationTicks),
            Lap = Math.Max(0, completed) + 1,
            LastLapTimeMs = lastLap,
            LastLapValid = prevValid switch { 0 => false, 1 => true, _ => null },
            CurrentLapInvalid = currentValid switch { 0 => true, 1 => false, _ => null },
            InPit = m.ReadInt32(R3EOffsets.InPitLane) switch { 0 => false, 1 => true, _ => null },
            Caution = m.ReadInt32(R3EOffsets.FlagYellow) == 1,
            CurrentLapSectorsMs = ToSectors(ReadSplits(m, R3EOffsets.SectorTimeCurrentSelf), cumulative),
            LastLapSectorsMs = previousSplits.Length == 3 ? ToSectors(previousSplits, cumulative) : null,
            Distance = SourceUtil.Finite(m.ReadSingle(R3EOffsets.LapDistance)),
            Speed = m.ReadSingle(R3EOffsets.CarSpeed) * 3.6f,
            Throttle = SourceUtil.Clamp01(m.ReadSingle(R3EOffsets.Throttle)),
            Brake = SourceUtil.Clamp01(m.ReadSingle(R3EOffsets.Brake)),
            Rpm = m.ReadSingle(R3EOffsets.EngineRps) * 60f / (2f * MathF.PI),
            Gear = gear < -1 ? null : (short)Math.Min(gear, 15),
            Steering = range > 0 && float.IsFinite(steer) ? steer * range / 2f : null,
            PosX = (float)m.ReadDouble(R3EOffsets.PlayerPosition),
            PosY = (float)m.ReadDouble(R3EOffsets.PlayerPosition + 8),
            PosZ = (float)m.ReadDouble(R3EOffsets.PlayerPosition + 16),
            TyreTempFl = TyreCenter(m, 0),
            TyreTempFr = TyreCenter(m, 1),
            TyreTempRl = TyreCenter(m, 2),
            TyreTempRr = TyreCenter(m, 3),
            Extra = new Channels()
                .G(-m.ReadSingle(R3EOffsets.LocalAcceleration) / Channels.Gravity, -m.ReadSingle(R3EOffsets.LocalAcceleration + 8) / Channels.Gravity)
                .Yaw(m.ReadDouble(R3EOffsets.LocalAngularVelocity + 8))
                .Abs(Aid(m, 0))
                .Tc(Aid(m, 1))
                .Fuel(m.ReadSingle(R3EOffsets.FuelLeft))
                .WheelSpeed(i => m.ReadSingle(R3EOffsets.TireRps + 4 * i))
                .BrakeTemp(i => m.ReadSingle(R3EOffsets.BrakeTemp + R3EOffsets.BrakeTempSize * i))
                // tire_wear is left out: the header does not say whether 1 is new or worn.
                .TyrePressure(i => m.ReadSingle(R3EOffsets.TirePressure + 4 * i) * Channels.PsiPerKpa)
                .Values,
        };
    }

    private static double? Aid(IMemoryRegion m, int index) => m.ReadInt32(R3EOffsets.Aids + 4 * index) switch { < 0 => null, 5 => 1, _ => 0 };

    private static float? TyreCenter(IMemoryRegion m, int tyre) =>
        SourceUtil.TyreTemp(m.ReadSingle(R3EOffsets.TireTemp + tyre * R3EOffsets.TireTempSize + 4));

    /// <summary>Reads up to 3 split times (seconds, -1 = unset) as leading positive milliseconds.</summary>
    private static int[] ReadSplits(IMemoryRegion m, int offset)
    {
        var list = new List<int>(3);
        for (var i = 0; i < 3; i++)
        {
            var ms = SourceUtil.SecondsToMs(m.ReadSingle(offset + i * 4));
            if (ms is null) break;
            list.Add(ms.Value);
        }
        return list.ToArray();
    }

    private static int[]? ToSectors(int[] splits, bool cumulative) =>
        splits.Length == 0 ? null : cumulative ? SourceUtil.CumulativeToSectors(splits) : splits;
}
