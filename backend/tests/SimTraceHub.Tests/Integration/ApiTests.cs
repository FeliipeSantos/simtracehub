using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SimTraceHub.Application.Analytics;
using SimTraceHub.Application.Catalog;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Comparison;
using SimTraceHub.Application.Devices;
using SimTraceHub.Application.Identity;
using SimTraceHub.Application.Ingestion;
using SimTraceHub.Application.Sessions;
using static SimTraceHub.Tests.Integration.ApiFixture;

namespace SimTraceHub.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class AuthTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Consistency_only_counts_pace_laps()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var batch = ApiFixture.Batch(laps: 5, samplesPerLap: 5);
        string?[] kinds = ["start", "pace", "pace", null, "in"];
        int[] times = [75_000, 60_000, 61_000, 62_000, 80_000];
        for (var i = 0; i < 5; i++) (batch.Laps![i].Kind, batch.Laps[i].LapTimeMs, batch.Laps[i].SectorTimesMs) = (kinds[i], times[i], null);
        var res = await device.PostAsync("/api/v1/ingestion/batches", ApiFixture.JsonBody(batch, out _));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!.SessionId;

        var detail = (await user.GetFromJsonAsync<SessionDetailDto>($"/api/v1/sessions/{id}", Json))!;
        Assert.Equal(kinds, detail.Laps.OrderBy(l => l.LapNumber).Select(l => l.Kind));
        var a = (await user.GetFromJsonAsync<SessionAnalyticsDto>($"/api/v1/analytics/sessions/{id}", Json))!;
        Assert.Equal((5, 3, 1, 61_000, 1000.0), (a.ValidLaps, a.PaceLaps, a.UnknownKindLaps, a.PaceAverageMs!.Value, a.ConsistencyStdDevMs!.Value));
        Assert.Null(a.PaceTrendMsPerLap);

        batch = ApiFixture.Batch(laps: 1);
        batch.Laps![0].Kind = "fast";
        res = await device.PostAsync("/api/v1/ingestion/batches", ApiFixture.JsonBody(batch, out _));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [IntegrationFact]
    public async Task Progress_follows_the_sessions_of_a_track_and_car()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        // Three sessions on the same track and car, best laps 61.0 s, 60.5 s and 60.8 s; the second one is a new record.
        int[] firstLap = [61_000, 60_500, 60_800];
        for (var k = 0; k < 3; k++)
        {
            var b = ApiFixture.Batch(laps: 3, samplesPerLap: 5, start: DateTime.UtcNow.AddDays(k - 5));
            for (var i = 0; i < 3; i++) (b.Laps![i].LapTimeMs, b.Laps[i].SectorTimesMs, b.Laps[i].Kind) = (firstLap[k] + i * 1000, null, "pace");
            b.SessionCompleted = true;
            Assert.Equal(HttpStatusCode.Created, (await device.PostAsync("/api/v1/ingestion/batches", ApiFixture.JsonBody(b, out _))).StatusCode);
        }
        // Someone else on the same track and car does not count.
        var (other, _) = await api.NewUserAsync();
        var (otherDevice, _) = await api.NewDeviceAsync(other);
        await otherDevice.PostAsync("/api/v1/ingestion/batches", ApiFixture.JsonBody(ApiFixture.Batch(laps: 2, samplesPerLap: 5), out _));

        var combos = (await user.GetFromJsonAsync<List<ProgressComboDto>>("/api/v1/analytics/progress/combos", Json))!;
        var combo = Assert.Single(combos);
        Assert.Equal((3, 60_500), (combo.Sessions, combo.BestLapMs!.Value));

        var p = (await user.GetFromJsonAsync<ProgressDto>($"/api/v1/analytics/progress?track={combo.Track.Id}&car={combo.Car.Id}", Json))!;
        Assert.Equal(firstLap, p.Sessions.Select(s => s.BestLapMs!.Value));
        Assert.Equal([true, true, false], p.Sessions.Select(s => s.IsRecord));
        Assert.Equal((62_000, 1000.0, "dry"), (p.Sessions[0].PaceAverageMs!.Value, p.Sessions[0].ConsistencyStdDevMs!.Value, p.Sessions[0].TrackCondition));

        Assert.Equal(HttpStatusCode.NotFound,
            (await other.GetAsync($"/api/v1/analytics/progress?track={combo.Track.Id}&car={Guid.NewGuid()}")).StatusCode);
    }

    [IntegrationFact]
    public async Task Register_login_and_me()
    {
        var client = api.Client();
        var email = $"a{Guid.NewGuid():N}@example.test";
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Password12345", "Driver One", "br"));
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email.ToUpperInvariant(), "Password12345"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var auth = (await login.Content.ReadFromJsonAsync<AuthResult>(Json))!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var me = await client.GetFromJsonAsync<UserDto>("/api/v1/users/me", Json);
        Assert.Equal(email, me!.Email);
        Assert.Equal("Driver One", me.DisplayName);
        Assert.Equal("BR", me.Country);
    }

    [IntegrationFact]
    public async Task Invalid_registrations_and_credentials_are_rejected()
    {
        var client = api.Client();
        var email = $"b{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "weak", "Driver"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Password12345", "Driver", "Brasil"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Password12345", "Driver"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Password12345", "Driver"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "WrongPassword1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("nobody@example.test", "WrongPassword1"))).StatusCode);
    }

    [IntegrationFact]
    public async Task Refresh_tokens_rotate_and_reuse_revokes_the_family()
    {
        var (client, auth) = await api.NewUserAsync();

        var first = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var rotated = (await first.Content.ReadFromJsonAsync<AuthResult>(Json))!;
        Assert.NotEqual(auth.RefreshToken, rotated.RefreshToken);

        // Replaying the old token (theft scenario) fails and kills the newer one too.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(auth.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(rotated.RefreshToken))).StatusCode);
    }

    [IntegrationFact]
    public async Task Logout_and_password_change_revoke_refresh_tokens()
    {
        var (client, auth) = await api.NewUserAsync();
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/logout", new LogoutRequest(auth.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(auth.RefreshToken))).StatusCode);

        var (client2, auth2) = await api.NewUserAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await client2.PostAsJsonAsync("/api/v1/users/me/password",
            new ChangePasswordRequest("not-the-password", "NewPassword123"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client2.PostAsJsonAsync("/api/v1/users/me/password",
            new ChangePasswordRequest("IntegrationTest123", "NewPassword123"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client2.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(auth2.RefreshToken))).StatusCode);
    }

    [IntegrationFact]
    public async Task Protected_endpoints_require_the_right_credential()
    {
        var anonymous = api.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/v1/ingestion/batches", RawJson("{}"))).StatusCode);

        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);

        // A user token cannot upload telemetry, and a device key cannot read the web API.
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.PostAsync("/api/v1/ingestion/batches", RawJson("{}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.GetAsync("/api/v1/sessions")).StatusCode);

        var forged = api.Client();
        forged.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Device", "sth_dev_aaaaaaaaaaaa_forged");
        Assert.Equal(HttpStatusCode.Unauthorized, (await forged.PostAsync("/api/v1/ingestion/batches", RawJson("{}"))).StatusCode);
    }
}

[Collection(ApiCollection.Name)]
public sealed class DeviceTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Devices_are_listed_limited_by_plan_and_revocable()
    {
        var (user, _) = await api.NewUserAsync();
        var (device1, reg1) = await api.NewDeviceAsync(user);
        await api.NewDeviceAsync(user);

        // Free plan: 2 active devices.
        var third = await user.PostAsJsonAsync("/api/v1/devices/register", new RegisterDeviceRequest("Third", null, null));
        Assert.Equal(HttpStatusCode.Forbidden, third.StatusCode);

        var list = await user.GetFromJsonAsync<List<DeviceDto>>("/api/v1/devices", Json);
        Assert.Equal(2, list!.Count);
        Assert.DoesNotContain(list, d => d.KeyPrefix.Length == 0);

        var revoke = await user.PostAsync($"/api/v1/devices/{reg1.Device.Id}/revoke", null);
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var res = await device1.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(), out _));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}

