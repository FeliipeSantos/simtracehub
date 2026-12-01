using System.Buffers.Binary;
using SimTraceHub.Agent.Core.Model;
using SimTraceHub.Agent.Core.Recording;
using SimTraceHub.Agent.Core.Sources.Gt7;

namespace SimTraceHub.Agent.Tests;

public sealed class Gt7Tests
{
    /// <summary>Encrypted packet as the console sends it.</summary>
    private static byte[] Packet(float x, float z, int lap, int id = 1, int lastLap = -1, int laps = 0, int flags = 1, byte gear = 0xF3, float speed = 50, int? best = null, string surface = "TTTT", bool legacy = false, int entrants = 1, int car = 3298, int clock = -1)
    {
        var d = new byte[legacy ? Gt7Packet.LegacySize : Gt7Packet.Size];
        void F(int o, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(o), v);
        void I(int o, int v) => BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(o), v);
        void S(int o, int v) => BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(o), (short)v);
        I(0, 0x47375330);
        F(0x04, x); F(0x08, 1); F(0x0C, z); F(0x3C, 6500); F(0x4C, speed);
        F(0x60, 70); F(0x64, 71); F(0x68, 72); F(0x6C, 73);
        I(0x70, id); S(0x74, lap); S(0x76, laps); I(0x7C, lastLap); S(0x8E, flags);
        d[0x90] = gear; d[0x13C] = 255; d[0x91] = 128; d[0x92] = 51;
        I(0x78, best ?? lastLap); S(0x86, entrants);
        I(0x124, car); F(0x128, 0.5f);
        if (!legacy) System.Text.Encoding.ASCII.GetBytes(surface).CopyTo(d, 0x158);
        if (!legacy) I(0x15C, clock);
        I(0x40, 0x12345678);
        Gt7Packet.Crypt(d);
        return d;
    }

    private static Gt7Packet P(float x, float z, int lap, int lastLap = -1, int laps = 0, int flags = 1, float speed = 50, int? best = null, string surface = "TTTT")
    {
        Assert.True(Gt7Packet.TryRead(Packet(x, z, lap, 1, lastLap, laps, flags, speed: speed, best: best, surface: surface), out var p));
        return p;
    }

    [Fact]
    public void Salsa20_matches_the_reference_vector()
    {
        // ECRYPT set 1, vector 0, 256-bit key.
        var key = new byte[32];
        key[0] = 0x80;
        var data = new byte[64];
        Salsa20.Xor(key, new byte[8], data);
        Assert.StartsWith("E3BE8FDD8BECA2E3EA8EF9475B29A6E7003951E1097A5C38D23B7A5FAD9F6844", Convert.ToHexString(data));
    }

    [Fact]
    public void Reads_an_encrypted_packet()
    {
        Assert.True(Gt7Packet.TryRead(Packet(10, -20, 2, 77, 90_123, 5), out var p));
        Assert.Equal((10f, -20f, 2, 77, 90_123, 5), (p.X, p.Z, p.Lap, p.Id, p.LastLapMs, p.LapsInRace));
        Assert.Equal((3, 1f, 0.2f, 3298), (p.Gear, p.Throttle, p.Brake, p.CarCode));
        Assert.Equal((70f, 71f, 72f, 73f), (p.TyreFl, p.TyreFr, p.TyreRl, p.TyreRr));
        Assert.True(p is { OnTrack: true, Paused: false, Loading: false });
        Assert.Equal(6500, p.Rpm);
        Assert.Equal(('T', 1), (p.SurfaceRr, p.Entrants));

        Assert.True(Gt7Packet.TryRead(Packet(10, -20, 2, 77, 90_123, 5, legacy: true), out var old));
        Assert.Equal((10f, 2, 90_123, '\0'), (old.X, old.Lap, old.LastLapMs, old.SurfaceFl));
    }

    [Fact]
    public void Extra_channels()
    {
        var d = Packet(0, 0, 1, flags: 1 | (1 << 11));
        Gt7Packet.Crypt(d); // plain
        void F(int o, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(o), v);
        F(0x30, 0.5f); F(0x44, 60); F(0x48, 100); F(0xA4, -150); F(0xA8, -151); F(0xAC, -152); F(0xB0, -153);
        Gt7Packet.Crypt(d);
        Assert.True(Gt7Packet.TryRead(d, out var p));
        Assert.Equal((0.5f, 60f, 100f, -150f, -153f, true), (p.YawRate, p.Fuel, p.FuelCapacity, p.WheelFl, p.WheelRr, p.TcsActive));
        var x = new Gt7Tracker().Accept(p).Extra!;
        Assert.Equal((0.5, 60.0, 151.0, 1.0), (x["yaw"], x["fuel"], x["wheelFR"], x["tc"]));
    }

    [Fact]
    public void Steering_is_in_degrees_and_positive_to_the_right()
    {
        // 0.5 rad in the game is to the left.
        Assert.Equal(-28.65f, new Gt7Tracker().Accept(P(0, 0, 1)).Steering!.Value, 0.01f);
    }

    private static TelemetryFrame Laps(int lastLap, int best, int laps = 0, string surface = "TTTT", int wheelsOff = 0)
    {
        var t = new Gt7Tracker();
        for (var i = 0; i < 300; i++) t.Accept(P(i, 0, 1, laps: laps));
        for (var i = 0; i < wheelsOff; i++) t.Accept(P(300 + i, 0, 1, laps: laps, surface: surface));
        for (var i = 0; i < 300; i++) t.Accept(P(400 + i, 0, 1, laps: laps));
        TelemetryFrame f = null!;
        for (var i = 0; i < 70; i++) f = t.Accept(P(700 + i, 0, 2, lastLap, laps, best: best));
        return f;
    }

    [Theory]
    [InlineData(101_476, 101_476, 0, "TTTT", 0, true)]   // taken as the best lap
    [InlineData(101_476, -1, 0, "TTTT", 0, false)]       // first lap of a time trial, not accepted
    [InlineData(101_476, 105_000, 0, "TTTT", 0, false)]  // faster than the best, not accepted
    [InlineData(101_476, 99_000, 0, "TTTT", 0, null)]    // slower than the best: unknown
    [InlineData(101_476, -1, 5, "TTTT", 0, null)]        // races: the best lap rule is not used
    [InlineData(101_476, 101_476, 0, "GGGG", 10, false)] // four wheels on the grass
    [InlineData(101_476, 101_476, 0, "SGDS", 10, false)]
    [InlineData(101_476, 101_476, 0, "GGGT", 60, true)]  // one wheel still on the road
    [InlineData(101_476, 101_476, 0, "CCCC", 60, true)]  // kerb
    [InlineData(101_476, 101_476, 0, "DDDD", 5000, true)] // dirt circuit: being on dirt is normal
    public void Lap_validity(int lastLap, int best, int laps, string surface, int off, bool? valid)
    {
        var f = Laps(lastLap, best, laps, surface, off);
        Assert.Equal((lastLap, valid), (f.LastLapTimeMs!.Value, f.LastLapValid));
    }

    [Fact]
    public void The_time_waits_for_the_game_to_update_its_best_lap()
    {
        var t = new Gt7Tracker();
        for (var i = 0; i < 300; i++) t.Accept(P(i, 0, 1));
        for (var i = 0; i < 20; i++) Assert.Null(t.Accept(P(300 + i, 0, 2, 101_476, best: -1)).LastLapTimeMs);
        var f = t.Accept(P(330, 0, 2, 101_476, best: 101_476));
        Assert.Equal((101_476, true), (f.LastLapTimeMs!.Value, f.LastLapValid!.Value));
    }

    [Fact]
    public void A_replay_is_never_driving()
    {
        // Values of a real replay: on-track flag off, no entrants.
        var t = new Gt7Tracker();
        foreach (var (x, z) in Drive("Circuit de Spa-Francorchamps")) Assert.False(t.Accept(P(x, z, 1, flags: 0)).IsDriving);
        Assert.Equal(Gt7TrackState.Idle, t.State);
    }

    [Theory]
    [InlineData(0xF0, -1)]
    [InlineData(0xFF, 0)]
    [InlineData(0x21, 1)]
    public void Gear_is_the_low_nibble(int raw, int expected)
    {
        Assert.True(Gt7Packet.TryRead(Packet(0, 0, 1, gear: (byte)raw), out var p));
        Assert.Equal(expected, p.Gear);
    }

    [Fact]
    public void Garbage_is_rejected()
    {
        Assert.False(Gt7Packet.TryRead(new byte[Gt7Packet.Size], out _));
        Assert.False(Gt7Packet.TryRead(new byte[296], out _));
        Assert.False(Gt7Packet.TryRead(new byte[Gt7Packet.LegacySize], out _));
        Assert.False(Gt7Packet.TryRead([], out _));
        var tampered = Packet(0, 0, 1);
        tampered[0] ^= 1;
        Assert.False(Gt7Packet.TryRead(tampered, out _));
    }

    public static TheoryData<string> Names => [.. Gt7Circuits.All.Select(c => c.Name)];

    /// <summary>One lap along a reference: another driving line (smooth sideways drift of ±5 m) and, optionally, an excursion.</summary>
    private static List<(float X, float Z)> Drive(string name, bool reverse = false, bool excursion = false, float drift = 5, float spacing = 2)
    {
        var p = Gt7Circuits.All.Single(c => c.Name == name).Points;
        var n = p.Length / 2;
        var path = new List<(float, float)>();
        float s = 0;
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            float ax = p[i * 2], az = p[i * 2 + 1], dx = p[j * 2] - ax, dz = p[j * 2 + 1] - az;
            var length = MathF.Sqrt(dx * dx + dz * dz);
            if (j == 0 && length > 500) break; // not a loop
            for (float t = 0; t < length; t += spacing, s += spacing)
            {
                var side = drift * MathF.Sin(s / 90);
                if (excursion && s is > 300 and < 345) side += 35;
                path.Add((ax + dx * t / length - dz / length * side, az + dz * t / length + dx / length * side));
            }
        }
        if (reverse) path.Reverse();
        return path;
    }

    private static float[] Flat(IEnumerable<(float X, float Z)> path) =>
        [.. path.Where((_, i) => i % 5 == 0).SelectMany(q => new[] { q.X, q.Z })];

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_circuit_is_recognised(string name)
    {
        Assert.Equal(name, Gt7Circuits.Identify(Flat(Drive(name))));
        Assert.Equal(name, Gt7Circuits.Identify(Flat(Drive(name, drift: -4))));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_wrong_circuit_is_never_reported(string name)
    {
        // Off the road for a while, half a lap, reversed, or shifted: the right answer or none at all.
        var excursion = Gt7Circuits.Identify(Flat(Drive(name, excursion: true)));
        Assert.True(excursion is null || excursion == name, $"{name} with an excursion → {excursion}");

        var lap = Drive(name);
        Assert.Null(Gt7Circuits.Identify(Flat(lap.Take(lap.Count / 2))));
        Assert.Null(Gt7Circuits.Identify(Flat(lap.Select(q => (q.X + 400, q.Z)))));

        var reverse = Gt7Circuits.Identify(Flat(Drive(name, reverse: true)));
        Assert.True(reverse is null || reverse == name + Gt7Circuits.ReverseSuffix || name.StartsWith("Tokyo Expressway - Central"), $"{name} reversed → {reverse}");
    }

    [Fact]
    public void Circuit_codes_are_unique_and_fit_the_catalog()
    {
        Assert.Equal(85, Gt7Circuits.All.Count);
        var codes = Gt7Circuits.All.SelectMany(c => new[] { c.Name, c.Name + Gt7Circuits.ReverseSuffix }).Select(n => Codes.Slug(n)).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, c => Assert.InRange(c.Length, 3, 64));
    }

    private static TelemetryFrame Run(Gt7Tracker t, List<(float X, float Z)> path, int lap, int lastLap = -1, int laps = 0, Action<TelemetryFrame>? each = null)
    {
        TelemetryFrame f = null!;
        foreach (var (x, z) in path)
        {
            f = t.Accept(P(x, z, lap, lastLap, laps));
            each?.Invoke(f);
        }
        return f;
    }

    [Fact]
    public void The_track_is_known_after_the_first_complete_lap()
    {
        var t = new Gt7Tracker();
        var path = Drive("Suzuka Circuit");
        Run(t, path.Skip(path.Count / 2).ToList(), 0); // out lap
        Assert.Equal(Gt7TrackState.Identifying, t.State);
        Assert.Equal("", Run(t, path, 1).Track);
        Assert.Equal("suzuka-circuit", Run(t, path.Take(1).ToList(), 2).Track);
        Assert.Equal((Gt7TrackState.Known, "Suzuka Circuit"), (t.State, t.TrackName));

        // Loading another event forgets it.
        t.Accept(P(0, 0, 0, flags: 4));
        Assert.Equal((Gt7TrackState.Idle, null), (t.State, t.TrackName));
        var other = Drive("Red Bull Ring");
        Run(t, other, 0);
        Run(t, other, 1);
        Assert.Equal("red-bull-ring", Run(t, other, 2).Track);
    }

    [Fact]
    public void Distance_is_measured_from_the_line_only()
    {
        var t = new Gt7Tracker();
        var path = Drive("Tsukuba Circuit", drift: 0);
        Assert.Null(Run(t, path, 1).Distance); // joined in the middle of lap 1
        Assert.InRange(Run(t, path, 2).Distance!.Value, 2030, 2080);
    }

    [Fact]
    public void Nothing_is_driving_in_pause_loading_menus_and_after_the_race()
    {
        var t = new Gt7Tracker();
        Assert.True(t.Accept(P(0, 0, 1)).IsDriving);
        Assert.False(t.Accept(P(0, 0, 1, flags: 1 | 2)).IsDriving);
        Assert.False(t.Accept(P(0, 0, 1, flags: 1 | 4)).IsDriving);
        Assert.False(t.Accept(P(0, 0, 1, flags: 0)).IsDriving);
        Assert.False(t.Accept(P(0, 0, -1)).IsDriving);
        Assert.False(t.Accept(P(0, 0, 4, laps: 3)).IsDriving);
    }

    [Fact]
    public void A_new_event_changes_the_session_key()
    {
        var t = new Gt7Tracker();
        var first = t.Accept(P(0, 0, 1)).SessionKey;
        Assert.Equal(first, t.Accept(P(0, 0, 1, flags: 1 | 2)).SessionKey); // pause
        t.Accept(P(0, 0, 0, flags: 4));
        Assert.NotEqual(first, t.Accept(P(0, 0, 1)).SessionKey);
    }

    private sealed class Rig
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;
        private readonly SessionRecorder _recorder;
        public readonly Gt7Tracker Tracker = new();
        public readonly List<TelemetryBatch> Batches = [];

        public Rig() => _recorder = new SessionRecorder(new RecorderOptions(), () => _now, "t");

        public void Wait(TimeSpan time) => _now += time;

        public void Push(TelemetryFrame? f)
        {
            _now += TimeSpan.FromMilliseconds(16.667);
            Batches.AddRange(_recorder.Push(f));
        }
    }

    [Fact]
    public void Laps_are_held_until_the_track_is_known_and_then_sent_whole()
    {
        var rig = new Rig();
        var path = Drive("Suzuka Circuit");
        Run(rig.Tracker, path, 1, -1, 3, rig.Push);
        Assert.Empty(rig.Batches); // more than 40 s of data, nothing sent yet
        Run(rig.Tracker, path, 2, 120_111, 3, rig.Push);
        Assert.NotEmpty(rig.Batches);
        Run(rig.Tracker, path, 3, 120_222, 3, rig.Push);
        Run(rig.Tracker, path, 4, 120_333, 3, rig.Push); // finished: the AI takes the car
        rig.Push(null);

        Assert.All(rig.Batches, b => Assert.Equal(("gt7", "suzuka-circuit", "car-3298", "race"), (b.Session.Simulator, b.Session.Track, b.Session.Car, b.Session.SessionType)));
        Assert.Single(rig.Batches.Select(b => b.Session.ClientSessionId).Distinct());
        Assert.Equal([(1, 120_111), (2, 120_222), (3, 120_333)], rig.Batches.SelectMany(b => b.Laps).Select(l => (l.LapNumber, l.LapTimeMs!.Value)));
        var samples = rig.Batches.SelectMany(b => b.Samples).ToList();
        Assert.Equal(path.Count * 3, samples.Count); // nothing lost, not even the first lap
        Assert.Equal(samples.OrderBy(s => s.T).Select(s => s.T), samples.Select(s => s.T));
    }

    [Fact]
    public void A_session_without_a_recognised_track_is_never_sent()
    {
        var circle = Enumerable.Range(0, 1200).Select(i => (9000 + 400 * MathF.Cos(i * MathF.Tau / 1200), 9000 + 400 * MathF.Sin(i * MathF.Tau / 1200))).ToList();
        var rig = new Rig();
        for (var lap = 1; lap <= 6; lap++) Run(rig.Tracker, circle, lap, lap > 1 ? 90_000 + lap : -1, 0, rig.Push);
        Assert.Equal(Gt7TrackState.Unknown, rig.Tracker.State);
        rig.Push(null);
        Assert.Empty(rig.Batches);

        // Leaving before completing a lap.
        var early = new Rig();
        Run(early.Tracker, Drive("Suzuka Circuit").Take(900).ToList(), 1, -1, 0, early.Push);
        early.Push(null);
        Assert.Empty(early.Batches);
    }

    [Theory]
    [InlineData(0, 1, "time-trial")] // seen on a PS5: 1 entrant, 2 once the ghost appears
    [InlineData(0, 2, "time-trial")]
    [InlineData(0, 16, "race")]      // timed race
    [InlineData(5, 16, "race")]
    [InlineData(5, -1, "race")]
    [InlineData(0, -1, null)]
    public void Session_type(int laps, int entrants, string? expected)
    {
        Assert.True(Gt7Packet.TryRead(Packet(0, 0, 0, laps: laps, entrants: entrants), out var p));
        var t = new Gt7Tracker();
        Assert.Equal(expected, t.Accept(p).SessionType);
        Assert.Equal(expected, t.Accept(P(1, 0, 1, laps: laps)).SessionType); // fixed for the event
    }

    private static List<(int, int)> Timed(Rig rig) =>
        [.. rig.Batches.SelectMany(b => b.Laps).Where(l => l.LapTimeMs is not null).Select(l => (l.LapNumber, l.LapTimeMs!.Value))];

    [Fact]
    public void A_long_pause_does_not_split_the_session()
    {
        var rig = new Rig();
        var path = Drive("Tsukuba Circuit");
        Run(rig.Tracker, path, 1, -1, 0, rig.Push);
        Run(rig.Tracker, path.Take(90).ToList(), 2, 60_001, 0, rig.Push);
        var paused = P(path[90].X, path[90].Z, 2, 60_001, flags: 1 | 2);
        for (var i = 0; i < 60 * 300; i++) rig.Push(rig.Tracker.Accept(paused)); // 5 minutes
        Run(rig.Tracker, path.Skip(90).ToList(), 2, 60_001, 0, rig.Push);
        Run(rig.Tracker, path.Take(90).ToList(), 3, 59_002, 0, rig.Push);
        rig.Push(null);
        Assert.Single(rig.Batches.Select(b => b.Session.ClientSessionId).Distinct());
        Assert.Equal([(1, 60_001), (2, 59_002)], Timed(rig));
        Assert.All(rig.Batches, b => Assert.Equal("time-trial", b.Session.SessionType));
    }

    [Fact]
    public void Restarting_the_event_continues_the_session_with_new_lap_numbers()
    {
        var rig = new Rig();
        var path = Drive("Tsukuba Circuit");
        for (var run = 0; run < 3; run++)
        {
            for (var i = 0; i < 300; i++) rig.Push(rig.Tracker.Accept(P(0, 0, 0, flags: 4))); // loading
            Run(rig.Tracker, path.Take(60).ToList(), 0, -1, 0, rig.Push);
            Run(rig.Tracker, path, 1, -1, 0, rig.Push);
            Run(rig.Tracker, path.Take(120).ToList(), 2, 60_000 + run, 0, rig.Push);
            if (run == 1) rig.Push(null); // and the connection dropped once
        }
        rig.Push(null);
        Assert.Single(rig.Batches.Select(b => b.Session.ClientSessionId).Distinct());
        Assert.Equal([(1, 60_000), (3, 60_001), (5, 60_002)], Timed(rig)); // 2 and 4: laps left unfinished
        var samples = rig.Batches.SelectMany(b => b.Samples).Where(x => x.Lap > 0).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6], samples.Select(x => x.Lap).Distinct().Order());
        Assert.Equal(samples.OrderBy(x => x.T).Select(x => x.Lap), samples.OrderBy(x => x.Lap).ThenBy(x => x.T).Select(x => x.Lap));
    }

    [Fact]
    public void A_dropped_connection_in_the_same_run_keeps_the_lap_numbers()
    {
        var rig = new Rig();
        var path = Drive("Tsukuba Circuit");
        Run(rig.Tracker, path, 1, -1, 0, rig.Push);
        Run(rig.Tracker, path, 2, 60_001, 0, rig.Push);
        Run(rig.Tracker, path.Take(100).ToList(), 3, 60_002, 0, rig.Push);
        rig.Push(null);
        Run(rig.Tracker, path.Skip(150).ToList(), 3, 60_002, 0, rig.Push);
        Run(rig.Tracker, path.Take(100).ToList(), 4, 60_003, 0, rig.Push);
        rig.Push(null);
        Assert.Single(rig.Batches.Select(b => b.Session.ClientSessionId).Distinct());
        Assert.Equal([(1, 60_001), (2, 60_002), (3, 60_003)], Timed(rig));
    }

    [Theory]
    [InlineData("Red Bull Ring", 0, 3298, 0)] // another track
    [InlineData("Tsukuba Circuit", 5, 3298, 0)] // a race
    [InlineData("Tsukuba Circuit", 0, 1234, 0)] // another car
    [InlineData("Tsukuba Circuit", 0, 3298, 40)] // much later
    public void Anything_else_is_a_new_session(string track, int laps, int car, int minutes)
    {
        var rig = new Rig();
        var first = Drive("Tsukuba Circuit");
        Run(rig.Tracker, first, 1, -1, 0, rig.Push);
        Run(rig.Tracker, first.Take(100).ToList(), 2, 60_001, 0, rig.Push);
        rig.Push(rig.Tracker.Accept(P(0, 0, 0, flags: 4)));
        rig.Push(null);
        rig.Wait(TimeSpan.FromMinutes(minutes));
        var path = Drive(track);
        foreach (var (lap, last, points) in new[] { (1, -1, path), (2, 70_001, path.Take(100).ToList()) })
            foreach (var (x, z) in points)
            {
                Assert.True(Gt7Packet.TryRead(Packet(x, z, lap, 1, last, laps, car: car), out var p));
                rig.Push(rig.Tracker.Accept(p));
            }
        rig.Push(null);
        Assert.Equal(2, rig.Batches.Select(b => b.Session.ClientSessionId).Distinct().Count());
        Assert.Equal([(1, 60_001), (1, 70_001)], Timed(rig));
    }

    /// <summary>Drives laps at constant speed with the clock of the game (16 ms per point) and returns the last frame.</summary>
    private static TelemetryFrame Clocked(Gt7Tracker t, List<(float X, float Z)> path, Func<int, int>? clock = null, Action<TelemetryFrame>? each = null)
    {
        TelemetryFrame f = null!;
        void Feed(IEnumerable<(float X, float Z)> points, int lap, int last)
        {
            var i = 0;
            foreach (var (x, z) in points)
            {
                Assert.True(Gt7Packet.TryRead(Packet(x, z, lap, 1, last, clock: (clock ?? (n => n * 16))(i++)), out var p));
                f = t.Accept(p);
                each?.Invoke(f);
            }
        }
        Feed(path.Skip(path.Count - 50), 0, -1);
        Feed(path, 1, -1);
        Feed(path.Take(100), 2, path.Count * 16);
        return f;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Sectors_are_thirds_of_the_lap_on_every_circuit(string name)
    {
        if (name == "Nürburgring Nordschleife Tourist") return; // the reference is not a loop: no lap to drive here
        // Same line as the reference at constant speed: each sector is a third of the time.
        var path = Drive(name, drift: 0);
        var f = Clocked(new Gt7Tracker(), path);
        Assert.Equal(path.Count * 16, f.LastLapTimeMs);
        Assert.NotNull(f.LastLapSectorsMs);
        var third = path.Count * 16 / 3.0;
        Assert.All(f.LastLapSectorsMs!, s => Assert.InRange(s, third * 0.985 - 100, third * 1.015 + 100));
    }

    [Fact]
    public void Another_line_and_the_reverse_direction_have_sectors_too()
    {
        var wide = Clocked(new Gt7Tracker(), Drive("Suzuka Circuit", drift: 5)); // figure of eight
        Assert.Equal(2, wide.LastLapSectorsMs!.Length);
        var t = new Gt7Tracker();
        var back = Clocked(t, Drive("Red Bull Ring", reverse: true, drift: 0));
        Assert.Equal("Red Bull Ring (Reverse)", t.TrackName);
        Assert.Equal(2, back.LastLapSectorsMs!.Length);
        Assert.Equal(back.LastLapSectorsMs[0], back.LastLapSectorsMs[1], 150.0);
    }

    [Fact]
    public void Sectors_add_up_to_the_lap_time_in_the_recorded_session()
    {
        var rig = new Rig();
        Clocked(rig.Tracker, Drive("Tsukuba Circuit"), each: rig.Push);
        rig.Push(null);
        var lap = rig.Batches.SelectMany(b => b.Laps).Single(l => l.LapTimeMs is not null);
        Assert.Equal(3, lap.SectorTimesMs!.Length);
        Assert.Equal(lap.LapTimeMs, lap.SectorTimesMs.Sum());
    }

    [Fact]
    public void Without_the_clock_of_the_game_there_are_no_sectors() =>
        Assert.Null(Clocked(new Gt7Tracker(), Drive("Tsukuba Circuit"), clock: _ => -1).LastLapSectorsMs);
}
