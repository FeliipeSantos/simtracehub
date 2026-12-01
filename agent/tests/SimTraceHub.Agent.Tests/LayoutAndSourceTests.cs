using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using SimTraceHub.Agent.Core.Memory;
using SimTraceHub.Agent.Core.Model;
using SimTraceHub.Agent.Core.Sources;
using SimTraceHub.Agent.Core.Sources.Ams2;
using SimTraceHub.Agent.Core.Sources.F1;
using SimTraceHub.Agent.Core.Sources.IRacing;
using SimTraceHub.Agent.Core.Sources.Kunos;
using SimTraceHub.Agent.Core.Sources.R3E;

namespace SimTraceHub.Agent.Tests;

/// <summary>Writes little-endian values into a byte buffer that stands in for a game's shared memory.</summary>
internal sealed class Buf(int size)
{
    public byte[] Data { get; } = new byte[size];
    public Buf I32(int o, int v) { BinaryPrimitives.WriteInt32LittleEndian(Data.AsSpan(o), v); return this; }
    public Buf U32(int o, uint v) { BinaryPrimitives.WriteUInt32LittleEndian(Data.AsSpan(o), v); return this; }
    public Buf F32(int o, float v) { BinaryPrimitives.WriteSingleLittleEndian(Data.AsSpan(o), v); return this; }
    public Buf F64(int o, double v) { BinaryPrimitives.WriteDoubleLittleEndian(Data.AsSpan(o), v); return this; }
    public Buf U8(int o, byte v) { Data[o] = v; return this; }
    public Buf Ascii(int o, string v) { Encoding.UTF8.GetBytes(v).CopyTo(Data, o); return this; }
    public Buf Wide(int o, string v) { Encoding.Unicode.GetBytes(v).CopyTo(Data, o); return this; }
    public ByteRegion Region() => new(Data);
}

public sealed class LayoutTests
{
    [Fact]
    public void Ams2_offsets_follow_the_C_header_alignment()
    {
        // 7 x uint/int before the participant array; ParticipantInfo = bool + char[64] (+3 pad) + float[3] + float + 3 uint + int.
        Assert.Equal(100, Marshal.SizeOf<Ams2ParticipantInfo>());
        Assert.Equal(28, Ams2Offsets.ParticipantInfo);
        Assert.Equal(68, Ams2Offsets.PWorldPosition);
        Assert.Equal(92, Ams2Offsets.PCurrentLap);
        Assert.Equal(28 + 64 * 100 + 8, Ams2Offsets.UnfilteredSteering);
        // mLapInvalidated (bool) is followed by floats aligned to 4 bytes.
        Assert.Equal(Ams2Offsets.LapInvalidated + 4, Ams2Offsets.LastLapTime - 4);
        Assert.True(Ams2Offsets.SequenceNumber > Ams2Offsets.TyreTemp);
    }

    [Fact]
    public void Acc_track_condition_comes_from_grip_and_rain()
    {
        Assert.Equal("dry", KunosSource.AccTrackCondition(2, 0));   // optimum, no rain
        Assert.Equal("dry", KunosSource.AccTrackCondition(3, 1));   // greasy, drizzle
        Assert.Equal("wet", KunosSource.AccTrackCondition(4, 0));   // damp
        Assert.Equal("wet", KunosSource.AccTrackCondition(1, 3));   // medium rain
        Assert.Null(KunosSource.AccTrackCondition(99, 0));          // unexpected value: unknown, not a guess
    }

    [Fact]
    public void Kunos_offsets_match_the_documented_pack4_layout()
    {
        Assert.Equal(152, KunosOffsets.PTyreCoreTemp);
        Assert.Equal(28, KunosOffsets.PSpeedKmh);
        Assert.Equal(132, KunosOffsets.GCompletedLaps);
        Assert.Equal(144, KunosOffsets.GILastTime);
        Assert.Equal(164, KunosOffsets.GCurrentSectorIndex);
        Assert.Equal(248, KunosOffsets.GNormalizedPosition);
        Assert.Equal(252, KunosOffsets.AcCarCoordinates);
        Assert.Equal(252, KunosOffsets.AccActiveCars);
        Assert.Equal(256, KunosOffsets.AccCarCoordinates);
        Assert.Equal(976, KunosOffsets.AccCarId);
        Assert.Equal(1216, KunosOffsets.AccPlayerCarId);
        Assert.Equal(68, KunosOffsets.SCarModel);
        Assert.Equal(134, KunosOffsets.STrack);
        // maxTurboBoost is one float: trackSPlineLength at 520, trackConfiguration right after.
        Assert.Equal(520, KunosOffsets.STrackLength);
        // After isValidLap: fuelEstimatedLaps, trackStatus[33] (padded to 68), 19 ints/floats, then grip and rain.
        Assert.Equal(KunosOffsets.AccIsValidLap + 148, KunosOffsets.AccTrackGripStatus);
        Assert.Equal(KunosOffsets.AccIsValidLap + 152, KunosOffsets.AccRainIntensity);
        Assert.Equal(176, KunosOffsets.GTyreCompound);
        Assert.Equal(288, KunosOffsets.PAirTemp);
        Assert.Equal(292, KunosOffsets.PRoadTemp);
        Assert.Equal(524, KunosOffsets.STrackConfiguration);
    }
}

