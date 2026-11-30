using SimTraceHub.Application.Telemetry;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Tests.Unit;

public sealed class LapTelemetryCodecTests
{
    private static List<TelemetrySample> Lap(int n)
    {
        var sid = Guid.NewGuid();
        var t0 = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc).AddTicks(123_450); // sub-millisecond part kept (µs)
        var rng = new Random(42);
        return Enumerable.Range(0, n).Select(i => new TelemetrySample
        {
            SessionId = sid,
            LapNumber = 3,
            Time = t0.AddTicks(i * 166_670L),
            DistanceMeters = i * 1.37f,
            SpeedKph = 120 + (float)Math.Sin(i / 50.0) * 80,
            Throttle = i % 7 == 0 ? null : (float)rng.NextDouble(),
            Brake = (float)rng.NextDouble(),
            Rpm = 5000 + i % 3000,
            Gear = (short)(i % 6 + 1),
            SteeringAngle = -12.34f,
            PositionX = -512.125f + i * 0.5f,
            PositionZ = 1024.5f - i * 0.25f,
            TyreTempFl = 81.23f,
            Extra = i % 2 == 0 ? $$"""{"fuel": {{40 - i * 0.001:0.###}}, "steerInput": -0.25}""" : null,
        }).ToList();
    }

    [Fact]
    public void Round_trip_keeps_every_sample_within_the_quantization_step()
    {
        var input = Lap(3000);
        var decoded = LapTelemetryCodec.Decode(LapTelemetryCodec.Encode(input, 3), input[0].SessionId);

        Assert.Equal(input.Count, decoded.Count);
        for (var i = 0; i < input.Count; i++)
        {
            var a = input[i];
            var b = decoded[i];
            Assert.Equal(a.Time, b.Time);
            Assert.Equal(3, b.LapNumber);
            Assert.Equal(a.DistanceMeters!.Value, b.DistanceMeters!.Value, 0.0051f);
            Assert.Equal(a.SpeedKph!.Value, b.SpeedKph!.Value, 0.0051f);
            Assert.Equal(a.Throttle is null, b.Throttle is null);
            if (a.Throttle is { } t) Assert.Equal(t, b.Throttle!.Value, 0.000051f);
            Assert.Equal(a.Gear, b.Gear);
            Assert.Equal(a.Rpm, b.Rpm);
            Assert.Equal(a.PositionX!.Value, b.PositionX!.Value, 0.00051f);
            Assert.Null(b.PositionY);
            Assert.Null(b.TyreTempRr);
            Assert.Equal(a.Extra is null, b.Extra is null);
            if (a.Extra is not null)
            {
                Assert.Equal(TelemetryChannels.ReadExtra(a.Extra, "fuel")!.Value, TelemetryChannels.ReadExtra(b.Extra, "fuel")!.Value, 0.00051f);
                Assert.Equal(-0.25f, TelemetryChannels.ReadExtra(b.Extra, TelemetryChannels.SteerInput));
            }
        }
    }

    [Fact]
    public void Packed_lap_is_much_smaller_than_raw_rows()
    {
        var input = Lap(6000);
        var bytes = LapTelemetryCodec.Encode(input, 3);
        // A raw row costs ~300 bytes in the database (row + index); the blob must be at least 10x smaller.
        Assert.True(bytes.Length < input.Count * 30, $"{bytes.Length} bytes for {input.Count} samples");
    }

    [Fact]
    public void Empty_lap_round_trips()
    {
        var decoded = LapTelemetryCodec.Decode(LapTelemetryCodec.Encode([], 1), Guid.NewGuid());
        Assert.Empty(decoded);
    }
}
