using SimTraceHub.Application.Analytics;
using SimTraceHub.Application.Comparison;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Devices;
using SimTraceHub.Application.Identity;
using SimTraceHub.Application.Ingestion;
using SimTraceHub.Application.Telemetry;
using SimTraceHub.Domain.Common;
using SimTraceHub.Domain.Devices;
using SimTraceHub.Domain.Identity;
using SimTraceHub.Domain.Ingestion;
using SimTraceHub.Domain.Sessions;
using SimTraceHub.Domain.Subscriptions;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Tests.Unit;

public sealed class IdentityRulesTests
{
    [Theory]
    [InlineData("short1", false)]
    [InlineData("onlyletterslong", false)]
    [InlineData("1234567890123", false)]
    [InlineData("GoodPassword1", true)]
    public void Password_policy(string password, bool valid) => Assert.Equal(valid, PasswordPolicy.Check(password) is null);

    [Theory]
    [InlineData("driver@example.com", true)]
    [InlineData("not-an-email", false)]
    [InlineData("", false)]
    [InlineData("Name <a@b.com>", false)]
    public void Email_validation(string email, bool valid) => Assert.Equal(valid, AuthService.IsValidEmail(email));

    [Fact]
    public void Email_is_normalized_for_uniqueness() =>
        Assert.Equal(User.NormalizeEmail(" Driver@Example.COM "), User.NormalizeEmail("driver@example.com"));

    [Fact]
    public void Display_name_is_validated()
    {
        Assert.Throws<DomainException>(() => User.Create("a@b.com", "x", "hash"));
        Assert.Equal("Ayrton", User.Create("a@b.com", "  Ayrton ", "hash").DisplayName);
    }

    [Fact]
    public void Refresh_token_revocation_is_idempotent()
    {
        var now = DateTime.UtcNow;
        var token = RefreshToken.Issue(Guid.NewGuid(), "hash", Guid.NewGuid(), now, TimeSpan.FromDays(1));
        Assert.False(token.IsExpired(now));
        token.Revoke(now, "rotated");
        token.Revoke(now.AddMinutes(1), "logout");
        Assert.Equal("rotated", token.RevokedReason);
        Assert.True(token.IsExpired(now.AddDays(2)));
    }
}