[Collection(ApiCollection.Name)]
public sealed class IngestionTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Batch_is_persisted_and_processed()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var batch = Batch(laps: 2, samplesPerLap: 40);

        var content = JsonBody(batch, out var sha, gzip: true);
        var res = await device.PostAsync("/api/v1/ingestion/batches", WithSha(content, sha));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var receipt = (await res.Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        Assert.Equal(80, receipt.SamplesInserted);
        Assert.Equal("persisted", receipt.Status);
        Assert.Equal(80, await api.ScalarAsync("select count(*) from telemetry_samples where session_id = @p0", receipt.SessionId));

        await api.RunWorkerAsync();

        var status = await device.GetFromJsonAsync<IngestionReceiptDto>($"/api/v1/ingestion/batches/{batch.BatchId}", Json);
        Assert.Equal("processed", status!.Status);

        var detail = await user.GetFromJsonAsync<SessionDetailDto>($"/api/v1/sessions/{receipt.SessionId}", Json);
        Assert.Equal(2, detail!.Laps.Count);
        Assert.Equal(60_500, detail.Session.BestLapMs);
        Assert.Equal(60_500 + 61_000, detail.Session.ActiveTimeMs);
        var listed = await user.GetFromJsonAsync<PagedResult<SessionSummaryDto>>("/api/v1/sessions", Json);
        Assert.Equal(60_500 + 61_000, listed!.Items.Single().ActiveTimeMs);
        Assert.All(detail.Laps, l => Assert.Equal(40, l.Result!.SampleCount));
        Assert.All(detail.Laps, l => Assert.Equal(("dry", "dry_compound", 27.1f, 27.8f), (l.TrackCondition, l.TyreCompound, l.AirTempC, l.TrackTempC)));

        var analytics = await user.GetFromJsonAsync<SessionAnalyticsDto>($"/api/v1/analytics/sessions/{receipt.SessionId}", Json);
        Assert.Equal(61_000 - 60_500, analytics!.Laps.Single(l => l.LapNumber == 2).DeltaToBestMs);
        // Best sectors: 20 000 + 20 000 + min(20 500, 21 000)
        Assert.Equal(60_500, analytics.OptimalLapMs);
        Assert.NotNull(analytics.MaxSpeedKph);

        var dashboard = await user.GetFromJsonAsync<DashboardDto>("/api/v1/analytics/dashboard", Json);
        Assert.Equal(1, dashboard!.Totals.Sessions);
        Assert.Equal(2, dashboard.Totals.Laps);
        Assert.Single(dashboard.PersonalBests);

        Assert.Equal(60_500, analytics.PersonalBestMs);
        var board = (await user.GetFromJsonAsync<List<LeaderboardEntryDto>>("/api/v1/analytics/leaderboards", Json))!;
        var entry = Assert.Single(board);
        Assert.Equal(60_500, entry.LapTimeMs);
        Assert.Equal(analytics.PersonalBestLapId, entry.LapId);
        Assert.Equal(2, entry.ValidLaps);
        Assert.Equal(3, entry.SectorTimesMs.Length);
        Assert.Empty((await user.GetFromJsonAsync<List<LeaderboardEntryDto>>("/api/v1/analytics/leaderboards?simulator=none", Json))!);

        // Deleting the best lap removes its samples and recomputes the session.
        var bestLap = detail.Laps.Single(l => l.LapNumber == 1);
        Assert.Equal(HttpStatusCode.NoContent, (await user.DeleteAsync($"/api/v1/laps/{bestLap.Id}")).StatusCode);
        var after = await user.GetFromJsonAsync<SessionDetailDto>($"/api/v1/sessions/{receipt.SessionId}", Json);
        Assert.Equal(2, after!.Laps.Single().LapNumber);
        Assert.Equal(1, after.Session.LapCount);
        Assert.Equal(61_000, after.Session.BestLapMs);
        Assert.Equal(0, await api.ScalarAsync("select count(*) from telemetry_samples where session_id = @p0 and lap_number = 1", receipt.SessionId));
        Assert.Equal(0, await api.ScalarAsync("select count(*) from packed_lap_telemetry where session_id = @p0 and lap_number = 1", receipt.SessionId));
        // Lap 2 is finished, so its samples live packed (one compressed blob) rather than as raw rows.
        Assert.Equal(40, await api.ScalarAsync("select sample_count from packed_lap_telemetry where session_id = @p0 and lap_number = 2", receipt.SessionId));
        Assert.Equal(HttpStatusCode.NotFound, (await user.DeleteAsync($"/api/v1/laps/{bestLap.Id}")).StatusCode);

        // Someone else cannot delete the session; deleting its last timed lap removes it with everything in it.
        var (stranger, _) = await api.NewUserAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/v1/sessions/{receipt.SessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/v1/laps/{after.Laps.Single().Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await user.DeleteAsync($"/api/v1/laps/{after.Laps.Single().Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync($"/api/v1/sessions/{receipt.SessionId}")).StatusCode);
        foreach (var table in new[] { "laps", "packed_lap_telemetry", "telemetry_samples", "ingestion_batches" })
            Assert.Equal(0, await api.ScalarAsync($"select count(*) from {table} where session_id = @p0", receipt.SessionId));
        Assert.Empty((await user.GetFromJsonAsync<PagedResult<SessionSummaryDto>>("/api/v1/sessions", Json))!.Items);
        Assert.Equal(HttpStatusCode.NotFound, (await user.DeleteAsync($"/api/v1/sessions/{receipt.SessionId}")).StatusCode);
    }

    [IntegrationFact]
    public async Task Retrying_a_batch_is_idempotent()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var batch = Batch();

        var first = await device.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _));
        var second = await device.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var r1 = (await first.Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        var r2 = (await second.Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        Assert.True(r2.Duplicate);
        Assert.Equal(r1.SessionId, r2.SessionId);
        Assert.Equal(100, await api.ScalarAsync("select count(*) from telemetry_samples where session_id = @p0", r1.SessionId));
        Assert.Equal(1, await api.ScalarAsync("select count(*) from ingestion_batches where client_batch_id = @p0", batch.BatchId));
    }

    [IntegrationFact]
    public async Task Concurrent_retries_store_the_batch_once()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var batch = Batch();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(i => device.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _))));

        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, r.StatusCode.ToString()));
        Assert.Equal(1, await api.ScalarAsync("select count(*) from ingestion_batches where client_batch_id = @p0", batch.BatchId));
        var sessionId = (await responses[0].Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!.SessionId;
        Assert.Equal(100, await api.ScalarAsync("select count(*) from telemetry_samples where session_id = @p0", sessionId));
        Assert.Equal(1, await api.ScalarAsync("select count(*) from sessions where id = @p0", sessionId));
    }

    [IntegrationFact]
    public async Task Reusing_a_batch_id_with_other_content_is_a_conflict()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var batch = Batch();
        Assert.Equal(HttpStatusCode.Created, (await device.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _))).StatusCode);

        batch.SessionCompleted = true;
        Assert.Equal(HttpStatusCode.Conflict, (await device.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _))).StatusCode);
    }

    [IntegrationFact]
    public async Task Overlapping_batches_do_not_duplicate_samples()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var start = DateTime.UtcNow.AddMinutes(-20);
        var a = Batch("same-session", laps: 1, samplesPerLap: 30, start: start);
        var b = Batch("same-session", laps: 1, samplesPerLap: 30, start: start); // same timestamps, new batchId

        var r1 = (await (await device.PostAsync("/api/v1/ingestion/batches", JsonBody(a, out _))).Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        var r2 = (await (await device.PostAsync("/api/v1/ingestion/batches", JsonBody(b, out _))).Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;

        Assert.Equal(r1.SessionId, r2.SessionId);
        Assert.Equal(30, r1.SamplesInserted);
        Assert.Equal(0, r2.SamplesInserted);
    }

    [IntegrationFact]
    public async Task Invalid_payloads_are_rejected_with_problem_details()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);

        var tampered = JsonBody(Batch(), out _);
        tampered.Headers.Add(Hosting.ShaHeaderName, new string('0', 64));
        Assert.Equal(HttpStatusCode.BadRequest, (await device.PostAsync("/api/v1/ingestion/batches", tampered)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await device.PostAsync("/api/v1/ingestion/batches", RawJson("{not json"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await device.PostAsync("/api/v1/ingestion/batches", RawJson("""{"schemaVersion": 99, "batchId": "6f1c2b7e-1111-4f00-9c00-000000000001"}"""))).StatusCode);

        var outOfRange = Batch();
        outOfRange.Samples![0].Throttle = 7;
        var res = await device.PostAsync("/api/v1/ingestion/batches", JsonBody(outOfRange, out _));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("samples[0]", await res.Content.ReadAsStringAsync());
        Assert.Equal("application/problem+json", res.Content.Headers.ContentType?.MediaType);
    }

    private static HttpContent WithSha(HttpContent content, string sha)
    {
        content.Headers.Add(Hosting.ShaHeaderName, sha);
        return content;
    }
}

