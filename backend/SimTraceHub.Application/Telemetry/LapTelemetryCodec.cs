using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Telemetry;

/// <summary>
/// Compact column-oriented encoding of a lap's telemetry (format 1), then gzip. The same bytes are decoded by the
/// browser (frontend/src/lib/packed-telemetry.ts), so keep both in sync.
///
/// Layout (little endian, before gzip):
/// <code>
/// "STL1"                         magic
/// varint   n                     sample count
/// zigzag   lapNumber
/// int64    t0                    first sample time, microseconds since the Unix epoch
/// zigzag × (n-1)                 time deltas in microseconds
/// byte     channelCount
/// per channel:
///   byte   nameLength, name (UTF-8)   core channels use TelemetryChannels names; extra channels are "x:&lt;key&gt;"
///   sbyte  exponent                   value = q × 10^exponent
///   bitmap ceil(n/8) bytes            bit i set = sample i has a value
///   zigzag × present                  deltas of q between consecutive present values
/// </code>
/// Values are quantized to the precision below (finer than the games publish), so packing is lossless in practice.
/// </summary>
public static class LapTelemetryCodec
{
    public const short Format = 1;
    private static readonly byte[] Magic = "STL1"u8.ToArray();
    public const string ExtraPrefix = "x:";
    private const sbyte ExtraExponent = -3;

    private sealed record Column(string Name, sbyte Exponent, Func<TelemetrySample, float?> Get, Action<TelemetrySample, float> Set);

    private static readonly Column[] Core =
    [
        new(TelemetryChannels.Distance, -2, s => s.DistanceMeters, (s, v) => s.DistanceMeters = v),
        new(TelemetryChannels.Speed, -2, s => s.SpeedKph, (s, v) => s.SpeedKph = v),
        new(TelemetryChannels.Throttle, -4, s => s.Throttle, (s, v) => s.Throttle = v),
        new(TelemetryChannels.Brake, -4, s => s.Brake, (s, v) => s.Brake = v),
        new(TelemetryChannels.Rpm, 0, s => s.Rpm, (s, v) => s.Rpm = v),
        new(TelemetryChannels.Gear, 0, s => s.Gear, (s, v) => s.Gear = (short)v),
        new(TelemetryChannels.Steering, -2, s => s.SteeringAngle, (s, v) => s.SteeringAngle = v),
        new(TelemetryChannels.PositionX, -3, s => s.PositionX, (s, v) => s.PositionX = v),
        new(TelemetryChannels.PositionY, -3, s => s.PositionY, (s, v) => s.PositionY = v),
        new(TelemetryChannels.PositionZ, -3, s => s.PositionZ, (s, v) => s.PositionZ = v),
        new(TelemetryChannels.TyreTempFl, -2, s => s.TyreTempFl, (s, v) => s.TyreTempFl = v),
        new(TelemetryChannels.TyreTempFr, -2, s => s.TyreTempFr, (s, v) => s.TyreTempFr = v),
        new(TelemetryChannels.TyreTempRl, -2, s => s.TyreTempRl, (s, v) => s.TyreTempRl = v),
        new(TelemetryChannels.TyreTempRr, -2, s => s.TyreTempRr, (s, v) => s.TyreTempRr = v),
    ];