public sealed class DeviceRulesTests
{
    [Fact]
    public void Generated_keys_parse_back_to_their_prefix()
    {
        var (key, prefix, hash) = DeviceKey.Generate();
        Assert.StartsWith(DeviceKey.Scheme, key);
        Assert.True(DeviceKey.TryGetPrefix(key, out var parsed));
        Assert.Equal(prefix, parsed);
        Assert.Equal(Secrets.Sha256Hex(key), hash);
        Assert.NotEqual(key, DeviceKey.Generate().Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer abc")]
    [InlineData("sth_dev_short_secret")]
    public void Malformed_keys_are_rejected(string? key) => Assert.False(DeviceKey.TryGetPrefix(key, out _));

    [Fact]
    public void Touch_is_throttled_to_one_write_per_minute()
    {
        var device = Device.Register(Guid.NewGuid(), "Rig", "1.0", "windows", "prefix", "hash");
        var t0 = DateTime.UtcNow;
        Assert.True(device.Touch(t0, null));
        Assert.False(device.Touch(t0.AddSeconds(30), null));
        Assert.True(device.Touch(t0.AddSeconds(30), "1.1"));
        Assert.True(device.Touch(t0.AddMinutes(2), null));
    }

    [Fact]
    public void Revoked_device_is_inactive()
    {
        var device = Device.Register(Guid.NewGuid(), "Rig", null, null, "prefix", "hash");
        device.Revoke(DateTime.UtcNow);
        Assert.False(device.IsActive);
        Assert.Equal(DeviceStatus.Revoked, device.Status);
    }
}

public sealed class SessionAndBatchRulesTests
{
    [Fact]
    public void Lap_timing_updates_are_partial()
    {
        var lap = Lap.Create(Guid.NewGuid(), Guid.NewGuid(), 3);
        lap.UpdateTiming(90_000, null, null, [30_000, 30_000, 30_000]);
        lap.UpdateTiming(null, false, null, null);
        Assert.Equal(90_000, lap.LapTimeMs);
        Assert.False(lap.IsValid);
        Assert.Equal(3, lap.SectorTimesMs.Length);
        Assert.Throws<DomainException>(() => lap.UpdateTiming(-1, null, null, null));
    }

    [Fact]
    public void Sectors_that_do_not_add_up_to_the_lap_time_are_discarded()
    {
        // Real case: ACC lap of 1:57.135 received with splits from the out lap.
        var lap = Lap.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        lap.UpdateTiming(117_135, true, null, [59_281, 103_386, 32_650, 79_545]);
        Assert.Empty(lap.SectorTimesMs);

        // Sectors arriving before the lap time are kept until the time is known, then checked.
        var pending = Lap.Create(Guid.NewGuid(), Guid.NewGuid(), 2);
        pending.UpdateTiming(null, null, null, [109_655, 155_797]);
        Assert.Equal(2, pending.SectorTimesMs.Length);
        pending.UpdateTiming(187_562, false, null, null);
        Assert.Empty(pending.SectorTimesMs);

        // Rounding of a few milliseconds is accepted.
        var rounded = Lap.Create(Guid.NewGuid(), Guid.NewGuid(), 3);
        rounded.UpdateTiming(90_002, true, null, [30_000, 30_000, 30_000]);
        Assert.Equal(3, rounded.SectorTimesMs.Length);
    }

    [Fact]
    public void Lap_telemetry_is_trimmed_to_the_timed_part()
    {
        var t0 = new DateTime(2026, 11, 26, 23, 25, 0, DateTimeKind.Utc);
        // 254 s of samples (pit exit + out lap + timed lap) for a 117.135 s lap.
        var rows = Enumerable.Range(0, 255).Select(i => new TelemetrySample { Time = t0.AddSeconds(i) }).ToList();
        var trimmed = TelemetryQueryService.TrimToLapTime(rows, 117_135);
        Assert.Equal(118, trimmed.Count);
        Assert.True(trimmed[^1].Time - trimmed[0].Time <= TimeSpan.FromMilliseconds(117_135));

        // A normal lap (span close to the lap time) and an untimed lap are left as they are.
        Assert.Equal(255, TelemetryQueryService.TrimToLapTime(rows, 253_500).Count);
        Assert.Equal(255, TelemetryQueryService.TrimToLapTime(rows, null).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(150)]
    public void A_pause_does_not_cut_the_lap(int pauseSeconds)
    {
        // 1.2 s after the line the game is paused; then the rest of a 100 s lap. 60 Hz, with or without an out lap before it.
        var t0 = new DateTime(2026, 11, 29, 22, 0, 0, DateTimeKind.Utc);
        TelemetrySample At(double s) => new() { Time = t0.AddSeconds(s >= 1.2 ? s + pauseSeconds : s) };
        var lap = Enumerable.Range(0, 6001).Select(i => At(i / 60.0)).ToList();
        Assert.Equal(6001, TelemetryQueryService.TrimToLapTime(lap, 100_000).Count);

        var withOutLap = Enumerable.Range(-1800, 1800).Select(i => At(i / 60.0)).Concat(lap).ToList();
        var trimmed = TelemetryQueryService.TrimToLapTime(withOutLap, 100_000);
        Assert.InRange(trimmed.Count, 5995, 6003);
        Assert.InRange((trimmed[0].Time - t0).TotalSeconds, -0.1, 0.1);
    }

    [Fact]
    public void Steer_input_is_read_from_the_extra_channels()
    {
        Assert.Equal(-0.383f, TelemetryChannels.Read(new TelemetrySample { Extra = "{\"tyresOut\":0,\"steerInput\":-0.383}" }, TelemetryChannels.SteerInput));
        Assert.Null(TelemetryChannels.Read(new TelemetrySample { Extra = "{\"tyresOut\":0}" }, TelemetryChannels.SteerInput));
        Assert.Null(TelemetryChannels.Read(new TelemetrySample(), TelemetryChannels.SteerInput));
    }

    [Fact]
    public void Lap_conditions_accept_dry_or_wet_and_keep_known_values()
    {
        var lap = Lap.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        lap.UpdateConditions("Wet", "wet_compound");
        lap.UpdateConditions(null, " ");
        Assert.Equal(("wet", "wet_compound"), (lap.TrackCondition, lap.TyreCompound));
        Assert.Throws<DomainException>(() => lap.UpdateConditions("snow", null));
        Assert.Throws<DomainException>(() => lap.UpdateConditions(null, new string('x', 41)));
        lap.UpdateConditions(null, null, 27.14f, 27.8f);
        Assert.Equal((27.1f, 27.8f), (lap.AirTempC, lap.TrackTempC));
        Assert.Throws<DomainException>(() => lap.UpdateConditions(null, null, 400f, null));
    }

    [Fact]
    public void Lap_kind_is_one_of_the_known_ones_and_null_keeps_it()
    {
        var lap = Lap.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        lap.UpdateKind("out");
        lap.UpdateKind(null);
        Assert.Equal("out", lap.Kind);
        Assert.Throws<DomainException>(() => lap.UpdateKind("fast"));
    }

    [Fact]
    public void Trend_is_the_slope_by_lap_number_and_needs_enough_laps()
    {
        Assert.Null(AnalyticsService.Trend([(1, 90_000), (2, 90_100), (3, 90_200), (4, 90_300)]));
        Assert.Equal(100, AnalyticsService.Trend([(1, 90_000), (2, 90_100), (3, 90_200), (5, 90_400), (9, 90_800)])!.Value, 6);
        Assert.Equal(-50, AnalyticsService.Trend([(1, 90_200), (2, 90_150), (3, 90_100), (4, 90_050), (5, 90_000)])!.Value, 6);
    }

    [Fact]
    public void Progress_summary_uses_clean_pace_laps_and_clean_sectors()
    {
        ProgressService.LapRow Row(int n, int ms, bool valid = true, string? kind = "pace", int[]? sectors = null, string? cond = "dry") =>
            new(n, ms, valid, kind, sectors ?? [], cond);
        var p = ProgressService.Summarize(Guid.NewGuid(), DateTime.UtcNow, "practice",
        [
            Row(1, 75_000, kind: "out", sectors: [25_000, 25_000, 25_000]),
            Row(2, 60_000, sectors: [20_000, 21_000, 19_000]),
            Row(3, 62_000, kind: null, sectors: [19_500, 22_000, 20_500]),
            Row(4, 58_000, valid: false, sectors: [18_000, 20_000, 20_000], cond: "wet"),
        ]);
        Assert.Equal((4, 3, 60_000, 2, 2, 61_000), (p.TimedLaps, p.ValidLaps, p.BestLapMs!.Value, p.BestLapNumber!.Value, p.PaceLaps, p.PaceAverageMs!.Value));
        Assert.Equal(1414.2, p.ConsistencyStdDevMs!.Value, 1);
        Assert.Equal([19_500, 21_000, 19_000], p.SectorBestMs);
        Assert.Equal(59_500, p.OptimalLapMs);
        Assert.Equal("mixed", p.TrackCondition);

        var none = ProgressService.Summarize(Guid.NewGuid(), DateTime.UtcNow, null, [Row(1, 70_000, valid: false, cond: null)]);
        Assert.Null(none.BestLapNumber);
        Assert.Equal((null, null, null, null), (none.BestLapMs, none.PaceAverageMs, none.ConsistencyStdDevMs, none.TrackCondition));
    }

    [Fact]
    public void Session_window_grows_with_new_data()
    {
        var start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var s = RaceSession.Start(Guid.NewGuid(), Guid.NewGuid(), "c1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Race", start);
        s.ExtendWindow(start.AddSeconds(-5), start.AddMinutes(1));
        s.ExtendWindow(start.AddMinutes(1), start.AddMinutes(3));
        Assert.Equal(start.AddSeconds(-5), s.StartedAt);
        Assert.Equal(185_000, s.DurationMs);
        Assert.Equal("race", s.SessionType);
    }

    [Fact]
    public void Batch_fails_permanently_after_max_attempts_and_can_be_reprocessed()
    {
        var b = IngestionBatch.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(), 1, 1, 0, "sha", 10, DateTime.UtcNow);
        for (var i = 0; i < IngestionBatch.MaxAttempts - 1; i++) b.MarkAttemptFailed("boom");
        Assert.Equal(IngestionBatchStatus.Persisted, b.Status);
        b.MarkAttemptFailed("boom");
        Assert.Equal(IngestionBatchStatus.Failed, b.Status);
        b.RequestReprocess();
        Assert.Equal(IngestionBatchStatus.Persisted, b.Status);
        Assert.Equal(0, b.Attempts);
    }

    [Fact]
    public void Inactive_subscription_falls_back_to_free()
    {
        var sub = Subscription.StartFree(Guid.NewGuid(), DateTime.UtcNow);
        Assert.Equal(PlanCode.Free, sub.EffectivePlan(DateTime.UtcNow).Code);
        Assert.Equal(PlanCatalog.Free.MaxDevices, sub.EffectivePlan(DateTime.UtcNow).MaxDevices);
    }
}

public sealed class IngestionValidationTests
{
    private static readonly IngestionOptions Options = new();
    private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static TelemetryBatchV1 ValidBatch() => new()
    {
        BatchId = Guid.NewGuid(),
        SchemaVersion = 1,
        Session = new BatchSessionV1
        {
            ClientSessionId = "s1", Simulator = "sim", Track = "track", Car = "car", StartedAt = Now.AddMinutes(-5),
        },
        Samples = [new BatchSampleV1 { T = Now.AddMinutes(-1), Lap = 1, Speed = 100, Throttle = 0.5f, Brake = 0, Gear = 3 }],
    };

    [Fact]
    public void Valid_batch_passes() => IngestionValidator.Validate(ValidBatch(), Options, Now);

    [Fact]
    public void Missing_batch_id_and_session_are_reported_together()
    {
        var b = ValidBatch();
        b.BatchId = Guid.Empty;
        b.Session = null;
        var ex = Assert.Throws<ValidationException>(() => IngestionValidator.Validate(b, Options, Now));
        Assert.Contains("batchId", ex.Errors.Keys);
        Assert.Contains("session", ex.Errors.Keys);
    }

    [Theory]
    [InlineData(1.5f, null, null)]
    [InlineData(null, -0.1f, null)]
    [InlineData(null, null, (short)20)]
    public void Out_of_range_channels_are_rejected(float? throttle, float? brake, short? gear)
    {
        var b = ValidBatch();
        b.Samples![0].Throttle = throttle ?? 0.5f;
        b.Samples[0].Brake = brake ?? 0f;
        b.Samples[0].Gear = gear ?? 3;
        Assert.Throws<ValidationException>(() => IngestionValidator.Validate(b, Options, Now));
    }

    [Fact]
    public void Samples_from_the_future_are_rejected()
    {
        var b = ValidBatch();
        b.Samples![0].T = Now.AddHours(1);
        Assert.Throws<ValidationException>(() => IngestionValidator.Validate(b, Options, Now));
    }

    [Fact]
    public void Oversized_batches_are_rejected()
    {
        var b = ValidBatch();
        var opts = new IngestionOptions { MaxSamplesPerBatch = 2 };
        b.Samples = Enumerable.Range(0, 3).Select(i => new BatchSampleV1 { T = Now.AddSeconds(-i), Lap = 1 }).ToList();
        Assert.Throws<ValidationException>(() => IngestionValidator.Validate(b, opts, Now));
    }
}

public sealed class AnalyticsMathTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);