public sealed class Ams2SourceTests
{
    private static Buf Memory()
    {
        var p = Ams2Offsets.ParticipantInfo;
        return new Buf(40_000)
            .U32(Ams2Offsets.Version, 14)
            .U32(Ams2Offsets.GameState, Ams2Offsets.GameIngamePlaying)
            .U32(Ams2Offsets.SessionState, 5)
            .I32(Ams2Offsets.ViewedParticipantIndex, 0)
            .Ascii(Ams2Offsets.TrackLocation, "Interlagos")
            .Ascii(Ams2Offsets.TrackVariation, "GP")
            .Ascii(Ams2Offsets.CarName, "Formula Vee Gen2")
            .U32(p + Ams2Offsets.PCurrentLap, 4)
            .F32(p + Ams2Offsets.PLapDistance, 1234.5f)
            .F32(p + Ams2Offsets.PWorldPosition, 10f)
            .F32(Ams2Offsets.Speed, 50f)
            .F32(Ams2Offsets.Throttle, 0.8f)
            .F32(Ams2Offsets.Brake, 0f)
            .I32(Ams2Offsets.Gear, 4)
            .F32(Ams2Offsets.Rpm, 6500f)
            .F32(Ams2Offsets.LastLapTime, 92.345f)
            .F32(Ams2Offsets.CurrentSector1Time, 30.1f)
            .F32(Ams2Offsets.CurrentSector1Time + 4, -1f)
            .U8(Ams2Offsets.LapInvalidated, 1)
            .F32(Ams2Offsets.TyreTemp, 85f)
            .U32(Ams2Offsets.SequenceNumber, 42);
    }