    /// <param name="samples">Samples of one lap, ordered by time.</param>
    public static byte[] Encode(IReadOnlyList<TelemetrySample> samples, int lapNumber, CompressionLevel level = CompressionLevel.SmallestSize)
    {
        var n = samples.Count;
        var w = new ByteWriter(n * 24 + 64);
        w.Bytes(Magic);
        w.VarUInt((ulong)n);
        w.ZigZag(lapNumber);
        var t0 = n == 0 ? 0 : Micros(samples[0].Time);
        w.Int64(t0);
        for (var i = 1; i < n; i++) w.ZigZag(Micros(samples[i].Time) - Micros(samples[i - 1].Time));

        var columns = new List<(string Name, sbyte Exp, double?[] Values)>();
        foreach (var c in Core)
        {
            var values = new double?[n];
            var any = false;
            for (var i = 0; i < n; i++)
            {
                var v = c.Get(samples[i]);
                if (v is { } f && float.IsFinite(f)) { values[i] = f; any = true; }
            }
            if (any) columns.Add((c.Name, c.Exponent, values));
        }
        foreach (var (key, values) in ReadExtras(samples)) columns.Add((ExtraPrefix + key, ExponentFor(values), values));

        if (columns.Count > byte.MaxValue) throw new InvalidOperationException("Too many telemetry channels in one lap.");
        w.Byte((byte)columns.Count);
        foreach (var (name, exp, values) in columns)
        {
            var nameBytes = Encoding.UTF8.GetBytes(name);
            if (nameBytes.Length > byte.MaxValue) nameBytes = nameBytes[..byte.MaxValue];
            w.Byte((byte)nameBytes.Length);
            w.Bytes(nameBytes);
            w.Byte(unchecked((byte)exp));
            var bitmap = new byte[(n + 7) / 8];
            for (var i = 0; i < n; i++) if (values[i] is not null) bitmap[i >> 3] |= (byte)(1 << (i & 7));
            w.Bytes(bitmap);
            var scale = Math.Pow(10, -exp);
            long prev = 0;
            foreach (var v in values)
            {
                if (v is not { } d) continue;
                var q = (long)Math.Round(d * scale, MidpointRounding.AwayFromZero);
                w.ZigZag(q - prev);
                prev = q;
            }
        }

        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, level, leaveOpen: true)) gzip.Write(w.Span);
        return output.ToArray();
    }

    /// <summary>
    /// The coarsest precision (down to <see cref="ExtraExponent"/>) that keeps every value of an extra channel: a
    /// temperature in whole degrees does not need three decimals. The exponent travels with the channel.
    /// </summary>
    private static sbyte ExponentFor(double?[] values)
    {
        for (sbyte exp = 0; exp > ExtraExponent; exp--)
        {
            var scale = Math.Pow(10, -exp);
            var fine = Math.Pow(10, -ExtraExponent) / scale;
            if (values.All(v => v is not { } d || Math.Round(d * scale, MidpointRounding.AwayFromZero) * fine == Math.Round(d * scale * fine, MidpointRounding.AwayFromZero)))
                return exp;
        }
        return ExtraExponent;
    }

    public static List<TelemetrySample> Decode(byte[] data, Guid sessionId)
    {
        using var input = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        input.CopyTo(raw);
        var r = new ByteReader(raw.GetBuffer().AsSpan(0, (int)raw.Length).ToArray());

        if (!r.Take(4).SequenceEqual(Magic)) throw new InvalidDataException("Unknown packed telemetry format.");
        var n = checked((int)r.VarUInt());
        var lapNumber = (int)r.ZigZag();
        var t = r.Int64();
        var samples = new List<TelemetrySample>(n);
        for (var i = 0; i < n; i++)
        {
            if (i > 0) t += r.ZigZag();
            samples.Add(new TelemetrySample { SessionId = sessionId, LapNumber = lapNumber, Time = FromMicros(t) });
        }

        var extras = new Dictionary<string, decimal>?[n];
        int channelCount = r.Byte();
        for (var c = 0; c < channelCount; c++)
        {
            var name = Encoding.UTF8.GetString(r.Take(r.Byte()));
            var exp = unchecked((sbyte)r.Byte());
            var bitmap = r.Take((n + 7) / 8);
            var core = Array.Find(Core, x => x.Name == name);
            var extraKey = name.StartsWith(ExtraPrefix, StringComparison.Ordinal) ? name[ExtraPrefix.Length..] : null;
            long q = 0;
            for (var i = 0; i < n; i++)
            {
                if ((bitmap[i >> 3] & (1 << (i & 7))) == 0) continue;
                q += r.ZigZag();
                var value = Scale(q, exp);
                if (core is not null) core.Set(samples[i], (float)value);
                else if (extraKey is not null) (extras[i] ??= new Dictionary<string, decimal>())[extraKey] = value;
            }
        }

        for (var i = 0; i < n; i++)
        {
            if (extras[i] is not { } map) continue;
            using var ms = new MemoryStream();
            using (var json = new Utf8JsonWriter(ms))
            {
                json.WriteStartObject();
                foreach (var (k, v) in map) json.WriteNumber(k, v);
                json.WriteEndObject();
            }
            samples[i].Extra = Encoding.UTF8.GetString(ms.ToArray());
        }
        return samples;
    }

    /// <summary>Numeric extra channels (Extra JSON), in first-seen key order. Non-numeric values are not kept.</summary>
    private static List<(string Key, double?[] Values)> ReadExtras(IReadOnlyList<TelemetrySample> samples)
    {
        var columns = new Dictionary<string, double?[]>();
        var order = new List<string>();
        for (var i = 0; i < samples.Count; i++)
        {
            var extra = samples[i].Extra;
            if (string.IsNullOrEmpty(extra)) continue;
            try
            {
                using var doc = JsonDocument.Parse(extra);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
                foreach (var p in doc.RootElement.EnumerateObject())
                {
                    if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetDouble(out var d) || !double.IsFinite(d)) continue;
                    if (!columns.TryGetValue(p.Name, out var values))
                    {
                        values = new double?[samples.Count];
                        columns[p.Name] = values;
                        order.Add(p.Name);
                    }
                    values[i] = d;
                }
            }
            catch (JsonException)
            {
                // Ignore malformed extra data: it was never readable as a channel either.
            }
        }
        return order.Select(k => (k, columns[k])).ToList();
    }

    private static decimal Scale(long q, sbyte exp)
    {
        var value = (decimal)q;
        if (exp < 0) for (var i = 0; i < -exp; i++) value /= 10;
        else for (var i = 0; i < exp; i++) value *= 10;
        return value / 1.0000000000000000000000000000m; // drops trailing zeros (38.800 -> 38.8)
    }

    private static long Micros(DateTime t) => (t.ToUniversalTime().Ticks - DateTime.UnixEpoch.Ticks) / 10;
    private static DateTime FromMicros(long us) => new(DateTime.UnixEpoch.Ticks + us * 10, DateTimeKind.Utc);

    private sealed class ByteWriter(int capacity)
    {
        private byte[] _buf = new byte[Math.Max(capacity, 16)];
        private int _len;
        public ReadOnlySpan<byte> Span => _buf.AsSpan(0, _len);

        private void Ensure(int extra)
        {
            if (_len + extra <= _buf.Length) return;
            Array.Resize(ref _buf, Math.Max(_buf.Length * 2, _len + extra));
        }

        public void Byte(byte b) { Ensure(1); _buf[_len++] = b; }
        public void Bytes(ReadOnlySpan<byte> b) { Ensure(b.Length); b.CopyTo(_buf.AsSpan(_len)); _len += b.Length; }
        public void Int64(long v) { Ensure(8); BinaryPrimitives.WriteInt64LittleEndian(_buf.AsSpan(_len), v); _len += 8; }

        public void VarUInt(ulong v)
        {
            Ensure(10);
            while (v >= 0x80) { _buf[_len++] = (byte)(v | 0x80); v >>= 7; }
            _buf[_len++] = (byte)v;
        }

        public void ZigZag(long v) => VarUInt((ulong)((v << 1) ^ (v >> 63)));
    }

    private sealed class ByteReader(byte[] data)
    {
        private int _pos;

        public byte Byte() => _pos < data.Length ? data[_pos++] : throw new InvalidDataException("Truncated packed telemetry.");

        public byte[] Take(int count)
        {
            if (_pos + count > data.Length) throw new InvalidDataException("Truncated packed telemetry.");
            var slice = data.AsSpan(_pos, count).ToArray();
            _pos += count;
            return slice;
        }

        public long Int64() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));

        public ulong VarUInt()
        {
            ulong result = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                var b = Byte();
                result |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) return result;
            }
            throw new InvalidDataException("Invalid varint in packed telemetry.");
        }

        public long ZigZag()
        {
            var u = VarUInt();
            return (long)(u >> 1) ^ -(long)(u & 1);
        }
    }
}
