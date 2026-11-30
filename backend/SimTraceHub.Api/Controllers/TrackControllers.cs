using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SimTraceHub.Api.Auth;
using SimTraceHub.Application.Catalog;

namespace SimTraceHub.Api.Controllers;

/// <summary>Track limits: drawn on the lap map when registered; drivers can ask for them.</summary>
[ApiController]
[Route("api/v1/tracks")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class TracksController(TrackLimitsService limits) : ControllerBase
{
    /// <summary>Limits of a track (when registered) and whether the signed-in driver already asked for them.</summary>
    [HttpGet("{trackId:guid}/limits")]
    public async Task<ActionResult<TrackLimitsDto>> GetLimits(Guid trackId, CancellationToken ct) =>
        Ok(await limits.GetAsync(User.RequireUserId(), trackId, ct));

    /// <summary>Asks for the limits of a track to be registered. Idempotent per driver and track.</summary>
    [HttpPost("{trackId:guid}/limit-requests")]
    public async Task<ActionResult<TrackLimitsDto>> RequestLimits(Guid trackId, CancellationToken ct) =>
        Ok(await limits.RequestAsync(User.RequireUserId(), trackId, ct));
}

/// <summary>Administration of track limits (the role is checked in the database on every call).</summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class TrackLimitsAdminController(TrackLimitsService limits) : ControllerBase
{
    /// <summary>Tracks without limits that drivers asked for, most requested first.</summary>
    [HttpGet("track-limit-requests")]
    public async Task<ActionResult<IReadOnlyList<TrackLimitRequestSummaryDto>>> Pending(CancellationToken ct) =>
        Ok(await limits.ListPendingAsync(User.RequireUserId(), ct));

    /// <summary>Registers or replaces the limits of a track: left and right edges as [x, z] world points.</summary>
    [HttpPut("tracks/{trackId:guid}/limits")]
    public async Task<ActionResult<TrackLimitsDto>> SetLimits(Guid trackId, [FromBody] TrackLimitsGeometry body, CancellationToken ct) =>
        Ok(await limits.SetAsync(User.RequireUserId(), trackId, body, ct));

    [HttpDelete("tracks/{trackId:guid}/limits")]
    public async Task<IActionResult> ClearLimits(Guid trackId, CancellationToken ct)
    {
        await limits.ClearAsync(User.RequireUserId(), trackId, ct);
        return NoContent();
    }
}
