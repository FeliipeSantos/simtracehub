using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using SimTraceHub.Agent.Core.Model;
using SimTraceHub.Agent.Core.Recording;
using SimTraceHub.Agent.Core.Sync;

namespace SimTraceHub.Agent.Tests;

internal sealed class FakeClock(DateTimeOffset start)
{
    public DateTimeOffset Now { get; private set; } = start;
    public void Advance(TimeSpan by) => Now += by;
}

public sealed class SessionRecorderTests
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 11, 26, 18, 0, 0, TimeSpan.Zero));

    private SessionRecorder Recorder(RecorderOptions? o = null) => new(o ?? new RecorderOptions(), () => _clock.Now, "dev1");

    private static TelemetryFrame Frame(int lap, int? lastLap = null, bool driving = true, bool? invalid = null, string track = "monza",
        int[]? sectors = null) => new()
    {
        Simulator = "acc",
        Track = track,
        Car = "car",
        SessionType = "practice",
        IsDriving = driving,
        Lap = lap,
        LastLapTimeMs = lastLap,
        CurrentLapInvalid = invalid,
        CurrentLapSectorsMs = sectors,
        Speed = 200,
        Throttle = 1,
        Brake = 0,
        Gear = 5,
    };

    private List<TelemetryBatch> Drive(SessionRecorder r, Func<int, TelemetryFrame> frame, int count)
    {
        var batches = new List<TelemetryBatch>();
        for (var i = 0; i < count; i++)
        {
            batches.AddRange(r.Push(frame(i)));
            _clock.Advance(TimeSpan.FromMilliseconds(16.7));
        }
        return batches;
    }

    [Fact]
    public void Lap_is_closed_with_the_time_published_by_the_game_after_crossing_the_line()
    {
        var r = Recorder();
        var batches = Drive(r, _ => Frame(1, sectors: [30_000, 31_000]), 100);
        // Crosses the line; the game publishes the lap time a few frames later.
        batches.AddRange(Drive(r, _ => Frame(2), 5));
        batches.AddRange(Drive(r, _ => Frame(2, lastLap: 92_500), 2));

        var lap = batches.SelectMany(b => b.Laps).Single();
        Assert.Equal(1, lap.LapNumber);
        Assert.Equal(92_500, lap.LapTimeMs);
        Assert.True(lap.IsValid);
        Assert.Equal([30_000, 31_000, 31_500], lap.SectorTimesMs);
    }

    /// <summary>Two laps of 10 s: the game counts them as laps 1 and 2 (or both as one), with pits and flags by driven second.</summary>
    private string? KindOf(string? session, Func<double, int> lap, Func<double, bool?> pit, Func<double, bool>? yellow = null, int lapTime = 10_000,
        Func<double, bool>? paused = null, int number = 2)
    {
        var r = Recorder();
        var start = _clock.Now;
        var pausedFor = 0.0;
        var batches = new List<TelemetryBatch>();
        for (var i = 0; i < 4000; i++)
        {
            var t = (_clock.Now - start).TotalSeconds - pausedFor;
            if (t > 24) break;
            var stop = paused?.Invoke(t) == true && pausedFor < 30;
            batches.AddRange(r.Push(new TelemetryFrame
            {
                Simulator = "acc", Track = "monza", Car = "car", SessionType = session, IsDriving = !stop, Lap = lap(t), Speed = 200,
                LastLapTimeMs = lap(t) > number && t > 20.5 ? lapTime : null, InPit = pit(t), Caution = yellow?.Invoke(t) ?? false,
            }));
            _clock.Advance(TimeSpan.FromMilliseconds(20));
            if (stop) pausedFor += 0.02;
        }
        return batches.SelectMany(b => b.Laps).Single(l => l.LapNumber == number).Kind;
    }

    private static int Counted(double t) => t < 10 ? 1 : t < 20 ? 2 : 3;

    [Fact]
    public void Lap_kind_comes_from_the_pits_and_flags()
    {
        Assert.Equal("pace", KindOf("practice", Counted, _ => false));
        Assert.Equal("out", KindOf("practice", Counted, t => t is > 8 and < 12));
        Assert.Equal("in", KindOf("practice", Counted, t => t is > 18 and < 22));
        Assert.Equal("pit", KindOf("practice", Counted, t => t is > 14 and < 16));
        Assert.Equal("pit", KindOf("practice", Counted, t => t is < 12 or > 18));
        Assert.Equal("caution", KindOf("practice", Counted, _ => false, t => t is > 14 and < 16));
        Assert.Equal("in", KindOf("practice", Counted, t => t > 18, t => t is > 14 and < 16));
        Assert.Equal("pace", KindOf("practice", Counted, t => t < 8 || t > 21, t => t < 8));
    }

    [Fact]
    public void Lap_kind_is_unknown_without_evidence()
    {
        Assert.Null(KindOf("practice", Counted, _ => null));
        // The recording began in the middle of the lap.
        Assert.Null(KindOf("practice", Counted, _ => false, lapTime: 30_000));
    }

    [Fact]
    public void First_lap_of_a_race_is_the_start()
    {
        static int OneLap(double t) => t < 20 ? 1 : 2;
        Assert.Equal("start", KindOf("race", OneLap, _ => null, number: 1));
        Assert.Equal("pace", KindOf("race", Counted, _ => false));
        // Outside a race: the game counts the out lap and the first timed lap as one, and only the second is timed.
        Assert.Equal("pace", KindOf("practice", OneLap, t => t < 5, number: 1));
    }

    [Fact]
    public void Pauses_do_not_move_the_lap_kind()
    {
        Assert.Equal("out", KindOf("practice", Counted, t => t is > 8 and < 12, paused: t => t > 15));
        Assert.Equal("pace", KindOf("practice", Counted, t => t < 8, paused: t => t > 15));
    }

    [Fact]
    public void Slow_channels_are_sent_a_few_times_per_second_and_at_the_start_of_each_lap()
    {
        var r = Recorder();
        var n = 0;
        var batches = Drive(r, _ => new TelemetryFrame
        {
            Simulator = "acc", Track = "monza", Car = "car", IsDriving = true, Lap = n++ < 63 ? 1 : 2, Speed = 200,
            Extra = new Channels().G(1, 1).Fuel(40).BrakeTemp(_ => 300).Values,
        }, 120);
        batches.AddRange(r.Finish());
        var samples = batches.SelectMany(b => b.Samples).ToList();
        Assert.All(samples, s => Assert.Equal(1, s.Extra!["gLat"]));
        Assert.InRange(samples.Count(s => s.Extra!.ContainsKey("brakeTempFL")), 9, 13); // 2 s
        Assert.Equal(samples.Count(s => s.Extra!.ContainsKey("fuel")), samples.Count(s => s.Extra!.ContainsKey("brakeTempRR")));
        Assert.True(samples.First(s => s.Lap == 1).Extra!.ContainsKey("fuel"));
        Assert.True(samples.First(s => s.Lap == 2).Extra!.ContainsKey("fuel"));
    }

    [Fact]
    public void Lap_keeps_the_track_condition_and_compound_seen_at_its_end()
    {
        var r = Recorder();
        TelemetryFrame With(TelemetryFrame f, string? condition, string? compound) => new()
        {
            Simulator = f.Simulator, Track = f.Track, Car = f.Car, SessionType = f.SessionType, IsDriving = true, Lap = f.Lap,
            LastLapTimeMs = f.LastLapTimeMs, Speed = 200, TrackCondition = condition, TyreCompound = compound,
            AirTempC = condition == "dry" ? 27.14f : 0f, TrackTempC = condition == "dry" ? 27.8f : 0f,
        };
        var batches = Drive(r, _ => With(Frame(1), "wet", "wet_compound"), 30);
        batches.AddRange(Drive(r, _ => With(Frame(1), "dry", "dry_compound"), 100));
        batches.AddRange(Drive(r, _ => With(Frame(2, lastLap: 117_135), "wet", "wet_compound"), 3));
        var lap = batches.SelectMany(b => b.Laps).Single();
        Assert.Equal("dry", lap.TrackCondition);
        Assert.Equal("dry_compound", lap.TyreCompound);
        // 0 °C readings (not yet filled by the game) do not overwrite the last real temperature.
        Assert.Equal(27.1f, lap.AirTempC);
        Assert.Equal(27.8f, lap.TrackTempC);
    }

    [Fact]
    public void Final_lap_is_closed_when_the_game_publishes_its_time_without_advancing_the_lap()
    {
        var r = Recorder();
        var batches = Drive(r, _ => Frame(3, lastLap: 91_000), 100);
        batches.AddRange(Drive(r, _ => Frame(3, lastLap: 90_250), 50)); // time of lap 3 appears, lap stays 3
        batches.AddRange(Drive(r, _ => Frame(4, lastLap: 90_250), 300)); // later the counter moves: no duplicate
        batches.AddRange(r.Finish());

        var laps = batches.SelectMany(b => b.Laps).ToList();
        var lap3 = Assert.Single(laps, l => l.LapNumber == 3);
        Assert.Equal(90_250, lap3.LapTimeMs);
    }

    [Fact]
    public void Invalid_flag_left_over_from_the_garage_or_out_lap_does_not_invalidate_the_lap()
    {
        // Real ACC case: the lap counter covers garage + out lap + flying lap; the flag is set early, then cleared.
        var r = Recorder();
        var batches = Drive(r, _ => Frame(1, invalid: true), 60);
        batches.AddRange(Drive(r, _ => Frame(1, invalid: false), 200));
        batches.AddRange(Drive(r, _ => Frame(2, lastLap: 117_135, invalid: false), 3));
        var lap = batches.SelectMany(b => b.Laps).Single();
        Assert.Equal(117_135, lap.LapTimeMs);
        Assert.True(lap.IsValid);
    }

    [Fact]
    public void Flag_reset_at_the_crossing_frame_still_counts_for_the_finished_lap()
    {
        var r = Recorder();
        var batches = Drive(r, i => Frame(1, invalid: i > 20), 100);   // invalidated mid-lap, stays set
        batches.AddRange(Drive(r, _ => Frame(1, invalid: false), 2));  // game clears it just before the counter moves
        batches.AddRange(Drive(r, _ => Frame(2, lastLap: 95_000, invalid: false), 3));
        Assert.False(batches.SelectMany(b => b.Laps).Single().IsValid);
    }

    [Fact]
    public void Lap_invalidated_at_any_point_is_reported_invalid()
    {
        var r = Recorder();
        var batches = Drive(r, i => Frame(1, invalid: i > 10), 50); // games keep the flag set until the lap ends
        batches.AddRange(Drive(r, _ => Frame(2, lastLap: 90_000), 3));
        Assert.False(batches.SelectMany(b => b.Laps).Single().IsValid);
    }

    [Fact]
    public void Lap_without_a_published_time_closes_after_the_settle_delay_with_null_time()
    {
        var r = Recorder();
        var batches = Drive(r, _ => Frame(1, lastLap: 95_000), 10); // lastLap is stale from a previous lap
        batches.AddRange(Drive(r, _ => Frame(2, lastLap: 95_000), 250)); // > 3 s, value never changes
        var lap = batches.SelectMany(b => b.Laps).Single();
        Assert.Equal(1, lap.LapNumber);
        Assert.Null(lap.LapTimeMs);
    }

    [Fact]
    public void Samples_have_strictly_increasing_timestamps_and_batches_are_cut_by_age()
    {
        var r = Recorder(new RecorderOptions { MaxBatchAge = TimeSpan.FromSeconds(2) });
        var batches = new List<TelemetryBatch>();
        for (var i = 0; i < 300; i++)
        {
            batches.AddRange(r.Push(Frame(1)));
            if (i % 2 == 0) _clock.Advance(TimeSpan.FromMilliseconds(16)); // two reads in the same instant
        }

        Assert.True(batches.Count >= 1);
        var times = batches.SelectMany(b => b.Samples).Select(s => s.T).ToList();
        Assert.Equal(times.Count, times.Distinct().Count());
        Assert.True(times.Zip(times.Skip(1)).All(p => p.First < p.Second));
        Assert.All(batches, b => Assert.False(b.SessionCompleted));
        Assert.Single(batches.Select(b => b.Session.ClientSessionId).Distinct());
    }

    [Fact]
    public void Track_change_and_disconnect_close_sessions()
    {
        var r = Recorder();
        var batches = Drive(r, _ => Frame(1, track: "monza"), 10);
        batches.AddRange(Drive(r, _ => Frame(1, track: "spa"), 10));
        batches.AddRange(r.Push(null));

        var sessions = batches.Select(b => b.Session.ClientSessionId).Distinct().ToList();
        Assert.Equal(2, sessions.Count);
        Assert.Equal(2, batches.Count(b => b.SessionCompleted));
        Assert.Equal(20, batches.Sum(b => b.Samples.Count));
        Assert.False(r.HasActiveSession);
    }

    [Fact]
    public void Menus_produce_no_samples_and_long_idle_ends_the_session()
    {
        var r = Recorder(new RecorderOptions { IdleSessionTimeout = TimeSpan.FromSeconds(5) });
        var batches = Drive(r, _ => Frame(1), 10);
        batches.AddRange(Drive(r, _ => Frame(1, driving: false), 400)); // ~6.7 s in menus

        Assert.Equal(10, batches.Sum(b => b.Samples.Count));
        Assert.Contains(batches, b => b.SessionCompleted);
        Assert.False(r.HasActiveSession);
    }

    [Fact]
    public void Restarting_the_session_starts_a_new_one()
    {
        var r = Recorder();
        var batches = Drive(r, _ => Frame(3), 10);
        batches.AddRange(Drive(r, _ => Frame(1), 10));
        batches.AddRange(r.Finish());
        Assert.Equal(2, batches.Select(b => b.Session.ClientSessionId).Distinct().Count());
    }

    [Fact]
    public void Batches_serialize_to_the_v1_contract()
    {
        var r = Recorder();
        var batch = Drive(r, _ => Frame(1), 5).Concat(r.Finish()).Single();
        var json = JsonSerializer.Serialize(batch, TelemetryBatch.Json);
        Assert.Contains("\"schemaVersion\":1", json);
        Assert.Contains("\"clientSessionId\":\"acc-dev1-", json);
        Assert.Contains("\"t\":\"2026-11-26T18:00:00", json);
        Assert.DoesNotContain("\"distance\":null", json);
    }
}