[Collection(ApiCollection.Name)]
public sealed class IsolationTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Users_cannot_reach_each_others_data()
    {
        var (alice, _) = await api.NewUserAsync("Alice");
        var (aliceDevice, aliceReg) = await api.NewDeviceAsync(alice);
        var batch = Batch(laps: 2);
        var receipt = (await (await aliceDevice.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _)))
            .Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        var laps = (await alice.GetFromJsonAsync<List<LapDto>>($"/api/v1/sessions/{receipt.SessionId}/laps", Json))!;

        var (bob, _) = await api.NewUserAsync("Bob");
        var (bobDevice, _) = await api.NewDeviceAsync(bob);
        var sid = receipt.SessionId;

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/sessions/{sid}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/sessions/{sid}/laps")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/sessions/{sid}/telemetry?lap=1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/analytics/sessions/{sid}")).StatusCode);
        Assert.Empty((await bob.GetFromJsonAsync<List<LeaderboardEntryDto>>("/api/v1/analytics/leaderboards", Json))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/laps/{laps[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/v1/laps/{laps[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/comparison/laps?lapIds={laps[0].Id},{laps[1].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/devices/{aliceReg.Device.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/v1/devices/{aliceReg.Device.Id}/revoke", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobDevice.GetAsync($"/api/v1/ingestion/batches/{batch.BatchId}")).StatusCode);

        var bobSessions = await bob.GetFromJsonAsync<PagedResult<SessionSummaryDto>>("/api/v1/sessions", Json);
        Assert.Equal(0, bobSessions!.TotalCount);

        // Bob's device sending the same clientSessionId creates Bob's own session, never attaches to Alice's.
        var copy = Batch(batch.Session!.ClientSessionId);
        var bobReceipt = (await (await bobDevice.PostAsync("/api/v1/ingestion/batches", JsonBody(copy, out _)))
            .Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        Assert.NotEqual(sid, bobReceipt.SessionId);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/api/v1/sessions/{bobReceipt.SessionId}")).StatusCode);
    }
}

internal static class Hosting
{
    public const string ShaHeaderName = "X-Content-SHA256";
}

[Collection(ApiCollection.Name)]
public sealed class TrackLimitsTests(ApiFixture api)
{
    private static float[][] Edge(float offset) =>
        Enumerable.Range(0, 12).Select(i => new[] { MathF.Cos(i * 0.5f) * (100 + offset), MathF.Sin(i * 0.5f) * (100 + offset) }).ToArray();

    [IntegrationFact]
    public async Task Drivers_request_limits_and_administrators_register_them()
    {
        var (driver, driverAuth) = await api.NewUserAsync("Piloto");
        var (device, _) = await api.NewDeviceAsync(driver);
        var receipt = (await (await device.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(laps: 1), out _)))
            .Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        var session = (await driver.GetFromJsonAsync<SessionDetailDto>($"/api/v1/sessions/{receipt.SessionId}", Json))!;
        var trackId = session.Session.Track.Id;

        var before = (await driver.GetFromJsonAsync<TrackLimitsDto>($"/api/v1/tracks/{trackId}/limits", Json))!;
        Assert.False(before.Available);
        Assert.False(before.RequestedByMe);

        // Requesting twice keeps a single request.
        for (var i = 0; i < 2; i++)
        {
            var res = await driver.PostAsync($"/api/v1/tracks/{trackId}/limit-requests", null);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.True((await res.Content.ReadFromJsonAsync<TrackLimitsDto>(Json))!.RequestedByMe);
        }
        Assert.Equal(1, await api.ScalarAsync("select count(*) from track_limit_requests where track_id = @p0", trackId));

        // Only administrators manage limits.
        var body = new TrackLimitsGeometry(Edge(-5), Edge(5));
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/v1/admin/track-limit-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.PutAsJsonAsync($"/api/v1/admin/tracks/{trackId}/limits", body, Json)).StatusCode);

        var (admin, adminAuth) = await api.NewUserAsync("Admin");
        await api.ScalarAsync("update users set role = 1 where id = @p0 returning 1", adminAuth.User.Id);
        var pending = (await admin.GetFromJsonAsync<List<TrackLimitRequestSummaryDto>>("/api/v1/admin/track-limit-requests", Json))!;
        Assert.Equal(1, pending.Single(p => p.TrackId == trackId).Requests);

        var invalid = new TrackLimitsGeometry([[0, 0], [1, 1]], Edge(5));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/v1/admin/tracks/{trackId}/limits", invalid, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/admin/tracks/{trackId}/limits", body, Json)).StatusCode);

        var after = (await driver.GetFromJsonAsync<TrackLimitsDto>($"/api/v1/tracks/{trackId}/limits", Json))!;
        Assert.True(after.Available);
        Assert.Equal(12, after.Limits!.Left.Length);
        Assert.Equal(body.Right[3][1], after.Limits.Right[3][1], 3);
        Assert.DoesNotContain((await admin.GetFromJsonAsync<List<TrackLimitRequestSummaryDto>>("/api/v1/admin/track-limit-requests", Json))!,
            p => p.TrackId == trackId);
        _ = driverAuth;
    }
}

