using SimTraceHub.Agent.Core.Memory;
using SimTraceHub.Agent.Core.Model;
using O = SimTraceHub.Agent.Core.Sources.Ams2.Ams2Offsets;

namespace SimTraceHub.Agent.Core.Sources.Ams2;

/// <summary>Automobilista 2 via the "$pcars2$" shared memory (Options → System → Shared Memory = "Project CARS 2").</summary>
public sealed class Ams2Source(Func<string, IMemoryRegion?>? opener = null, Func<bool>? processCheck = null)
    : SharedMemorySource(opener, processCheck ?? (() => SourceUtil.IsProcessRunning("AMS2AVX", "AMS2")))
{
    public override string Code => "ams2";
    public override string DisplayName => "Automobilista 2";
    protected override IReadOnlyList<string> MappingNames => [O.MappingName];

    private static readonly string?[] SessionTypes = [null, "practice", "test", "qualifying", "formation", "race", "hotlap"];

    protected override bool IsCompatible() => Region(0).ReadUInt32(O.Version) >= O.MinSupportedVersion;

    protected override TelemetryFrame ReadFrame()
    {
        var m = Region(0);

        // The game increments mSequenceNumber before and after each write: odd = write in progress.
        for (var attempt = 0; ; attempt++)
        {
            var before = m.ReadUInt32(O.SequenceNumber);
            if (before % 2 == 1 && attempt < 5) continue;

            var frame = Snapshot(m, before);
            var after = m.ReadUInt32(O.SequenceNumber);
            if (before == after || attempt >= 5) return frame;
        }
    }

    private static TelemetryFrame Snapshot(IMemoryRegion m, uint sequence)
    {
        var gameState = m.ReadUInt32(O.GameState);
        var sessionState = m.ReadUInt32(O.SessionState);
        var viewed = m.ReadInt32(O.ViewedParticipantIndex);
        var p = O.ParticipantInfo + Math.Clamp(viewed, 0, 63) * O.ParticipantSize;

        var track = m.ReadUtf8(O.TrackLocation, 64);
        var variation = m.ReadUtf8(O.TrackVariation, 64);
        var lapInvalid = m.ReadByte(O.LapInvalidated) != 0;

        return new TelemetryFrame
        {
            Simulator = "ams2",
            Track = Codes.Slug(string.IsNullOrEmpty(variation) ? track : $"{track} {variation}"),
            Car = Codes.Slug(m.ReadUtf8(O.CarName, 64)),
            SessionType = sessionState < SessionTypes.Length ? SessionTypes[sessionState] : null,
            IsDriving = gameState == O.GameIngamePlaying && viewed >= 0,
            SimTick = sequence,
            Lap = (int)Math.Min(m.ReadUInt32(p + O.PCurrentLap), 10_000),
            LastLapTimeMs = SourceUtil.SecondsToMs(m.ReadSingle(O.LastLapTime)),
            CurrentLapInvalid = lapInvalid,
            // PIT_MODE: 0 none, 1 driving in, 2 in the pit, 3 driving out, 4 garage, 5 driving out of the garage.
            InPit = m.ReadUInt32(O.PitMode) is >= 1 and <= 5,
            // FLAG_COLOUR: 6 yellow, 7 double yellow.
            Caution = m.ReadUInt32(O.HighestFlagColour) is 6 or 7,
            CurrentLapSectorsMs = SourceUtil.KnownSectors(
                SourceUtil.SecondsToMs(m.ReadSingle(O.CurrentSector1Time)),
                SourceUtil.SecondsToMs(m.ReadSingle(O.CurrentSector1Time + 4)),
                SourceUtil.SecondsToMs(m.ReadSingle(O.CurrentSector1Time + 8))),
            // The game publishes the rain density (0..1), not the surface wetness: rain counts as a wet track.
            TrackCondition = SourceUtil.Finite(m.ReadSingle(O.RainDensity)) is { } rain and >= 0 and <= 1 ? (rain >= 0.1f ? "wet" : "dry") : null,
            AirTempC = m.ReadSingle(O.AmbientTemperature),
            TrackTempC = m.ReadSingle(O.TrackTemperature),
            Distance = SourceUtil.Finite(m.ReadSingle(p + O.PLapDistance)),
            Speed = m.ReadSingle(O.Speed) * 3.6f,
            Throttle = SourceUtil.Clamp01(m.ReadSingle(O.Throttle)),
            Brake = SourceUtil.Clamp01(m.ReadSingle(O.Brake)),
            Rpm = SourceUtil.Finite(m.ReadSingle(O.Rpm)),
            Gear = (short)Math.Clamp(m.ReadInt32(O.Gear), -1, 15),
            PosX = SourceUtil.Finite(m.ReadSingle(p + O.PWorldPosition)),
            PosY = SourceUtil.Finite(m.ReadSingle(p + O.PWorldPosition + 4)),
            PosZ = SourceUtil.Finite(m.ReadSingle(p + O.PWorldPosition + 8)),
            TyreTempFl = SourceUtil.TyreTemp(m.ReadSingle(O.TyreTemp)),
            TyreTempFr = SourceUtil.TyreTemp(m.ReadSingle(O.TyreTemp + 4)),
            TyreTempRl = SourceUtil.TyreTemp(m.ReadSingle(O.TyreTemp + 8)),
            TyreTempRr = SourceUtil.TyreTemp(m.ReadSingle(O.TyreTemp + 12)),
            // Steering is normalised (-1..1); the game does not publish the wheel lock in degrees.
            Extra = new Channels().Add("steerInput", m.ReadSingle(O.UnfilteredSteering), 4, -2, 2)
                // Local axes: X to the side, Z to the back (m/s²).
                .G(m.ReadSingle(O.LocalAcceleration) / Channels.Gravity, -m.ReadSingle(O.LocalAcceleration + 8) / Channels.Gravity)
                .Yaw(m.ReadSingle(O.AngularVelocity + 4))
                .Abs(m.ReadByte(O.AntiLockActive) != 0 ? 1 : 0)
                .Fuel(m.ReadSingle(O.FuelLevel) * m.ReadSingle(O.FuelCapacity))
                // Revolutions per second.
                .WheelSpeed(i => m.ReadSingle(O.TyreRps + 4 * i) * 2 * Math.PI)
                .BrakeTemp(i => m.ReadSingle(O.BrakeTemp + 4 * i))
                .TyrePressure(i => m.ReadSingle(O.AirPressure + 4 * i) * Channels.PsiPerKpa)
                .TyreWear(i => m.ReadSingle(O.TyreWear + 4 * i) * 100)
                .Values,
        };
    }
}