public sealed class PlatformAddressTests
{
    [Theory]
    [InlineData(null, "https://simtracehub.com/")]
    [InlineData("", "https://simtracehub.com/")]
    [InlineData("http://example.com", "https://simtracehub.com/")] // plain HTTP on the internet is ignored
    [InlineData("http://localhost:5080", "http://localhost:5080/")]
    public void Sign_in_address_is_the_online_platform_unless_overridden(string? value, string expected) =>
        Assert.Equal(expected, SimTraceHub.Agent.Core.Config.PlatformAddress.ForSignIn(value));

    [Fact]
    public void Only_a_signed_out_agent_moves_to_the_sign_in_platform()
    {
        var old = new SimTraceHub.Agent.Core.Config.AgentSettings { ApiBaseUrl = "http://localhost:5080/", WebBaseUrl = "http://localhost:3000/" };
        Assert.True(old.UsePlatformIfSignedOut("https://simtracehub.com/"));
        Assert.Equal(("https://simtracehub.com/", "https://simtracehub.com/"), (old.ApiBaseUrl, old.WebBaseUrl));
        Assert.False(old.UsePlatformIfSignedOut("https://simtracehub.com/"));

        var paired = new SimTraceHub.Agent.Core.Config.AgentSettings { ApiBaseUrl = "http://localhost:5080/", DeviceId = Guid.NewGuid(), ProtectedDeviceKey = "x" };
        Assert.False(paired.UsePlatformIfSignedOut("https://simtracehub.com/"));
        Assert.Equal("http://localhost:5080/", paired.ApiBaseUrl);
    }

