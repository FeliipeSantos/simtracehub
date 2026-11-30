using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Devices;
using SimTraceHub.Infrastructure.Security;

namespace SimTraceHub.Api.Auth;

public static class AuthSchemes
{
    public const string User = "Bearer";
    public const string Device = "DeviceKey";
}

public static class Policies
{
    /// <summary>Signed-in web user (JWT access token).</summary>
    public const string User = "user";
    /// <summary>SimTraceHub Desktop installation (device key).</summary>
    public const string Device = "device";
    /// <summary>Either a user or one of the user's devices.</summary>
    public const string UserOrDevice = "user-or-device";
}

/// <summary>
/// Authenticates SimTraceHub Desktop with "Authorization: Device &lt;key&gt;" (or the X-Device-Key header).
/// The resulting principal carries the owning user id, taken from the database, never from the request body.
/// </summary>
public sealed class DeviceKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    DeviceService devices) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string AppVersionHeader = "X-App-Version";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var key = ReadKey();
        if (key is null) return AuthenticateResult.NoResult();

        var principal = await devices.AuthenticateAsync(key, Request.Headers[AppVersionHeader].FirstOrDefault(), Context.RequestAborted);
        if (principal is null) return AuthenticateResult.Fail("Invalid device key.");

        var identity = new ClaimsIdentity(
        [
            new Claim(AppClaims.UserId, principal.UserId.ToString()),
            new Claim(AppClaims.DeviceId, principal.DeviceId.ToString()),
            new Claim(AppClaims.TokenType, "device"),
        ], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    private string? ReadKey()
    {
        var header = Request.Headers.Authorization.FirstOrDefault();
        if (header is not null && header.StartsWith("Device ", StringComparison.OrdinalIgnoreCase))
            return header["Device ".Length..].Trim();
        return Request.Headers["X-Device-Key"].FirstOrDefault()?.Trim();
    }
}

/// <summary>Reads the authenticated actor from the request principal.</summary>
public sealed class HttpCurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public Guid? UserId => ParseClaim(AppClaims.UserId);
    public Guid? DeviceId => ParseClaim(AppClaims.DeviceId);

    private Guid? ParseClaim(string type) =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(type)?.Value, out var id) ? id : null;
}

public static class ClaimsPrincipalExtensions
{
    public static Guid RequireUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(AppClaims.UserId)?.Value, out var id) ? id : throw new UnauthorizedException();

    public static DevicePrincipal RequireDevice(this ClaimsPrincipal user)
    {
        if (!Guid.TryParse(user.FindFirst(AppClaims.DeviceId)?.Value, out var deviceId)) throw new UnauthorizedException();
        return new DevicePrincipal(deviceId, user.RequireUserId());
    }
}
