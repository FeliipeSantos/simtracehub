using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SimTraceHub.Api.Auth;
using SimTraceHub.Application.Analytics;

namespace SimTraceHub.Api.Controllers;

/// <summary>
/// Classifications by game → track → car. <c>mode=personal</c> (default) uses the signed-in driver's laps;
/// <c>mode=overall</c> adds every driver who shares laps. Only valid laps count.
/// </summary>
[ApiController]
[Route("api/v1/leaderboards")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class LeaderboardsController(LeaderboardsService leaderboards) : ControllerBase
{
    /// <summary>Best lap per track of a game: <c>?simulator=acc&amp;mode=overall</c>.</summary>
    [HttpGet("tracks")]
    public async Task<ActionResult<LeaderboardTracksDto>> Tracks([FromQuery] string simulator, [FromQuery] string? mode, CancellationToken ct) =>
        Ok(await leaderboards.TracksAsync(User.RequireUserId(), LeaderboardsService.ParseMode(mode), simulator, ct));

    /// <summary>Best lap per car on a track.</summary>
    [HttpGet("tracks/{trackId:guid}/cars")]
    public async Task<ActionResult<LeaderboardCarsDto>> Cars(Guid trackId, [FromQuery] string? mode, CancellationToken ct) =>
        Ok(await leaderboards.CarsAsync(User.RequireUserId(), LeaderboardsService.ParseMode(mode), trackId, ct));

    /// <summary>Ranking of a car on a track: one line per driver (overall) or every clean lap of the driver (personal).</summary>
    [HttpGet("tracks/{trackId:guid}/cars/{carId:guid}/laps")]
    public async Task<ActionResult<LeaderboardLapsDto>> Laps(Guid trackId, Guid carId, [FromQuery] string? mode, CancellationToken ct) =>
        Ok(await leaderboards.LapsAsync(User.RequireUserId(), LeaderboardsService.ParseMode(mode), trackId, carId, ct));
}