    [Theory]
    [InlineData("http://localhost:5080", true)]
    [InlineData("http://127.0.0.1:5080/", true)]
    [InlineData("http://192.168.10.4:5080", true)]
    [InlineData("http://10.0.0.5:5080", true)]
    [InlineData("http://172.20.1.1:5080", true)]
    [InlineData("http://meu-pc.local:5080", true)]
    [InlineData("https://api.simtracehub.com", true)]
    [InlineData("http://api.simtracehub.com", false)]
    [InlineData("http://8.8.8.8:5080", false)]
    [InlineData("http://172.32.0.1", false)]
    [InlineData("ftp://192.168.0.1", false)]
    [InlineData("not a url", false)]
    public void Http_is_only_accepted_on_this_pc_or_the_local_network(string address, bool allowed)
    {
        Assert.Equal(allowed, SimTraceHub.Agent.Core.Config.PlatformAddress.TryValidate(address, out var uri, out _));
        if (allowed) Assert.EndsWith("/", uri.ToString());
    }
}

public sealed class ConsoleAddressTests
{
    [Theory]
    [InlineData("192.168.0.20", true)]
    [InlineData(" 10.0.0.5 ", true)]
    [InlineData("172.20.1.9", true)]
    [InlineData("8.8.8.8", false)]       // internet
    [InlineData("127.0.0.1", false)]     // this PC
    [InlineData("0.0.0.0", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("192.168.20", false)]    // IPAddress would read it as 192.168.0.20
    [InlineData("192.168.10.1O", false)] // letter O
    [InlineData("192.168.10.300", false)]
    [InlineData("1.192.168.10.10", false)]
    [InlineData("192.168.10.10 192.168.10.11", false)]
    [InlineData("ps5.local", false)]
    [InlineData("fe80::1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_private_ipv4_addresses_are_accepted(string? value, bool valid) =>
        Assert.Equal(valid, SimTraceHub.Agent.Core.Config.ConsoleAddress.TryParse(value, out _));

    [Theory]
    [InlineData("192.168.10.10")]
    [InlineData("192.168.10.10.")]
    [InlineData("192,168,10,10")]
    [InlineData("192. 168. 10. 10")]
    [InlineData("192.168.010.010")]      // decimal, never octal
    [InlineData("192.168.10.10​")]  // invisible characters from a copy and paste
    [InlineData("‭192.168.10.10‬")]
    [InlineData(" 192.168.10.10 ")]
    [InlineData("IPv4: 192.168.10.10")]
    [InlineData("http://192.168.10.10/")]
    [InlineData("192.168.10.10/24")]
    [InlineData("192.168.10.10:33739")]
    public void The_address_is_found_in_what_was_typed(string value)
    {
        Assert.True(SimTraceHub.Agent.Core.Config.ConsoleAddress.TryParse(value, out var ip));
        Assert.Equal("192.168.10.10", ip.ToString());
    }
}

public sealed class BatchQueueTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sth-queue-" + Guid.NewGuid().ToString("N"));

    private static TelemetryBatch Batch() => new()
    {
        BatchId = Guid.NewGuid(),
        Session = new BatchSession { ClientSessionId = "s", Simulator = "ams2", Track = "t", Car = "c", StartedAt = DateTimeOffset.UtcNow },
        Samples = [new BatchSample { T = DateTimeOffset.UtcNow, Lap = 1, Speed = 100 }],
    };

    [Fact]
    public void Persists_in_order_with_hash_of_the_uncompressed_json()
    {
        var q = new BatchQueue(_dir);
        var a = q.Enqueue(Batch());
        var b = q.Enqueue(Batch());

        // A new instance (agent restarted) sees the same pending batches, oldest first.
        var reopened = new BatchQueue(_dir);
        var pending = reopened.Peek(10);
        Assert.Equal([a.BatchId, b.BatchId], pending.Select(p => p.BatchId));

        using var gz = new GZipStream(new MemoryStream(BatchQueue.ReadBody(pending[0])), CompressionMode.Decompress);
        using var plain = new MemoryStream();
        gz.CopyTo(plain);
        Assert.Equal(a.Sha256, Convert.ToHexStringLower(SHA256.HashData(plain.ToArray())));

        reopened.Acknowledge(pending[0]);
        reopened.Reject(pending[1], "400: bad");
        Assert.Equal(0, reopened.PendingCount);
        Assert.Equal(1, reopened.RejectedCount);
    }

    [Fact]
    public void Oldest_batches_are_dropped_beyond_the_size_limit()
    {
        var q = new BatchQueue(_dir, maxBytes: 1);
        q.Enqueue(Batch());
        q.Enqueue(Batch());
        Assert.True(q.Dropped >= 1);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }
}

internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(respond(request));
    }
}

