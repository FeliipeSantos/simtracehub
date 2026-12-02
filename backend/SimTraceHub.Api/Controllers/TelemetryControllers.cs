using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using SimTraceHub.Api.Auth;
using SimTraceHub.Api.Hosting;
using SimTraceHub.Application.Analytics;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Comparison;
using SimTraceHub.Application.Devices;
using SimTraceHub.Application.Ingestion;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Application.Telemetry;

namespace SimTraceHub.Api.Controllers;

/// <summary>Devices module: SimTraceHub Desktop installations.</summary>
[ApiController]
[Route("api/v1/devices")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class DevicesController(DeviceService devices) : ControllerBase
{
    /// <summary>Registers an installation. The returned deviceKey is shown only once; store it in the desktop app.</summary>
    [HttpPost("register")]
    [ProducesResponseType<DeviceRegistered>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DeviceRegistered>> Register(RegisterDeviceRequest request, CancellationToken ct)
    {
        var result = await devices.RegisterAsync(User.RequireUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Device.Id }, result);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DeviceDto>>> List(CancellationToken ct) =>
        Ok(await devices.ListAsync(User.RequireUserId(), ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<DeviceDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await devices.GetAsync(User.RequireUserId(), id, ct));

    /// <summary>Revokes the device key immediately. Uploads from that installation start failing with 401.</summary>
    [HttpPost("{id:guid}/revoke")]
    public async Task<ActionResult<DeviceDto>> Revoke(Guid id, CancellationToken ct) =>
        Ok(await devices.RevokeAsync(User.RequireUserId(), id, ct));

    /// <summary>Disconnects every desktop agent of the driver; each installation must sign in again.</summary>
    [HttpPost("revoke-all")]
    public async Task<ActionResult<object>> RevokeAll(CancellationToken ct) =>
        Ok(new { revoked = await devices.RevokeAllAsync(User.RequireUserId(), ct) });
}

/// <summary>Calls made by the desktop agent with its device key.</summary>
[ApiController]
[Route("api/v1/devices/current")]
[Authorize(Policy = Policies.Device)]
public sealed class CurrentDeviceController(DeviceService devices) : ControllerBase
{
    /// <summary>Idle agents call this to learn that they were disconnected: 204 while the key is valid, 401 once revoked.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public IActionResult Check() => NoContent();

    /// <summary>The agent signs out: its key stops working and the plan slot is freed.</summary>
    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke(CancellationToken ct)
    {
        var device = User.RequireDevice();
        await devices.RevokeSelfAsync(device.UserId, device.DeviceId, ct);
        return NoContent();
    }
}

/// <summary>Sessions, laps and telemetry reads.</summary>
[ApiController]
[Route("api/v1/sessions")]
[Produces("application/json")]
public sealed class SessionsController(SessionService sessions, TelemetryQueryService telemetry) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.User)]
    public async Task<ActionResult<PagedResult<SessionSummaryDto>>> List([FromQuery] SessionListQuery query, CancellationToken ct) =>
        Ok(await sessions.ListAsync(User.RequireUserId(), query, ct));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = Policies.User)]
    public async Task<ActionResult<SessionDetailDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await sessions.GetAsync(User.RequireUserId(), id, ct));

    /// <summary>Opens a session from the desktop app (idempotent on clientSessionId). Batches can also open it implicitly.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.Device)]
    [ProducesResponseType<SessionSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SessionSummaryDto>> Create(CreateSessionRequest request, CancellationToken ct) =>
        Ok(await sessions.CreateForDeviceAsync(User.RequireDevice(), request, ct));

    [HttpGet("{id:guid}/laps")]
    [Authorize(Policy = Policies.User)]
    public async Task<ActionResult<IReadOnlyList<LapDto>>> Laps(Guid id, CancellationToken ct) =>
        Ok(await sessions.ListLapsAsync(User.RequireUserId(), id, ct));

    /// <summary>
    /// Telemetry series. Filter by <c>lap</c>, or by a time window (<c>from</c>/<c>to</c>, max 30 min).
    /// <c>channels</c> is a comma-separated list; results are down-sampled to <c>maxPoints</c>.
    /// </summary>
    [HttpGet("{id:guid}/telemetry")]
    [Authorize(Policy = Policies.User)]
    public async Task<ActionResult<TelemetrySeriesDto>> Telemetry(Guid id, [FromQuery] int? lap, [FromQuery] DateTime? from,
        [FromQuery] DateTime? to, [FromQuery] string? channels, [FromQuery] int maxPoints = 2000, CancellationToken ct = default) =>
        Ok(await telemetry.GetAsync(User.RequireUserId(), id, new TelemetryQuery(lap, from, to, channels, maxPoints), ct));

    /// <summary>
    /// Every sample of one lap in the packed binary format (gzip; decoded by the browser). Much smaller than the JSON
    /// series. <c>X-Sample-Count</c> and <c>X-Packed-Bytes</c> describe the payload.
    /// </summary>
    [HttpGet("{id:guid}/laps/{lap:int}/telemetry/packed")]
    [Authorize(Policy = Policies.User)]
    public async Task<IActionResult> PackedLap(Guid id, int lap, CancellationToken ct) =>
        Packed(Response, await telemetry.GetPackedLapAsync(User.RequireUserId(), id, lap, ct));

    internal static IActionResult Packed(HttpResponse response, PackedLapDto packed)
    {
        response.Headers["X-Sample-Count"] = packed.Samples.ToString(System.Globalization.CultureInfo.InvariantCulture);
        response.Headers["X-Packed-Bytes"] = packed.Data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        response.Headers.CacheControl = "private, no-store";
        return new FileContentResult(packed.Data, "application/vnd.simtracehub.lap+gzip");
    }

    /// <summary>Deletes a session with its laps and telemetry.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sessions.DeleteAsync(User.RequireUserId(), id, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/laps")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class LapsController(SessionService sessions) : ControllerBase
{
    /// <summary>Lap history across sessions.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<LapHistoryItemDto>>> List([FromQuery] LapListQuery query, CancellationToken ct) =>
        Ok(await sessions.ListLapHistoryAsync(User.RequireUserId(), query, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<LapHistoryItemDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await sessions.GetLapAsync(User.RequireUserId(), id, ct));

    /// <summary>Deletes a lap, its telemetry and indicators. The session totals are recomputed; without timed laps left it is deleted too.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sessions.DeleteLapAsync(User.RequireUserId(), id, ct);
        return NoContent();
    }
}

/// <summary>Ingestion module: telemetry batches from SimTraceHub Desktop.</summary>
[ApiController]
[Route("api/v1/ingestion/batches")]
[Produces("application/json")]
public sealed class IngestionController(IngestionService ingestion, IOptions<IngestionOptions> options) : ControllerBase
{
    public const string ShaHeader = "X-Content-SHA256";

    /// <summary>
    /// Receives a batch (JSON, schema v1; may be sent with Content-Encoding: gzip). Idempotent on batchId:
    /// a retry returns the original receipt with duplicate=true. Optional X-Content-SHA256 = SHA-256 (hex) of the JSON body.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Policies.Device)]
    [EnableRateLimiting(RateLimitPolicies.Ingestion)]
    [RequestSizeLimit(64 * 1024 * 1024)]
    [Consumes("application/json")]
    [ProducesResponseType<IngestionReceiptDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<IngestionReceiptDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IngestionReceiptDto>> Post(CancellationToken ct)
    {
        var body = await ReadBodyAsync(ct);
        var receipt = await ingestion.IngestAsync(User.RequireDevice(), body, Request.Headers[ShaHeader].FirstOrDefault(), ct);
        return receipt.Duplicate ? Ok(receipt) : StatusCode(StatusCodes.Status201Created, receipt);
    }

    /// <summary>Status of a batch by its client batchId (device or owner).</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = Policies.UserOrDevice)]
    public async Task<ActionResult<IngestionReceiptDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await ingestion.GetAsync(User.RequireUserId(), id, ct));

    /// <summary>Queues the batch for post-processing again.</summary>
    [HttpPost("{id:guid}/reprocess")]
    [Authorize(Policy = Policies.User)]
    public async Task<ActionResult<IngestionReceiptDto>> Reprocess(Guid id, CancellationToken ct) =>
        Ok(await ingestion.ReprocessAsync(User.RequireUserId(), id, ct));

    /// <summary>Reads the (decompressed) body with a hard cap, so a compressed "zip bomb" cannot exhaust memory.</summary>
    private async Task<byte[]> ReadBodyAsync(CancellationToken ct)
    {
        var limit = options.Value.MaxPayloadBytes;
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > limit)
                throw ValidationException.Single("body", $"Decompressed payload exceeds {limit} bytes.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}

[ApiController]
[Route("api/v1/analytics")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class AnalyticsController(AnalyticsService analytics, ProgressService progress) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken ct) =>
        Ok(await analytics.GetDashboardAsync(User.RequireUserId(), ct));

    [HttpGet("sessions/{id:guid}")]
    public async Task<ActionResult<SessionAnalyticsDto>> Session(Guid id, CancellationToken ct) =>
        Ok(await analytics.GetSessionAsync(User.RequireUserId(), id, ct));

    /// <summary>Personal records: best valid lap per simulator, track and car. Filter with ?simulator=acc.</summary>
    [HttpGet("leaderboards")]
    public async Task<ActionResult<IReadOnlyList<LeaderboardEntryDto>>> Leaderboards([FromQuery] string? simulator, CancellationToken ct) =>
        Ok(await analytics.GetLeaderboardAsync(User.RequireUserId(), simulator, ct));

    /// <summary>Tracks and cars with timed laps, the most driven first.</summary>
    [HttpGet("progress/combos")]
    public async Task<ActionResult<IReadOnlyList<ProgressComboDto>>> ProgressCombos(CancellationToken ct) =>
        Ok(await progress.CombosAsync(User.RequireUserId(), ct));

    /// <summary>Evolution on a track with a car, one entry per session with timed laps, oldest first.</summary>
    [HttpGet("progress")]
    public async Task<ActionResult<ProgressDto>> Progress([FromQuery] Guid track, [FromQuery] Guid car, CancellationToken ct) =>
        Ok(await progress.GetAsync(User.RequireUserId(), track, car, ct));
}

/// <summary>Comparison module.</summary>
[ApiController]
[Route("api/v1/comparison")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class ComparisonController(ComparisonService comparison, SharedLapsService shared) : ControllerBase
{
    /// <summary>
    /// Laps to add to the lap view, fastest first: <c>?simulator=acc&amp;track=red-bull-ring&amp;car=…&amp;mine=false</c>.
    /// With <c>mine=false</c> it also lists laps of drivers who share theirs.
    /// </summary>
    [HttpGet("candidates")]
    public async Task<ActionResult<IReadOnlyList<LapCandidateDto>>> Candidates([FromQuery] string simulator, [FromQuery] string track,
        [FromQuery] string? car, [FromQuery] bool mine = false, [FromQuery] int limit = 100, CancellationToken ct = default) =>
        Ok(await shared.ListCandidatesAsync(User.RequireUserId(), new LapCandidateQuery(simulator, track, car, mine, limit), ct));

    /// <summary>One valid lap (own, or shared by its driver), as listed by <c>candidates</c>.</summary>
    [HttpGet("laps/{lapId:guid}")]
    public async Task<ActionResult<LapCandidateDto>> Lap(Guid lapId, CancellationToken ct) =>
        Ok(await shared.GetCandidateAsync(User.RequireUserId(), lapId, ct));

    /// <summary>Telemetry of one lap (own, or shared by its driver), same format as the session telemetry.</summary>
    [HttpGet("laps/{lapId:guid}/telemetry")]
    public async Task<ActionResult<TelemetrySeriesDto>> LapTelemetry(Guid lapId, [FromQuery] string? channels,
        [FromQuery] int maxPoints = 2000, CancellationToken ct = default) =>
        Ok(await shared.GetLapTelemetryAsync(User.RequireUserId(), lapId, channels, maxPoints, ct));

    /// <summary>Packed telemetry of one lap (own, or shared by its driver), same format as the session endpoint.</summary>
    [HttpGet("laps/{lapId:guid}/telemetry/packed")]
    public async Task<IActionResult> PackedLapTelemetry(Guid lapId, CancellationToken ct) =>
        SessionsController.Packed(Response, await shared.GetPackedLapAsync(User.RequireUserId(), lapId, ct));

    /// <summary>Compares 2–4 of the caller's laps: <c>?lapIds=a,b&amp;channels=speed,throttle,brake&amp;points=500</c>.</summary>
    [HttpGet("laps")]
    public async Task<ActionResult<LapComparisonDto>> Laps([FromQuery] string lapIds, [FromQuery] string? channels,
        [FromQuery] int points = 500, CancellationToken ct = default)
    {
        var ids = (lapIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : throw ValidationException.Single("lapIds", $"Invalid id '{s}'."))
            .ToList();
        return Ok(await comparison.CompareAsync(User.RequireUserId(), ids, channels, points, ct));
    }
}