[Collection(ApiCollection.Name)]
public sealed class SharedLapsTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Drivers_compare_with_laps_that_others_share_and_only_those()
    {
        var (alice, _) = await api.NewUserAsync("Alice Piloto");
        var (aliceDevice, aliceReg) = await api.NewDeviceAsync(alice);
        var receipt = (await (await aliceDevice.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(laps: 2), out _)))
            .Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        var aliceLaps = (await alice.GetFromJsonAsync<List<LapDto>>($"/api/v1/sessions/{receipt.SessionId}/laps", Json))!;
        var (bob, _) = await api.NewUserAsync("Bob Piloto");

        const string url = "/api/v1/comparison/candidates?simulator=it-sim&track=it-track";

        // Invalid laps are never offered: one of Alice's laps becomes invalid and disappears from the list.
        await api.ScalarAsync("update laps set is_valid = false where id = @p0 returning 1", aliceLaps[1].Id);
        Assert.DoesNotContain((await alice.GetFromJsonAsync<List<LapCandidateDto>>(url + "&mine=true", Json))!, c => c.Lap.Id == aliceLaps[1].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/comparison/laps/{aliceLaps[1].Id}/telemetry")).StatusCode);
        await api.ScalarAsync("update laps set is_valid = true where id = @p0 returning 1", aliceLaps[1].Id);

        // Sharing is on by default: Bob sees Alice's laps, with her name and without her device / client session id.
        var seen = (await bob.GetFromJsonAsync<List<LapCandidateDto>>(url, Json))!.Where(c => c.Lap.SessionId == receipt.SessionId).ToList();
        Assert.Equal(2, seen.Count);
        Assert.All(seen, c => Assert.Equal(("Alice Piloto", false, null, ""), (c.Driver, c.IsMine, c.Session.DeviceId, c.Session.ClientSessionId)));
        Assert.Equal(aliceReg.Device.Id, (await alice.GetFromJsonAsync<List<LapCandidateDto>>(url, Json))!
            .First(c => c.Lap.SessionId == receipt.SessionId).Session.DeviceId);

        // Fastest first, and "mine" keeps only Bob's own laps (none).
        var all = (await bob.GetFromJsonAsync<List<LapCandidateDto>>(url, Json))!;
        Assert.Equal(all.Select(c => c.Lap.LapTimeMs).OrderBy(t => t), all.Select(c => c.Lap.LapTimeMs));
        Assert.Empty((await bob.GetFromJsonAsync<List<LapCandidateDto>>(url + "&mine=true", Json))!);

        // The telemetry of a shared lap is readable; Alice's session itself stays private.
        var tel = await bob.GetAsync($"/api/v1/comparison/laps/{aliceLaps[0].Id}/telemetry?channels=speed");
        Assert.Equal(HttpStatusCode.OK, tel.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/sessions/{receipt.SessionId}")).StatusCode);

        // Alice stops sharing: her laps disappear for Bob, telemetry included.
        var off = await alice.PatchAsJsonAsync("/api/v1/users/me", new { shareLaps = false }, Json);
        Assert.False((await off.Content.ReadFromJsonAsync<UserDto>(Json))!.ShareLaps);
        Assert.DoesNotContain((await bob.GetFromJsonAsync<List<LapCandidateDto>>(url, Json))!, c => c.Lap.SessionId == receipt.SessionId);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/comparison/laps/{aliceLaps[0].Id}/telemetry")).StatusCode);
        // She still sees her own.
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/v1/comparison/laps/{aliceLaps[0].Id}/telemetry")).StatusCode);
    }
}