public sealed class UploaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sth-up-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    private (Uploader, BatchQueue, StubHandler) Create(HttpStatusCode status)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent("{}") });
        var client = new PlatformClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5080/") }, "1.0.0");
        var queue = new BatchQueue(_dir);
        queue.Enqueue(new TelemetryBatch { BatchId = Guid.NewGuid(), Session = new BatchSession { ClientSessionId = "s" } });
        return (new Uploader(queue, client, () => "sth_dev_key", _log.Add), queue, handler);
    }

    [Fact]
    public async Task Accepted_batches_are_removed_and_sent_with_integrity_headers()
    {
        var (uploader, queue, handler) = Create(HttpStatusCode.Created);
        await uploader.DrainOnceAsync(CancellationToken.None);

        Assert.Equal(0, queue.PendingCount);
        var req = handler.Requests.Single();
        Assert.Equal("Device", req.Headers.Authorization!.Scheme);
        Assert.Equal(64, req.Headers.GetValues("X-Content-SHA256").Single().Length);
        Assert.Contains("gzip", req.Content!.Headers.ContentEncoding);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Transient_failures_keep_the_batch_and_back_off(HttpStatusCode status)
    {
        var (uploader, queue, _) = Create(status);
        var first = await uploader.DrainOnceAsync(CancellationToken.None);
        var second = await uploader.DrainOnceAsync(CancellationToken.None);
        Assert.Equal(1, queue.PendingCount);
        Assert.True(second > first);
    }

    [Fact]
    public async Task Unauthorized_pauses_uploads_until_paired_again()
    {
        var (uploader, queue, handler) = Create(HttpStatusCode.Unauthorized);
        await uploader.DrainOnceAsync(CancellationToken.None);
        await uploader.DrainOnceAsync(CancellationToken.None);
        Assert.True(uploader.PausedUnauthorized);
        Assert.Single(handler.Requests);
        Assert.Equal(1, queue.PendingCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, false, UploadOutcome.Accepted)]
    [InlineData(HttpStatusCode.Unauthorized, true, UploadOutcome.Unauthorized)]
    [InlineData(HttpStatusCode.BadGateway, false, UploadOutcome.RetryLater)]
    [InlineData(HttpStatusCode.NotFound, false, null)] // platform without this endpoint: says nothing about the key
    public async Task An_idle_agent_checks_that_it_is_still_connected(HttpStatusCode status, bool paused, UploadOutcome? outcome)
    {
        var (uploader, queue, handler) = Create(status);
        queue.Acknowledge(queue.Peek(1)[0]);
        Assert.Equal(Uploader.CheckInterval, await uploader.DrainOnceAsync(CancellationToken.None));
        Assert.Equal("/api/v1/devices/current", handler.Requests.Single().RequestUri!.AbsolutePath);
        Assert.Equal(paused, uploader.PausedUnauthorized);
        Assert.Equal(outcome, uploader.LastResult?.Outcome);
    }

    [Fact]
    public async Task A_late_401_for_a_replaced_key_is_ignored()
    {
        var key = "old";
        var handler = new StubHandler(_ => { key = "new"; return new HttpResponseMessage(HttpStatusCode.Unauthorized); });
        var client = new PlatformClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5080/") }, "1.0.0");
        var uploader = new Uploader(new BatchQueue(_dir), client, () => key, _log.Add);
        await uploader.DrainOnceAsync(CancellationToken.None);
        Assert.False(uploader.PausedUnauthorized);
    }

    [Fact]
    public async Task Rejected_batches_are_set_aside()
    {
        var (uploader, queue, _) = Create(HttpStatusCode.Conflict);
        await uploader.DrainOnceAsync(CancellationToken.None);
        Assert.Equal(0, queue.PendingCount);
        Assert.Equal(1, queue.RejectedCount);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }
}

