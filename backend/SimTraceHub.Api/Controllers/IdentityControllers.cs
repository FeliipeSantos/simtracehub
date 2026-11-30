using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimTraceHub.Api.Auth;
using SimTraceHub.Api.Hosting;
using SimTraceHub.Application.Analytics;
using SimTraceHub.Application.Identity;
using SimTraceHub.Application.Subscriptions;

namespace SimTraceHub.Api.Controllers;

/// <summary>Identity module: registration, login and token lifecycle.</summary>
[ApiController]
[Route("api/v1/auth")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
[Produces("application/json")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    /// <summary>Creates an account (Free plan) and signs in.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResult>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResult>> Register(RegisterRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await auth.RegisterAsync(request, ct));

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResult>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await auth.LoginAsync(request, ct));

    /// <summary>Exchanges a refresh token for a new pair. The old refresh token stops working (rotation).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResult>> Refresh(RefreshRequest request, CancellationToken ct) =>
        Ok(await auth.RefreshAsync(request, ct));

    /// <summary>Revokes the refresh token (and its family). Idempotent.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken ct)
    {
        await auth.LogoutAsync(request, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/users/me")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class UsersController(UserService users, ProfileStatsService profile) : ControllerBase
{
    /// <summary>Driver profile: totals and top 10 games, tracks and cars (<c>?period=all|3m</c>).</summary>
    [HttpGet("profile-stats")]
    public async Task<ActionResult<ProfileStatsDto>> ProfileStats([FromQuery] string? period, CancellationToken ct) =>
        Ok(await profile.GetAsync(User.RequireUserId(), period, ct));

    [HttpGet]
    public async Task<ActionResult<UserDto>> Get(CancellationToken ct) => Ok(await users.GetAsync(User.RequireUserId(), ct));

    [HttpPatch]
    public async Task<ActionResult<UserDto>> Update(UpdateProfileRequest request, CancellationToken ct) =>
        Ok(await users.UpdateProfileAsync(User.RequireUserId(), request, ct));

    /// <summary>Changes the password and signs out every other session.</summary>
    [HttpPost("password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await users.ChangePasswordAsync(User.RequireUserId(), request, ct);
        return NoContent();
    }
}

/// <summary>Subscriptions module (read-only until a payment gateway is chosen).</summary>
[ApiController]
[Route("api/v1/subscriptions")]
[Authorize(Policy = Policies.User)]
[Produces("application/json")]
public sealed class SubscriptionsController(SubscriptionService subscriptions) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<SubscriptionDto>> Mine(CancellationToken ct) =>
        Ok(await subscriptions.GetMineAsync(User.RequireUserId(), ct));
}
