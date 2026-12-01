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
    public void Extra_channels_keep_their_value_whatever_the_precision()
    {
        var t0 = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        string[] extras =
        [
            "{\"whole\":412,\"tenth\":26.9,\"hundredth\":-1.25,\"thousandth\":0.125,\"mixed\":7,\"finer\":0.12345}",
            "{\"whole\":-3,\"tenth\":0.1,\"hundredth\":0,\"thousandth\":-0.001,\"mixed\":7.5,\"finer\":2}",
            "{\"whole\":0}",
        ];
        var samples = extras.Select((x, i) => new TelemetrySample { Time = t0.AddMilliseconds(16 * i), LapNumber = 1, Extra = x }).ToList();
        var back = LapTelemetryCodec.Decode(LapTelemetryCodec.Encode(samples, 1), Guid.Empty);
        double? Read(int i, string name) => TelemetryChannels.ReadExtra(back[i].Extra, name) is { } v ? Math.Round(v, 4) : null;
        Assert.Equal((412.0, 26.9, -1.25, 0.125, 7.0, 0.123), (Read(0, "whole")!.Value, Read(0, "tenth")!.Value, Read(0, "hundredth")!.Value, Read(0, "thousandth")!.Value, Read(0, "mixed")!.Value, Read(0, "finer")!.Value));
        Assert.Equal((-3.0, 0.1, 0.0, -0.001, 7.5, 2.0), (Read(1, "whole")!.Value, Read(1, "tenth")!.Value, Read(1, "hundredth")!.Value, Read(1, "thousandth")!.Value, Read(1, "mixed")!.Value, Read(1, "finer")!.Value));
        Assert.Equal((0.0, null), (Read(2, "whole")!.Value, Read(2, "tenth")));
        // Packed again (late samples are merged into the blob): the same.
        Assert.Equal(back.Select(s => s.Extra), LapTelemetryCodec.Decode(LapTelemetryCodec.Encode(back, 1), Guid.Empty).Select(s => s.Extra));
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