    [Fact]
    public void Streak_counts_consecutive_days_up_to_today()
    {
        var s = AnalyticsService.ComputeStreak([Today, Today.AddDays(-1), Today.AddDays(-2), Today.AddDays(-5)], Today);
        Assert.Equal(3, s.CurrentDays);
        Assert.Equal(3, s.LongestDays);
        Assert.True(s.DrivenToday);
    }

    [Fact]
    public void Streak_stays_alive_until_the_end_of_today()
    {
        var s = AnalyticsService.ComputeStreak([Today.AddDays(-1), Today.AddDays(-2)], Today);
        Assert.Equal(2, s.CurrentDays);
        Assert.False(s.DrivenToday);
    }

    [Fact]
    public void Streak_breaks_after_a_missed_day_but_keeps_the_record()
    {
        var days = Enumerable.Range(10, 6).Select(i => Today.AddDays(-i)).ToList(); // 6-day run long ago
        var s = AnalyticsService.ComputeStreak(days, Today);
        Assert.Equal(0, s.CurrentDays);
        Assert.Equal(6, s.LongestDays);
        Assert.Equal(new StreakDto(0, 0, false), AnalyticsService.ComputeStreak([], Today));
    }

    [Fact]
    public void Unknown_time_zones_fall_back_to_utc()
    {
        Assert.Equal(TimeZoneInfo.Utc, AnalyticsService.ResolveTimeZone("Not/AZone"));
        Assert.Equal(TimeZoneInfo.Utc, AnalyticsService.ResolveTimeZone(null));
        Assert.NotEqual(TimeZoneInfo.Utc, AnalyticsService.ResolveTimeZone("America/Sao_Paulo"));
    }

    [Fact]
    public void Standard_deviation_needs_two_laps() => Assert.Null(AnalyticsService.StdDev([90_000]));

    [Fact]
    public void Standard_deviation_of_identical_laps_is_zero() => Assert.Equal(0, AnalyticsService.StdDev([90_000, 90_000, 90_000]));

    [Fact]
    public void Standard_deviation_sample() => Assert.Equal(1000, AnalyticsService.StdDev([89_000, 90_000, 91_000])!.Value, 3);

    [Fact]
    public void Trace_is_resampled_on_a_distance_grid()
    {
        var t0 = DateTime.UtcNow;
        var samples = Enumerable.Range(0, 11).Select(i => new TelemetrySample
        {
            Time = t0.AddMilliseconds(i * 100), DistanceMeters = i * 10, SpeedKph = i,
        }).ToList();

        var trace = ComparisonService.BuildTrace(Guid.NewGuid(), samples, [TelemetryChannels.Speed], byDistance: true, points: 6);

        Assert.Equal(new[] { 0f, 20f, 40f, 60f, 80f, 100f }, trace.X);
        Assert.Equal(new float?[] { 0f, 2f, 4f, 6f, 8f, 10f }, trace.Channels[TelemetryChannels.Speed]);
    }
}