/// <summary>
/// End to end against a running SimTraceHub API (set AGENT_E2E_API, e.g. http://api:8080/ inside the compose network):
/// pair → record synthetic AMS2-like frames → queue → upload → verify the session through the user API.
/// </summary>
public sealed class EndToEndTests : IDisposable
{
    private static readonly string? Api = Environment.GetEnvironmentVariable("AGENT_E2E_API");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sth-e2e-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Agent_pipeline_delivers_a_session_to_the_platform()
    {
        if (string.IsNullOrEmpty(Api)) return; // only in the e2e environment

        using var http = new HttpClient { BaseAddress = new Uri(Api) };
        var email = $"agent-e2e-{Guid.NewGuid():N}@example.test";
        var reg = await http.PostAsJsonAsync("api/v1/auth/register", new { email, password = "AgentE2e12345", displayName = "Agent E2E" });
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);

        var client = new PlatformClient(http, "0.1.0-test");
        var pairing = await client.PairAsync(email, "AgentE2e12345", "E2E Rig", CancellationToken.None);
        Assert.StartsWith("sth_dev_", pairing.DeviceKey);

        var clock = new FakeClock(DateTimeOffset.UtcNow.AddMinutes(-10));
        var recorder = new SessionRecorder(new RecorderOptions(), () => clock.Now, "e2e");
        var queue = new BatchQueue(_dir);
        for (var lap = 1; lap <= 3; lap++)
        {
            for (var i = 0; i < 300; i++)
            {
                foreach (var b in recorder.Push(new TelemetryFrame
                         {
                             Simulator = "ams2", Track = "e2e-test-track", Car = "e2e-test-car", SessionType = "practice", IsDriving = true,
                             Lap = lap, LastLapTimeMs = lap > 1 ? 30_000 + lap * 100 : null, Distance = i * 10f, Speed = 150 + i % 50,
                             Throttle = 0.7f, Brake = 0f, Gear = 4, Rpm = 6000, CurrentLapSectorsMs = i > 150 ? [10_000] : null,
                         }))
                    queue.Enqueue(b);
                clock.Advance(TimeSpan.FromMilliseconds(100));
            }
        }
        foreach (var b in recorder.Finish()) queue.Enqueue(b);

