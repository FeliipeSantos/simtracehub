using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace SimTraceHub.Agent.Core.Sources.Gt7;

/// <summary>Salsa20 (256-bit key, 64-bit nonce, 20 rounds). Not provided by .NET; only used to read the game's packets.</summary>
internal static class Salsa20
{
    public static void Xor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, Span<byte> data)
    {
        Span<uint> state = stackalloc uint[16];
        Span<uint> x = stackalloc uint[16];
        Span<byte> block = stackalloc byte[64];
        state[0] = 0x61707865;
        state[5] = 0x3320646e;
        state[10] = 0x79622d32;
        state[15] = 0x6b206574;
        for (var i = 0; i < 4; i++)
        {
            state[1 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key[(i * 4)..]);
            state[11 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key[(16 + i * 4)..]);
        }
        state[6] = BinaryPrimitives.ReadUInt32LittleEndian(nonce);
        state[7] = BinaryPrimitives.ReadUInt32LittleEndian(nonce[4..]);

        for (var offset = 0; offset < data.Length; offset += 64)
        {
            state.CopyTo(x);
            for (var round = 0; round < 10; round++)
            {
                Quarter(x, 0, 4, 8, 12);
                Quarter(x, 5, 9, 13, 1);
                Quarter(x, 10, 14, 2, 6);
                Quarter(x, 15, 3, 7, 11);
                Quarter(x, 0, 1, 2, 3);
                Quarter(x, 5, 6, 7, 4);
                Quarter(x, 10, 11, 8, 9);
                Quarter(x, 15, 12, 13, 14);
            }
            for (var i = 0; i < 16; i++) BinaryPrimitives.WriteUInt32LittleEndian(block[(i * 4)..], x[i] + state[i]);
            var n = Math.Min(64, data.Length - offset);
            for (var i = 0; i < n; i++) data[offset + i] ^= block[i];
            if (++state[8] == 0) state[9]++;
        }
    }

    private static void Quarter(Span<uint> x, int a, int b, int c, int d)
    {
        x[b] ^= BitOperations.RotateLeft(x[a] + x[d], 7);
        x[c] ^= BitOperations.RotateLeft(x[b] + x[a], 9);
        x[d] ^= BitOperations.RotateLeft(x[c] + x[b], 13);
        x[a] ^= BitOperations.RotateLeft(x[d] + x[c], 18);
    }
}

