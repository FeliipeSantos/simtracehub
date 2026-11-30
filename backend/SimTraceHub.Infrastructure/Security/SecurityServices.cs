using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Identity;

namespace SimTraceHub.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "simtracehub";
    public string Audience { get; set; } = "simtracehub-web";
    /// <summary>HMAC-SHA256 key. Must come from the environment (JWT__SIGNINGKEY), at least 32 characters.</summary>
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;

    public SymmetricSecurityKey GetKey()
    {
        if (string.IsNullOrWhiteSpace(SigningKey) || SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be configured with at least 32 characters.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
    }
}

/// <summary>Claim names shared by the issuer and the API.</summary>
public static class AppClaims
{
    public const string UserId = "sub";
    public const string DeviceId = "device_id";
    public const string TokenType = "typ";
    public const string UserTokenType = "user";
    public const string Role = "role";
}

internal sealed class JwtAccessTokenIssuer(IOptions<JwtOptions> options, TimeProvider clock) : IAccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken Issue(User user)
    {
        var o = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(o.AccessTokenMinutes);
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Subject = new ClaimsIdentity(
            [
                new Claim(AppClaims.UserId, user.Id.ToString()),
                new Claim(AppClaims.TokenType, AppClaims.UserTokenType),
                new Claim(AppClaims.Role, user.Role.ToString().ToLowerInvariant()),
                new Claim("jti", Guid.NewGuid().ToString("N")),
            ]),
            SigningCredentials = new SigningCredentials(o.GetKey(), SecurityAlgorithms.HmacSha256),
        });
        return new AccessToken(token, expires);
    }
}

/// <summary>PBKDF2 (HMAC-SHA512, 100k iterations) via ASP.NET Core Identity's hasher, with automatic rehash on upgrades.</summary>
internal sealed class AspNetPasswordHasher : IPasswordHasher
{
    private static readonly object Subject = new();
    private readonly PasswordHasher<object> _inner = new();

    public string Hash(string password) => _inner.HashPassword(Subject, password);

    public bool Verify(string hash, string password, out bool needsRehash)
    {
        needsRehash = false;
        if (string.IsNullOrEmpty(hash)) return false;
        try
        {
            var result = _inner.VerifyHashedPassword(Subject, hash, password);
            needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
            return result != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