        var uploader = new Uploader(queue, client, () => pairing.DeviceKey, _ => { });
        await uploader.DrainOnceAsync(CancellationToken.None);
        Assert.Equal(0, queue.PendingCount);
        Assert.Equal(0, queue.RejectedCount);

        var login = await (await http.PostAsJsonAsync("api/v1/auth/login", new { email, password = "AgentE2e12345" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        using var user = new HttpClient { BaseAddress = new Uri(Api) };
        user.DefaultRequestHeaders.Authorization = new("Bearer", login.GetProperty("accessToken").GetString());
        var sessions = await user.GetFromJsonAsync<JsonElement>("api/v1/sessions");
        Assert.Equal(1, sessions.GetProperty("totalCount").GetInt32());
        var session = sessions.GetProperty("items")[0];
        Assert.Equal("ams2", session.GetProperty("simulator").GetProperty("code").GetString());
        Assert.Equal("completed", session.GetProperty("status").GetString());

        var laps = await user.GetFromJsonAsync<JsonElement>($"api/v1/sessions/{session.GetProperty("id").GetString()}/laps");
        var timed = laps.EnumerateArray().Where(l => l.GetProperty("lapTimeMs").ValueKind == JsonValueKind.Number).ToList();
        Assert.Equal(2, timed.Count);
        Assert.Equal(30_200, timed[0].GetProperty("lapTimeMs").GetInt32());
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }
}