[Collection(ApiCollection.Name)]
public sealed class LeaderboardsTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Personal_and_overall_classifications_by_track_car_and_driver()
    {
        var (carla, _) = await api.NewUserAsync("Carla Lb");
        var (carlaDevice, _) = await api.NewDeviceAsync(carla);
        var carlaSession = (await (await carlaDevice.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(laps: 2), out _)))
            .Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!.SessionId;

        var (dan, _) = await api.NewUserAsync("Dan Lb");
        var (danDevice, _) = await api.NewDeviceAsync(dan);
        var danSession = (await (await danDevice.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(laps: 2), out _)))
            .Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!.SessionId;
        // Dan holds the overall record (and has an invalid lap that never counts).
        await api.ScalarAsync("update laps set lap_time_ms = 50000, sector_times_ms = '{}' where session_id = @p0 and lap_number = 1 returning 1", danSession);
        await api.ScalarAsync("update laps set lap_time_ms = 40000, sector_times_ms = '{}', is_valid = false where session_id = @p0 and lap_number = 2 returning 1", danSession);

        // Personal: Carla's best on the track, 10.5 s off the overall best with the same car.
        var personal = (await carla.GetFromJsonAsync<LeaderboardTracksDto>("/api/v1/leaderboards/tracks?simulator=it-sim", Json))!;
        var row = Assert.Single(personal.Items);
        Assert.Equal((60_500, 10_500, true), (row.BestLapMs, row.DiffMs!.Value, row.IsMine));
        Assert.Equal(60_500 + 61_000, row.TrackTimeMs);

        // Overall: the track's record belongs to Dan (his invalid 40 s lap is ignored).
        var overall = (await carla.GetFromJsonAsync<LeaderboardTracksDto>("/api/v1/leaderboards/tracks?simulator=it-sim&mode=overall", Json))!;
        var top = Assert.Single(overall.Items);
        Assert.Equal((50_000, "Dan Lb", false), (top.BestLapMs, top.Driver, top.IsMine));

        var trackId = row.Track.Id;
        var cars = (await carla.GetFromJsonAsync<LeaderboardCarsDto>($"/api/v1/leaderboards/tracks/{trackId}/cars", Json))!;
        var carRow = Assert.Single(cars.Items);
        Assert.Equal((2, 10_500), (carRow.TotalLaps!.Value, carRow.DiffMs!.Value));

        var ranking = (await carla.GetFromJsonAsync<LeaderboardLapsDto>(
            $"/api/v1/leaderboards/tracks/{trackId}/cars/{carRow.Car.Id}/laps?mode=overall", Json))!;
        var dan1 = ranking.Items.First();
        Assert.Equal((1, "Dan Lb", true), (dan1.Rank, dan1.Driver, dan1.IsOverallBest));
        var carlaRank = ranking.Items.Single(i => i.Driver == "Carla Lb");
        Assert.Equal((60_500, 10_500, true), (carlaRank.LapTimeMs, carlaRank.DiffMs, carlaRank.IsMine));
        Assert.Equal(ranking.Items.Count, ranking.Items.Select(i => i.Driver).Distinct().Count()); // one line per driver

        var mine = (await carla.GetFromJsonAsync<LeaderboardLapsDto>($"/api/v1/leaderboards/tracks/{trackId}/cars/{carRow.Car.Id}/laps", Json))!;
        Assert.Equal(new[] { 60_500, 61_000 }, mine.Items.Select(i => i.LapTimeMs));
        Assert.Equal(new[] { 0, 500 }, mine.Items.Select(i => i.DiffMs));

        // Dan stops sharing: he leaves Carla's overall view.
        await dan.PatchAsJsonAsync("/api/v1/users/me", new { shareLaps = false }, Json);
        var after = (await carla.GetFromJsonAsync<LeaderboardLapsDto>(
            $"/api/v1/leaderboards/tracks/{trackId}/cars/{carRow.Car.Id}/laps?mode=overall", Json))!;
        Assert.DoesNotContain(after.Items, i => i.Driver == "Dan Lb");
        _ = carlaSession;
    }
}