/// <summary>
/// Gran Turismo 7 telemetry packet, formats "C" (with the surface under each wheel) and "~" (older game versions). The
/// interface is not documented by the developer: layout from the community projects zetetos/gt-telemetry, MacManley/gt7-udp
/// and Bornhall/gt7telemetry. The "on track" flag is only set when the car is driven live, never in replays.
/// </summary>
public readonly record struct Gt7Packet
{
    public const int Size = 368;
    public const int LegacySize = 344;
    public const byte Heartbeat = (byte)'C';
    public const byte LegacyHeartbeat = (byte)'~';
    private const uint Magic = 0x47375330;
    private static readonly byte[] Key = Encoding.ASCII.GetBytes("Simulator Interface Packet GT7 ver 0.0")[..32];

    public float X { get; private init; }
    public float Y { get; private init; }
    public float Z { get; private init; }
    public float Rpm { get; private init; }
    public float SpeedMs { get; private init; }
    public float TyreFl { get; private init; }
    public float TyreFr { get; private init; }
    public float TyreRl { get; private init; }
    public float TyreRr { get; private init; }
    public int Id { get; private init; }
    public int Lap { get; private init; }
    public int LapsInRace { get; private init; }
    public int LastLapMs { get; private init; }
    /// <summary>Best lap the game accepted in this session, -1 when none.</summary>
    public int BestLapMs { get; private init; }
    /// <summary>Cars in the event; -1 in menus and replays.</summary>
    public int Entrants { get; private init; }
    public bool OnTrack { get; private init; }
    public bool Paused { get; private init; }
    public bool Loading { get; private init; }
    public int Gear { get; private init; }
    public float Throttle { get; private init; }
    public float Brake { get; private init; }
    public int CarCode { get; private init; }
    /// <summary>Rotation around the vertical axis (rad/s).</summary>
    public float YawRate { get; private init; }
    /// <summary>Litres; the capacity is 0 in electric cars.</summary>
    public float Fuel { get; private init; }
    public float FuelCapacity { get; private init; }
    /// <summary>rad/s, FL FR RL RR.</summary>
    public float WheelFl { get; private init; }
    public float WheelFr { get; private init; }
    public float WheelRl { get; private init; }
    public float WheelRr { get; private init; }
    public bool TcsActive { get; private init; }
    /// <summary>Radians, positive to the left.</summary>
    public float WheelRotation { get; private init; }
    /// <summary>Clock of the lap being driven, -1 when the packet does not have it.</summary>
    public int LapClockMs { get; private init; }
    /// <summary>T tarmac, C concrete (kerbs), G grass, D dirt, S sand, W snow; NUL when the packet has no surfaces.</summary>
    public char SurfaceFl { get; private init; }
    public char SurfaceFr { get; private init; }
    public char SurfaceRl { get; private init; }
    public char SurfaceRr { get; private init; }

    /// <summary>Decrypts (in place) and decodes a datagram. False when it is not a packet of this type.</summary>
    public static bool TryRead(byte[] d, out Gt7Packet packet)
    {
        packet = default;
        if (d.Length is not (Size or LegacySize) || !Crypt(d)) return false;
        if (U32(d, 0) != Magic) return false;
        var flags = U32(d, 0x8E) & 0xFFFF;
        packet = new Gt7Packet
        {
            X = F(d, 0x04), Y = F(d, 0x08), Z = F(d, 0x0C),
            Rpm = F(d, 0x3C),
            SpeedMs = F(d, 0x4C),
            TyreFl = F(d, 0x60), TyreFr = F(d, 0x64), TyreRl = F(d, 0x68), TyreRr = F(d, 0x6C),
            Id = (int)U32(d, 0x70),
            Lap = I16(d, 0x74),
            LapsInRace = I16(d, 0x76),
            BestLapMs = (int)U32(d, 0x78),
            LastLapMs = (int)U32(d, 0x7C),
            Entrants = I16(d, 0x86),
            OnTrack = (flags & 1) != 0,
            Paused = (flags & 2) != 0,
            Loading = (flags & 4) != 0,
            // Low nibble: 0 = reverse, 15 = neutral.
            Gear = (d[0x90] & 0x0F) switch { 0 => -1, 15 => 0, var g => g },
            // The pedal. 0x91 is what the engine gets: cut on upshifts and by the TCS, blipped on downshifts.
            Throttle = d[0x13C] / 255f,
            Brake = d[0x92] / 255f,
            CarCode = (int)U32(d, 0x124),
            YawRate = F(d, 0x30),
            Fuel = F(d, 0x44), FuelCapacity = F(d, 0x48),
            WheelFl = F(d, 0xA4), WheelFr = F(d, 0xA8), WheelRl = F(d, 0xAC), WheelRr = F(d, 0xB0),
            TcsActive = (flags & (1 << 11)) != 0,
            WheelRotation = F(d, 0x128),
            LapClockMs = d.Length == Size ? (int)U32(d, 0x15C) : -1,
            SurfaceFl = Surface(d, 0), SurfaceFr = Surface(d, 1), SurfaceRl = Surface(d, 2), SurfaceRr = Surface(d, 3),
        };
        return float.IsFinite(packet.X) && float.IsFinite(packet.Y) && float.IsFinite(packet.Z);
    }

    /// <summary>The seed travels in clear at 0x40 (the same operation encrypts: used by the simulator and the tests).</summary>
    public static bool Crypt(Span<byte> d)
    {
        if (d.Length < 0x44) return false;
        var seed = d.Slice(0x40, 4).ToArray();
        var iv = BinaryPrimitives.ReadUInt32LittleEndian(seed);
        Span<byte> nonce = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(nonce, iv ^ (d.Length == Size ? 0xDEADBEEF : 0x55FABB4F));
        BinaryPrimitives.WriteUInt32LittleEndian(nonce[4..], iv);
        Salsa20.Xor(Key, nonce, d);
        seed.CopyTo(d.Slice(0x40, 4));
        return true;
    }

    private static char Surface(byte[] d, int wheel) => d.Length == Size ? (char)d[0x158 + wheel] : '\0';
    private static float F(byte[] d, int o) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o));
    private static uint U32(byte[] d, int o) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
    private static short I16(byte[] d, int o) => BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(o));
}