    [Fact]
    public void Reads_a_driving_frame()
    {
        var mem = Memory();
        using var source = new Ams2Source(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        var f = source.Read()!;

        Assert.Equal("ams2", f.Simulator);
        Assert.Equal("interlagos-gp", f.Track);
        Assert.Equal("formula-vee-gen2", f.Car);
        Assert.Equal("race", f.SessionType);
        Assert.True(f.IsDriving);
        Assert.Equal(4, f.Lap);
        Assert.Equal(180f, f.Speed!.Value, 1);
        Assert.Equal((short)4, f.Gear);
        Assert.Equal(92_345, f.LastLapTimeMs);
        Assert.True(f.CurrentLapInvalid);
        Assert.Equal([30_100], f.CurrentLapSectorsMs);
        Assert.Equal(1234.5f, f.Distance);
        Assert.Equal(85f, f.TyreTempFl);
        Assert.Equal(42, f.SimTick);
    }

    [Fact]
    public void Extra_channels()
    {
        // Offsets published by two independent readers of the same memory.
        Assert.Equal((6840, 6888, 6944, 6956, 7040, 7136, 7184, 7372), (Ams2Offsets.FuelLevel, Ams2Offsets.AntiLockActive, Ams2Offsets.AngularVelocity,
            Ams2Offsets.LocalAcceleration, Ams2Offsets.TyreRps, Ams2Offsets.TyreWear, Ams2Offsets.BrakeTemp, Ams2Offsets.AirPressure));
        var mem = Memory().F32(Ams2Offsets.LocalAcceleration, 9.80665f).F32(Ams2Offsets.LocalAcceleration + 8, 19.6133f).F32(Ams2Offsets.AngularVelocity + 4, 0.5f)
            .U8(Ams2Offsets.AntiLockActive, 1).F32(Ams2Offsets.FuelLevel, 0.5f).F32(Ams2Offsets.FuelCapacity, 100f);
        for (var i = 0; i < 4; i++)
            mem.F32(Ams2Offsets.TyreRps + 4 * i, -10f).F32(Ams2Offsets.BrakeTemp + 4 * i, 300 + i).F32(Ams2Offsets.AirPressure + 4 * i, 180f).F32(Ams2Offsets.TyreWear + 4 * i, 0.125f);
        using var source = new Ams2Source(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        var x = source.Read()!.Extra!;
        Assert.Equal((1.0, -2.0, 0.5, 1.0, 50.0), (x["gLat"], x["gLong"], x["yaw"], x["abs"], x["fuel"]));
        Assert.Equal((62.8, 303.0, 26.1, 12.5), (x["wheelFL"], x["brakeTempRR"], x["tyrePressFL"], x["tyreWearRL"]));
        Assert.True(x.Count <= 32);

        // Not filled by the game: not sent.
        mem.F32(Ams2Offsets.AirPressure + 4, 0);
        Assert.DoesNotContain(source.Read()!.Extra!.Keys, k => k.StartsWith("tyrePress"));
    }

    [Theory]
    [InlineData(0u, 1u, false, false)]
    [InlineData(1u, 6u, true, true)]
    [InlineData(4u, 7u, true, true)]
    public void Reads_pits_and_flags(uint pitMode, uint flag, bool inPit, bool caution)
    {
        var mem = Memory().U32(Ams2Offsets.PitMode, pitMode).U32(Ams2Offsets.HighestFlagColour, flag);
        using var source = new Ams2Source(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        var f = source.Read()!;
        Assert.Equal((inPit, caution), (f.InPit!.Value, f.Caution));
    }

    [Fact]
    public void Menus_are_not_driving_and_old_layouts_are_refused()
    {
        var mem = Memory().U32(Ams2Offsets.GameState, 1);
        using var source = new Ams2Source(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        Assert.False(source.Read()!.IsDriving);

        var old = Memory().U32(Ams2Offsets.Version, 6);
        using var oldSource = new Ams2Source(_ => old.Region(), () => true);
        Assert.False(oldSource.TryConnect());
    }

    [Fact]
    public void Disconnects_when_the_game_process_exits()
    {
        var alive = true;
        var mem = Memory();
        using var source = new Ams2Source(_ => mem.Region(), () => alive);
        Assert.True(source.TryConnect());
        alive = false;
        // Process is re-checked every 2 s; force by waiting is slow, so check TryConnect refuses instead.
        source.Disconnect();
        Assert.False(source.TryConnect());
    }
}

public sealed class KunosSourceTests
{
    private static (Buf Physics, Buf Graphics, Buf Static) Memory(int completedLaps = 2, int sector = 0, int lastSector = 0)
    {
        var physics = new Buf(800).I32(KunosOffsets.PPacketId, 7).F32(KunosOffsets.PGas, 1f).F32(KunosOffsets.PBrake, 0.2f)
            .I32(KunosOffsets.PGear, 4).I32(KunosOffsets.PRpm, 7000).F32(KunosOffsets.PSpeedKmh, 201f)
            .F32(KunosOffsets.PTyreCoreTemp, 82f).F32(KunosOffsets.PSteerAngle, -0.25f);
        var graphics = new Buf(2000).I32(KunosOffsets.GStatus, KunosOffsets.StatusLive).I32(KunosOffsets.GSession, 1)
            .I32(KunosOffsets.GCompletedLaps, completedLaps).I32(KunosOffsets.GILastTime, 104_500)
            .I32(KunosOffsets.GCurrentSectorIndex, sector).I32(KunosOffsets.GLastSectorTime, lastSector)
            .F32(KunosOffsets.GNormalizedPosition, 0.5f)
            .I32(KunosOffsets.AccActiveCars, 2).I32(KunosOffsets.AccCarId, 5).I32(KunosOffsets.AccCarId + 4, 9)
            .I32(KunosOffsets.AccPlayerCarId, 9).F32(KunosOffsets.AccCarCoordinates + 12, 111f)
            .I32(KunosOffsets.AccIsValidLap, 0);
        var stat = new Buf(1000).Wide(KunosOffsets.SCarModel, "porsche_992_gt3_r").Wide(KunosOffsets.STrack, "monza")
            .I32(KunosOffsets.SSectorCount, 3).F32(KunosOffsets.STrackLength, 5793f);
        return (physics, graphics, stat);
    }

    private static Func<string, IMemoryRegion?> Opener((Buf Physics, Buf Graphics, Buf Static) m) => name => name switch
    {
        KunosOffsets.Physics => m.Physics.Region(),
        KunosOffsets.Graphics => m.Graphics.Region(),
        KunosOffsets.Static => m.Static.Region(),
        _ => null,
    };

    [Fact]
    public void Reads_acc_frame_with_player_coordinates_and_validity()
    {
        var mem = Memory();
        using var source = new KunosSource(KunosGame.Acc, Opener(mem), () => true);
        Assert.True(source.TryConnect());
        var f = source.Read()!;

        Assert.Equal("acc", f.Simulator);
        Assert.Equal("monza", f.Track);
        Assert.Equal("porsche-992-gt3-r", f.Car);
        Assert.Equal("qualifying", f.SessionType);
        Assert.Equal(3, f.Lap);
        Assert.Equal((short)3, f.Gear);
        Assert.Equal(104_500, f.LastLapTimeMs);
        Assert.True(f.CurrentLapInvalid);
        Assert.Equal(2896.5f, f.Distance!.Value, 1);
        Assert.Equal(111f, f.PosX);
        Assert.Equal(-0.25, f.Extra!["steerInput"]);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)] // not filled
    public void Resolves_cumulative_sector_splits_once_the_lap_time_is_published(int sectorCount)
    {
        // Values observed in real ACC data: lastSectorTime is the split from the start of the lap.
        var mem = Memory(completedLaps: 2, sector: 0);
        mem.Static.I32(KunosOffsets.SSectorCount, sectorCount);
        mem.Graphics.I32(KunosOffsets.GILastTime, 95_000);
        using var source = new KunosSource(KunosGame.Acc, Opener(mem), () => true);
        source.TryConnect();
        source.Read();
        mem.Graphics.I32(KunosOffsets.GCurrentSectorIndex, 1).I32(KunosOffsets.GLastSectorTime, 31_200);
        Assert.Null(source.Read()!.CurrentLapSectorsMs);
        mem.Graphics.I32(KunosOffsets.GCurrentSectorIndex, 2).I32(KunosOffsets.GLastSectorTime, 70_100);
        source.Read();

        // Crosses the line; the lap time appears one frame later.
        mem.Graphics.I32(KunosOffsets.GCurrentSectorIndex, 0).I32(KunosOffsets.GCompletedLaps, 3);
        Assert.Null(source.Read()!.LastLapSectorsMs);
        mem.Graphics.I32(KunosOffsets.GILastTime, 90_500).I32(KunosOffsets.GLastSectorTime, 90_500);
        var f = source.Read()!;
        Assert.Equal(90_500, f.LastLapTimeMs);
        Assert.Equal([31_200, 38_900, 20_400], f.LastLapSectorsMs);
        Assert.Equal(4, f.Lap);
    }

    [Fact]
    public void First_timed_lap_after_the_pits_has_sectors()
    {
        // Values of a real ACC session: the out lap and the timed lap share the same lap counter.
        var mem = Memory(completedLaps: 0);
        mem.Graphics.I32(KunosOffsets.GILastTime, 0);
        using var source = new KunosSource(KunosGame.Acc, Opener(mem), () => true);
        source.TryConnect();
        source.Read();
        foreach (var (index, split) in new[] { (1, 59_281), (2, 103_386), (0, 103_386), (1, 32_650), (2, 79_545) })
        {
            mem.Graphics.I32(KunosOffsets.GCurrentSectorIndex, index).I32(KunosOffsets.GLastSectorTime, split);
            source.Read();
        }
        mem.Graphics.I32(KunosOffsets.GCurrentSectorIndex, 0).I32(KunosOffsets.GCompletedLaps, 1);
        source.Read();
        mem.Graphics.I32(KunosOffsets.GILastTime, 117_135);
        Assert.Equal([32_650, 46_895, 37_590], source.Read()!.LastLapSectorsMs);
    }

    [Theory]
    [InlineData(KunosGame.Acc)]
    [InlineData(KunosGame.Ac)]
    public void Extra_channels(KunosGame game)
    {
        Assert.Equal((12, 44, 88, 104, 120, 204, 252, 296, 348), (KunosOffsets.PFuel, KunosOffsets.PAccG, KunosOffsets.PPressure, KunosOffsets.PWheelSpeed,
            KunosOffsets.PTyreWear, KunosOffsets.PTc, KunosOffsets.PAbs, KunosOffsets.PLocalAngularVelocity, KunosOffsets.PBrakeTemp));
        var mem = Memory();
        mem.Physics.F32(12, 42.5f).F32(44, 1.25f).F32(52, -1.5f).F32(204, 0.3f).F32(252, 0.7f).F32(300, -0.4f);
        for (var i = 0; i < 4; i++) mem.Physics.F32(88 + 4 * i, 27 + i).F32(104 + 4 * i, 150 + i).F32(120 + 4 * i, 98).F32(348 + 4 * i, 400 + i);
        using var source = new KunosSource(game, Opener(mem), () => true);
        Assert.True(source.TryConnect());
        var x = source.Read()!.Extra!;
        Assert.Equal((1.25, -1.5, -0.4, 0.7, 0.3, 42.5), (x["gLat"], x["gLong"], x["yaw"], x["abs"], x["tc"], x["fuel"]));
        Assert.Equal((28.0, 152.0, 403.0), (x["tyrePressFR"], x["wheelRL"], x["brakeTempRR"]));
        Assert.Equal(game == KunosGame.Ac, x.ContainsKey("tyreWearFL"));
        if (game == KunosGame.Ac) Assert.Equal(2.0, x["tyreWearFL"]);
        Assert.True(x.Count <= 32);
    }

    [Theory]
    [InlineData(KunosGame.Acc)]
    [InlineData(KunosGame.Ac)]
    public void Reads_pits_and_flags(KunosGame game)
    {
        var (lane, flag) = game == KunosGame.Acc ? (KunosOffsets.AccIsInPitLane, KunosOffsets.AccFlag) : (KunosOffsets.AcIsInPitLane, KunosOffsets.AcFlag);
        var mem = Memory();
        mem.Graphics.I32(flag, 0);
        using var source = new KunosSource(game, Opener(mem), () => true);
        Assert.True(source.TryConnect());
        var f = source.Read()!;
        Assert.Equal((false, false), (f.InPit!.Value, f.Caution));
        mem.Graphics.I32(lane, 1).I32(flag, 2);
        f = source.Read()!;
        Assert.Equal((true, true), (f.InPit!.Value, f.Caution));
        mem.Graphics.I32(lane, 0).I32(flag, 0).I32(KunosOffsets.GIsInPit, 1);
        Assert.True(source.Read()!.InPit);
    }

    [Fact]
    public void Garbage_in_the_track_length_is_not_a_distance()
    {
        var mem = Memory();
        mem.Static.F32(KunosOffsets.STrackLength, 2.9e-39f); // seen in ACC
        using var source = new KunosSource(KunosGame.Acc, Opener(mem), () => true);
        source.TryConnect();
        Assert.Null(source.Read()!.Distance);
    }

    [Theory]
    [InlineData(new[] { 31_200, 70_100 }, 90_500, new[] { 31_200, 38_900, 20_400 })] // cumulative splits
    [InlineData(new[] { 38_900, 31_200 }, 90_500, new[] { 38_900, 31_200, 20_400 })] // individual (not increasing)
    [InlineData(new[] { 59_281, 103_386, 32_650, 79_545 }, 117_135, new[] { 32_650, 46_895, 37_590 })] // real: out lap + timed lap
    [InlineData(new[] { 103_386, 32_650, 30_000 }, 117_135, null)]                   // out lap, inconsistent timed lap
    [InlineData(new[] { 31_200 }, 90_500, null)]                                      // joined in the middle of the lap
    [InlineData(new[] { 70_000, 60_000 }, 90_000, null)]                              // inconsistent
    public void Sector_resolution_rules(int[] splits, int lapTime, int[]? expected) =>
        Assert.Equal(expected, KunosSource.ResolveSectors(splits, lapTime, 3));

    [Fact]
    public void Assetto_corsa_lap_with_the_four_tyres_out_is_not_clean()
    {
        var mem = Memory(completedLaps: 0);
        using var source = new KunosSource(KunosGame.Ac, Opener(mem), () => true);
        Assert.True(source.TryConnect());
        var tick = 100;
        TelemetryFrame At(int laps, int clock, int tyresOut, int reads = 1)
        {
            TelemetryFrame f = null!;
            mem.Graphics.I32(KunosOffsets.GCompletedLaps, laps).I32(KunosOffsets.GICurrentTime, clock);
            mem.Physics.I32(KunosOffsets.PTyresOut, tyresOut);
            for (var i = 0; i < reads; i++)
            {
                mem.Physics.I32(KunosOffsets.PPacketId, ++tick);
                f = source.Read()!;
            }
            return f;
        }

        At(0, 1000, 0);
        Assert.Null(At(1, 10, 0).LastLapValid);              // lap 1 was not watched from the line
        Assert.False(At(1, 5000, 3, 10).CurrentLapInvalid);  // one wheel on the road
        Assert.False(At(1, 5100, 4).CurrentLapInvalid);      // a single update
        Assert.True(At(2, 10, 0).LastLapValid);
        Assert.True(At(2, 5000, 4, 3).CurrentLapInvalid);
        Assert.True(At(2, 9000, 0).CurrentLapInvalid);       // kept until the line
        var next = At(3, 10, 0);
        Assert.Equal((false, false), (next.CurrentLapInvalid!.Value, next.LastLapValid!.Value));
        Assert.True(At(3, 5000, 4, 3).CurrentLapInvalid);
        Assert.False(At(3, 10, 0).CurrentLapInvalid);        // restarted the lap
    }

    [Fact]
    public void Assetto_corsa_uses_its_own_coordinates()
    {
        var mem = Memory();
        mem.Graphics.F32(KunosOffsets.AcCarCoordinates, 7f);
        using var source = new KunosSource(KunosGame.Ac, Opener(mem), () => true);
        source.TryConnect();
        var f = source.Read()!;
        Assert.Equal("ac", f.Simulator);
        Assert.False(f.CurrentLapInvalid);
        Assert.Equal(7f, f.PosX);
    }
}

public sealed class R3ESourceTests
{
    [Fact]
    public void Reads_frame_and_converts_cumulative_sectors()
    {
        var mem = new Buf(44_100)
            .I32(R3EOffsets.VersionMajor, 3)
            .Ascii(R3EOffsets.TrackName, "Spa-Francorchamps").Ascii(R3EOffsets.LayoutName, "Grand Prix")
            .I32(R3EOffsets.SessionType, 2).I32(R3EOffsets.CompletedLaps, 5).I32(R3EOffsets.CurrentLapValid, 1)
            .F32(R3EOffsets.LapTimePreviousSelf, 140.5f)
            .F32(R3EOffsets.SectorTimePreviousSelf, 40f).F32(R3EOffsets.SectorTimePreviousSelf + 4, 95f).F32(R3EOffsets.SectorTimePreviousSelf + 8, 140.5f)
            .F32(R3EOffsets.SectorTimeCurrentSelf, 41f).F32(R3EOffsets.SectorTimeCurrentSelf + 4, -1f)
            .I32(R3EOffsets.PrevLapValid, 1).I32(R3EOffsets.VehicleModelId, 1234)
            .F32(R3EOffsets.CarSpeed, 60f).F32(R3EOffsets.EngineRps, 700f).I32(R3EOffsets.Gear, 5)
            .F32(R3EOffsets.Throttle, 1f).F32(R3EOffsets.SteerInputRaw, 0.5f).I32(R3EOffsets.SteerWheelRangeDegrees, 540)
            .F64(R3EOffsets.PlayerPosition, 12.5).F32(R3EOffsets.TireTemp + 4, 90f).I32(R3EOffsets.PlayerSimulationTicks, 99);

        using var source = new R3ESource(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        var f = source.Read()!;

        Assert.Equal("spa-francorchamps-grand-prix", f.Track);
        Assert.Equal("model-1234", f.Car);
        Assert.Equal("race", f.SessionType);
        Assert.Equal(6, f.Lap);
        Assert.Equal(140_500, f.LastLapTimeMs);
        Assert.Equal([40_000, 55_000, 45_500], f.LastLapSectorsMs);
        Assert.Equal([41_000], f.CurrentLapSectorsMs);
        Assert.True(f.LastLapValid);
        Assert.False(f.CurrentLapInvalid);
        Assert.Equal(216f, f.Speed!.Value, 1);
        Assert.InRange(f.Rpm!.Value, 6684f, 6685f);
        Assert.Equal(135f, f.Steering);
        Assert.Equal(90f, f.TyreTempFl);
        Assert.Equal(12.5f, f.PosX);
        Assert.Equal((false, false), (f.InPit!.Value, f.Caution));
        mem.F32(1440, -9.80665f).F32(1448, 9.80665f).F64(280, 0.25).F32(1456, 33.3f).I32(1536, 5).I32(1540, -1);
        for (var i = 0; i < 4; i++) mem.F32(1632 + 4 * i, 120f).F32(1712 + 4 * i, 170f).F32(1856 + 16 * i, 250 + i);
        var x = source.Read()!.Extra!;
        Assert.Equal((1.0, -1.0, 0.25, 1.0, 33.3), (x["gLat"], x["gLong"], x["yaw"], x["abs"], x["fuel"]));
        Assert.Equal((120.0, 24.7, 252.0), (x["wheelFR"], x["tyrePressRR"], x["brakeTempRL"]));
        Assert.DoesNotContain("tc", x.Keys); // the car does not have it
        mem.I32(R3EOffsets.InPitLane, 1).I32(R3EOffsets.FlagYellow, 1);
        f = source.Read()!;
        Assert.Equal((true, true), (f.InPit!.Value, f.Caution));
        mem.I32(R3EOffsets.InPitLane, -1).I32(R3EOffsets.FlagYellow, -1);
        f = source.Read()!;
        Assert.Equal((null, false), (f.InPit, f.Caution));
    }
}

public sealed class IRacingSourceTests
{
    private const string Yaml = """
        ---
        WeekendInfo:
         TrackName: lagunaseca
         TrackConfigName: Full Course
         SubSessionID: 0
        SessionInfo:
         Sessions:
         - SessionNum: 0
           SessionLaps: unlimited
           SessionType: Practice
         - SessionNum: 1
           SessionType: Race
        DriverInfo:
         DriverCarIdx: 1
         Drivers:
         - CarIdx: 0
           UserName: Pace Car
           CarPath: safety pcporsche911cup
         - CarIdx: 1
           UserName: Test Driver
           CarPath: mx5 mx52016
        ...
        """;

    private static Buf Memory()
    {
        // Layout: header (112) | var headers @ 112 | session info @ 4000 | data buffer @ 8000.
        string[] names = ["Speed", "RPM", "Gear", "Throttle", "Brake", "SteeringWheelAngle", "Lap", "LapDist", "LapLastLapTime", "IsOnTrack", "IsReplayPlaying", "SessionNum", "PlayerCarMyIncidentCount", "OnPitRoad", "SessionFlags", "LatAccel", "LongAccel", "YawRate", "BrakeABSactive", "FuelLevel"];
        int[] types = [4, 4, 2, 4, 4, 4, 2, 4, 4, 1, 1, 2, 2, 1, 3, 4, 4, 4, 1, 4];
        var yaml = Encoding.Latin1.GetBytes(Yaml);
        var m = new Buf(16_000)
            .I32(0, 2).I32(4, 1).I32(8, 60).I32(12, 1).I32(16, yaml.Length).I32(20, 4000)
            .I32(24, names.Length).I32(28, 112).I32(32, 1).I32(36, 256)
            .I32(48, 500).I32(52, 8000);
        yaml.CopyTo(m.Data, 4000);
        for (var i = 0; i < names.Length; i++)
        {
            var at = 112 + i * 144;
            m.I32(at, types[i]).I32(at + 4, i * 8).I32(at + 8, 1).Ascii(at + 16, names[i]);
        }
        const int b = 8000;
        m.F32(b + 0, 40f).F32(b + 8, 7000f).I32(b + 16, 3).F32(b + 24, 0.9f).F32(b + 32, 0.1f).F32(b + 40, 0.5f)
            .I32(b + 48, 7).F32(b + 56, 1500f).F32(b + 64, 85.123f).U8(b + 72, 1).U8(b + 80, 0).I32(b + 88, 1);
        return m;
    }

    [Fact]
    public void Reads_variables_by_name_and_session_info()
    {
        var mem = Memory();
        using var source = new IRacingSource(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        var f = source.Read()!;

        Assert.Equal("iracing", f.Simulator);
        Assert.Equal("lagunaseca-full-course", f.Track);
        Assert.Equal("mx5-mx52016", f.Car);
        Assert.Equal("race", f.SessionType);
        Assert.True(f.IsDriving);
        Assert.Equal(7, f.Lap);
        Assert.Equal(144f, f.Speed!.Value, 1);
        Assert.Equal((short)3, f.Gear);
        Assert.Equal(85_123, f.LastLapTimeMs);
        Assert.Equal(-28.65f, f.Steering!.Value, 1);
        Assert.Equal(500, f.SimTick);
        Assert.Equal((false, false), (f.InPit!.Value, f.Caution));
        mem.F32(8000 + 120, 19.6133f).F32(8000 + 128, -9.80665f).F32(8000 + 136, 0.1f).U8(8000 + 144, 1).F32(8000 + 152, 21.5f);
        var x = source.Read()!.Extra!;
        Assert.Equal((2.0, -1.0, 0.1, 1.0, 21.5), (x["gLat"], x["gLong"], x["yaw"], x["abs"], x["fuel"]));
        mem.U8(8000 + 104, 1).I32(8000 + 112, 0x4000 | 0x10000000);
        f = source.Read()!;
        Assert.Equal((true, true), (f.InPit!.Value, f.Caution));
        mem.I32(8000 + 112, 0x4 | 0x10000000); // green
        Assert.False(source.Read()!.Caution);
    }

    [Fact]
    public void A_lap_with_incidents_is_not_clean()
    {
        var mem = Memory();
        using var source = new IRacingSource(_ => mem.Region(), () => true);
        Assert.True(source.TryConnect());
        TelemetryFrame At(int lap, int incidents) { mem.I32(8000 + 48, lap).I32(8000 + 96, incidents); return source.Read()!; }

        Assert.False(At(7, 4).CurrentLapInvalid); // points from before the agent started do not count
        Assert.Null(At(8, 4).LastLapValid);       // lap 7 was not watched from the line
        Assert.True(At(8, 5).CurrentLapInvalid);
        Assert.True(At(8, 5).CurrentLapInvalid);
        var next = At(9, 5);
        Assert.Equal((false, false), (next.CurrentLapInvalid!.Value, next.LastLapValid!.Value));
        Assert.True(At(10, 5).LastLapValid);
        // Another session: the counter starts over.
        mem.I32(8000 + 88, 0);
        Assert.False(At(0, 0).CurrentLapInvalid);
    }
}

public sealed class F1ParserTests
{
    private static byte[] Packet(byte id, int bodySize, ulong uid = 1, ushort format = 2025, byte player = 0)
    {
        var b = new byte[F1Parser.HeaderSize + bodySize];
        BinaryPrimitives.WriteUInt16LittleEndian(b, format);
        b[6] = id;
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(7), uid);
        b[27] = player;
        return b;
    }

    [Fact]
    public void Combines_session_lap_participant_and_telemetry_packets()
    {
        var parser = new F1Parser();
        var now = DateTimeOffset.UtcNow;

        var session = Packet(F1Parser.PacketSession, 724);
        session[F1Parser.HeaderSize + 6] = 15;
        session[F1Parser.HeaderSize + 7] = 10;
        Assert.Null(parser.Accept(session, now));

        var participants = Packet(F1Parser.PacketParticipants, 1 + 22 * 57, player: 1);
        participants[F1Parser.HeaderSize + 1 + 57 + 3] = 3;
        parser.Accept(participants, now);

        var lap = Packet(F1Parser.PacketLapData, 22 * 57 + 2, player: 1);
        var d = lap.AsSpan(F1Parser.HeaderSize + 57);
        BinaryPrimitives.WriteUInt32LittleEndian(d, 95_432);
        BinaryPrimitives.WriteUInt16LittleEndian(d[8..], 31_200);
        d[10] = 0;
        BinaryPrimitives.WriteSingleLittleEndian(d[20..], 812.5f);
        d[33] = 6;
        d[37] = 1;
        parser.Accept(lap, now);

        var tel = Packet(F1Parser.PacketCarTelemetry, 22 * 60 + 3, player: 1);
        var t = tel.AsSpan(F1Parser.HeaderSize + 60);
        BinaryPrimitives.WriteUInt16LittleEndian(t, 287);
        BinaryPrimitives.WriteSingleLittleEndian(t[2..], 1f);
        BinaryPrimitives.WriteSingleLittleEndian(t[10..], 0f);
        t[15] = 7;
        BinaryPrimitives.WriteUInt16LittleEndian(t[16..], 11_500);
        t[30] = 90; t[31] = 91; t[32] = 92; t[33] = 93;
        var f = parser.Accept(tel, now)!;

        Assert.Equal("f1-25", f.Simulator);
        Assert.Equal("track-10", f.Track);
        Assert.Equal("team-3", f.Car);
        Assert.Equal("race", f.SessionType);
        Assert.Equal(6, f.Lap);
        Assert.Equal(95_432, f.LastLapTimeMs);
        Assert.True(f.CurrentLapInvalid);
        Assert.Equal([31_200], f.CurrentLapSectorsMs);
        Assert.Equal(812.5f, f.Distance);
        Assert.Equal((false, false), (f.InPit!.Value, f.Caution));
        session[F1Parser.HeaderSize + 124] = 2; // virtual safety car
        parser.Accept(session, now);
        Assert.True(parser.Accept(tel, now)!.Caution);
        Assert.Equal(287f, f.Speed);
        Assert.Equal((short)7, f.Gear);
        Assert.Equal(92f, f.TyreTempFl);
        Assert.Equal(90f, f.TyreTempRl);
    }

    /// <summary>Sizes of the packets of the 2026 Season Pack specification.</summary>
    [Fact]
    public void Reads_the_2026_format_up_to_the_last_car()
    {
        var parser = new F1Parser();
        var now = DateTimeOffset.UtcNow;
        const byte last = 23;

        var session = Packet(F1Parser.PacketSession, 926 - 29, format: 2026, player: last);
        session[F1Parser.HeaderSize + 7] = 11;
        parser.Accept(session, now);

        var participants = Packet(F1Parser.PacketParticipants, 1470 - 29, format: 2026, player: last);
        BinaryPrimitives.WriteUInt16LittleEndian(participants.AsSpan(F1Parser.HeaderSize + 1 + last * 60 + 5), 300);
        parser.Accept(participants, now);

        var motion = Packet(F1Parser.PacketMotion, 1325 - 29, format: 2026, player: last);
        BinaryPrimitives.WriteSingleLittleEndian(motion.AsSpan(F1Parser.HeaderSize + last * 54 + 8), -42.5f);
        parser.Accept(motion, now);

        var status = Packet(F1Parser.PacketCarStatus, 1445 - 29, format: 2026, player: last);
        status[F1Parser.HeaderSize + last * 59 + 26] = 17;
        status[F1Parser.HeaderSize + last * 59 + 28] = 3;
        parser.Accept(status, now);

        var lap = Packet(F1Parser.PacketLapData, 1399 - 29, format: 2026, player: last);
        lap[F1Parser.HeaderSize + last * 57 + 33] = 4;
        lap[F1Parser.HeaderSize + last * 57 + 34] = 1;
        parser.Accept(lap, now);

        var tel = Packet(F1Parser.PacketCarTelemetry, 1448 - 29, format: 2026, player: last);
        var t = tel.AsSpan(F1Parser.HeaderSize + last * 59);
        BinaryPrimitives.WriteUInt16LittleEndian(t, 301);
        t[32] = 95;
        var f = parser.Accept(tel, now)!;

        Assert.Equal("f1-25", f.Simulator);
        Assert.Equal("track-11", f.Track);
        Assert.Equal("team-300", f.Car);
        Assert.Equal(-42.5f, f.PosZ);
        Assert.Equal("medium", f.TyreCompound);
        Assert.Equal((true, true), (f.InPit!.Value, f.Caution));
        Assert.Equal(4, f.Lap);
        Assert.Equal(301f, f.Speed);
        Assert.Equal(95f, f.TyreTempFl);
        // The first car of a 2025 packet is not read with the sizes of 2026.
        Assert.Null(new F1Parser().Accept(Packet(F1Parser.PacketCarTelemetry, 22 * 60 + 3, player: 22), now));
    }

    /// <summary>Packet sizes of the specifications; the last car of each format.</summary>
    [Theory]
    [InlineData(2025, 21, 1349, 1352, 1239, 1041, 60, 60, 55, 40)]
    [InlineData(2026, 23, 1325, 1448, 1445, 1133, 54, 59, 59, 39)]
    [InlineData(2024, 21, 1349, 1352, 1239, 953, 60, 60, 55, 40)]
    public void Extra_channels(int format, int car, int motionSize, int telemetrySize, int statusSize, int damageSize, int motionCar, int telCar, int statusCar, int pressureAt)
    {
        var parser = new F1Parser();
        var now = DateTimeOffset.UtcNow;
        const int H = F1Parser.HeaderSize;
        byte[] New(byte id, int size) => Packet(id, size - H, format: (ushort)format, player: (byte)car);

        var motion = New(F1Parser.PacketMotion, motionSize);
        var m = motion.AsSpan(H + car * motionCar);
        if (format == 2026) { BinaryPrimitives.WriteInt16LittleEndian(m[36..], 2500); BinaryPrimitives.WriteInt16LittleEndian(m[38..], -4250); }
        else { BinaryPrimitives.WriteSingleLittleEndian(m[36..], 2.5f); BinaryPrimitives.WriteSingleLittleEndian(m[40..], -4.25f); }
        parser.Accept(motion, now);
        var status = New(F1Parser.PacketCarStatus, statusSize);
        BinaryPrimitives.WriteSingleLittleEndian(status.AsSpan(H + car * statusCar + 5), 50.25f);
        parser.Accept(status, now);
        var damage = New(F1Parser.PacketCarDamage, damageSize);
        var damageCar = (damageSize - H) / (car + 1);
        for (var i = 0; i < 4; i++) BinaryPrimitives.WriteSingleLittleEndian(damage.AsSpan(H + car * damageCar + 4 * i), 10 + i);
        parser.Accept(damage, now);
        var ex = New(F1Parser.PacketMotionEx, 273);
        for (var i = 0; i < 4; i++) BinaryPrimitives.WriteSingleLittleEndian(ex.AsSpan(H + 48 + 4 * i), 60 + i);
        BinaryPrimitives.WriteSingleLittleEndian(ex.AsSpan(H + 148), 0.75f);
        parser.Accept(ex, now);
        var tel = New(F1Parser.PacketCarTelemetry, telemetrySize);
        var t = tel.AsSpan(H + car * telCar);
        for (var i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(t[(22 + 2 * i)..], (ushort)(500 + i));
            BinaryPrimitives.WriteSingleLittleEndian(t[(pressureAt + 4 * i)..], 22 + i);
        }
        var x = parser.Accept(tel, now)!.Extra!;
        Assert.Equal((2.5, -4.25, 0.75, 50.25), (x["gLat"], x["gLong"], x["yaw"], x["fuelKg"]));
        // The packets order the wheels RL, RR, FL, FR.
        Assert.Equal((502.0, 503.0, 500.0, 501.0), (x["brakeTempFL"], x["brakeTempFR"], x["brakeTempRL"], x["brakeTempRR"]));
        Assert.Equal((24.0, 12.0, 62.0, 61.0), (x["tyrePressFL"], x["tyreWearFL"], x["wheelFL"], x["wheelRR"]));
        Assert.True(x.Count <= 32);
    }

    [Fact]
    public void Pc_and_console_never_share_a_session()
    {
        var pc = System.Net.IPAddress.Loopback;
        var console = System.Net.IPAddress.Parse("192.168.77.200");
        var tel = Packet(F1Parser.PacketCarTelemetry, 22 * 60 + 3);
        var now = DateTimeOffset.UtcNow;

        using var both = new F1Source(console: console);
        Assert.True(both.Accept(console, [1, 2, 3], now.AddSeconds(-1), out _)); // not telemetry: does not take the turn
        Assert.True(both.Accept(pc, tel, now, out var frame));
        Assert.NotNull(frame);
        Assert.False(both.Accept(console, tel, now.AddSeconds(1), out frame));
        Assert.Null(frame);
        Assert.Contains("Gravando o PC", both.ConsoleStatus());
        Assert.True(both.Accept(pc, tel, now.AddSeconds(2), out _));
        Assert.True(both.Accept(console, tel, now.AddSeconds(6), out frame)); // the PC stopped: its turn
        Assert.NotNull(frame);
        Assert.False(both.Accept(pc, tel, now.AddSeconds(7), out _));

        using var onlyConsole = new F1Source(console: console, pc: false);
        Assert.False(onlyConsole.Accept(pc, tel, now, out _));
        Assert.True(onlyConsole.Accept(console, tel, now, out _));

        using var onlyPc = new F1Source();
        Assert.False(onlyPc.Accept(console, tel, now, out _));
        Assert.True(onlyPc.Accept(pc, tel, now, out _));
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("192.168.0.20", false, true)]
    [InlineData("192.168.0.20", true, false)]
    public void Splitting_the_f1_switch_keeps_what_was_in_use(string? ip, bool f1Off, bool consoleOn)
    {
        var s = new SimTraceHub.Agent.Core.Config.AgentSettings { F1ConsoleIp = ip, DisabledGames = f1Off ? ["f1-25"] : [] };
        s.SplitF1Console();
        Assert.Equal(consoleOn, !s.DisabledGames.Contains("f1-25-console"));
        Assert.Equal(f1Off, s.DisabledGames.Contains("f1-25"));

        s.DisabledGames = [];
        s.SplitF1Console(); // only once: the user's choice stays
        Assert.Empty(s.DisabledGames);
    }

    [Fact]
    public void Ignores_unknown_formats_and_short_packets()
    {
        var parser = new F1Parser();
        Assert.Null(parser.Accept(Packet(F1Parser.PacketCarTelemetry, 22 * 60 + 3, format: 2019), DateTimeOffset.UtcNow));
        Assert.Null(parser.Accept(new byte[10], DateTimeOffset.UtcNow));
        Assert.Null(parser.LastFormat);
    }

    [Fact]
    public void New_session_uid_resets_lap_state()
    {
        var parser = new F1Parser();
        var lap = Packet(F1Parser.PacketLapData, 22 * 57 + 2, uid: 1);
        lap[F1Parser.HeaderSize + 33] = 9;
        parser.Accept(lap, DateTimeOffset.UtcNow);
        var f = parser.Accept(Packet(F1Parser.PacketCarTelemetry, 22 * 60 + 3, uid: 2), DateTimeOffset.UtcNow)!;
        Assert.Equal(0, f.Lap);
        Assert.Equal(2UL.ToString("x16"), f.SessionKey);
    }
}

public sealed class LapVerdictTests
{
    [Fact]
    public void Restarts_and_partial_laps()
    {
        var v = new LapVerdict();
        v.Update(3, false);
        v.Update(4, false);
        Assert.Null(v.LastValid);   // joined in the middle of lap 3
        v.Update(5, false);
        Assert.True(v.LastValid);
        v.Update(5, true);
        v.Update(5, false);
        Assert.True(v.Invalid);     // kept until the line
        v.Update(6, false);
        Assert.Equal((false, false), (v.Invalid, v.LastValid!.Value));
        v.Update(6, true);
        v.Update(0, false);         // restart
        Assert.Equal((false, null), (v.Invalid, v.LastValid));
    }
}