[Collection(ApiCollection.Name)]
public sealed class ProfileTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Profile_stats_preferences_and_disconnecting_agents()
    {
        var (user, _) = await api.NewUserAsync("Perfil Piloto");
        var (device, _) = await api.NewDeviceAsync(user);
        await device.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(laps: 2), out _));

        var stats = (await user.GetFromJsonAsync<ProfileStatsDto>("/api/v1/users/me/profile-stats", Json))!;
        Assert.Equal((2, 1, 60_500 + 61_000L, 100.0), (stats.Laps, stats.Sessions, stats.DriveTimeMs, stats.CleanRate));
        Assert.Equal(("it-sim", 2), (stats.Favorites.Games.Single().Code, stats.Favorites.Games.Single().Laps));
        Assert.Equal("it-track", stats.Favorites.Tracks.Single().Code);
        Assert.Equal("3m", (await user.GetFromJsonAsync<ProfileStatsDto>("/api/v1/users/me/profile-stats?period=3m", Json))!.Period);

        // Country and e-mail preferences.
        var updated = (await (await user.PatchAsJsonAsync("/api/v1/users/me", new { country = "br", emailSystem = false }, Json))
            .Content.ReadFromJsonAsync<UserDto>(Json))!;
        Assert.Equal(("BR", false, true), (updated.Country, updated.EmailSystem, updated.EmailPersonal));
        Assert.Equal("green", updated.AccentColor);
        var red = (await (await user.PatchAsJsonAsync("/api/v1/users/me", new { accentColor = "red" }, Json)).Content.ReadFromJsonAsync<UserDto>(Json))!;
        Assert.Equal(("red", "BR"), (red.AccentColor, red.Country));
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PatchAsJsonAsync("/api/v1/users/me", new { accentColor = "#ff0000" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PatchAsJsonAsync("/api/v1/users/me", new { country = "Brasil" }, Json)).StatusCode);
        Assert.Null((await (await user.PatchAsJsonAsync("/api/v1/users/me", new { country = "" }, Json)).Content.ReadFromJsonAsync<UserDto>(Json))!.Country);

        // Disconnecting every agent revokes the device key.
        var res = await user.PostAsync("/api/v1/devices/revoke-all", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.PostAsync("/api/v1/ingestion/batches", JsonBody(Batch(laps: 1), out _))).StatusCode);
    }
}
