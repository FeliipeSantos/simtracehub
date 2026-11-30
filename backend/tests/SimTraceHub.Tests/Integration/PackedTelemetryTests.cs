using System.Net;
using System.Net.Http.Json;
using SimTraceHub.Application.Ingestion;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Application.Telemetry;
using static SimTraceHub.Tests.Integration.ApiFixture;

namespace SimTraceHub.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class PackedTelemetryTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Finished_laps_are_packed_and_read_back_unchanged()
    {
        var (user, _) = await api.NewUserAsync();
        var (device, _) = await api.NewDeviceAsync(user);
        var batch = Batch(laps: 2, samplesPerLap: 40);
        var res = await device.PostAsync("/api/v1/ingestion/batches", JsonBody(batch, out _));
        var receipt = (await res.Content.ReadFromJsonAsync<IngestionReceiptDto>(Json))!;
        var sid = receipt.SessionId;

        var before = (await user.GetFromJsonAsync<TelemetrySeriesDto>($"/api/v1/sessions/{sid}/telemetry?lap=1&channels=speed,throttle,brake,distance&maxPoints=10000", Json))!;

        await api.RunWorkerAsync();

        // Both laps are finished (the batch is 30 minutes old): raw rows are gone, one blob per lap.
        Assert.Equal(0, await api.ScalarAsync("select count(*) from telemetry_samples where session_id = @p0", sid));
        Assert.Equal(2, await api.ScalarAsync("select count(*) from packed_lap_telemetry where session_id = @p0", sid));
        Assert.Equal(80, await api.ScalarAsync("select sum(sample_count) from packed_lap_telemetry where session_id = @p0", sid));

        // Same series through the JSON endpoint, and indicators still computed from every sample.
        var after = (await user.GetFromJsonAsync<TelemetrySeriesDto>($"/api/v1/sessions/{sid}/telemetry?lap=1&channels=speed,throttle,brake,distance&maxPoints=10000", Json))!;
        Assert.Equal(before.Time, after.Time);
        foreach (var c in new[] { "speed", "throttle", "brake", "distance" }) Assert.Equal(before.Channels[c], after.Channels[c]);
        var detail = (await user.GetFromJsonAsync<SessionDetailDto>($"/api/v1/sessions/{sid}", Json))!;
        Assert.All(detail.Laps, l => Assert.Equal(40, l.Result!.SampleCount));

        // Packed endpoint: compact binary the browser decodes.
        var packed = await user.GetAsync($"/api/v1/sessions/{sid}/laps/1/telemetry/packed");
        Assert.Equal(HttpStatusCode.OK, packed.StatusCode);
        Assert.Equal("40", packed.Headers.GetValues("X-Sample-Count").Single());
        var samples = LapTelemetryCodec.Decode(await packed.Content.ReadAsByteArrayAsync(), sid);
        Assert.Equal(40, samples.Count);
        Assert.Equal(before.Time, samples.Select(s => s.Time).ToList());
        Assert.Contains("fuel", samples[0].Extra);

        // Late samples for a packed lap are merged into its blob on the next run.
        var late = Batch(batch.Session.ClientSessionId, laps: 1, samplesPerLap: 5, start: batch.Session.StartedAt.UtcDateTime.AddSeconds(50));
        await device.PostAsync("/api/v1/ingestion/batches", JsonBody(late, out _));
        await api.RunWorkerAsync();
        Assert.Equal(0, await api.ScalarAsync("select count(*) from telemetry_samples where session_id = @p0", sid));
        Assert.Equal(45, await api.ScalarAsync("select sample_count from packed_lap_telemetry where session_id = @p0 and lap_number = 1", sid));

        // Another user cannot read it; deleting the lap removes its blob.
        var (other, _) = await api.NewUserAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/sessions/{sid}/laps/1/telemetry/packed")).StatusCode);
        var lapId = detail.Laps.Single(l => l.LapNumber == 2).Id;
        Assert.Equal(HttpStatusCode.NoContent, (await user.DeleteAsync($"/api/v1/laps/{lapId}")).StatusCode);
        Assert.Equal(0, await api.ScalarAsync("select count(*) from packed_lap_telemetry where session_id = @p0 and lap_number = 2", sid));
    }
}
