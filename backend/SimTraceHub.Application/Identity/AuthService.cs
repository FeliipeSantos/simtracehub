using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Identity;
using SimTraceHub.Domain.Subscriptions;

namespace SimTraceHub.Application.Identity;

public sealed class AuthService(
    IAppDbContext db,
    IPasswordHasher hasher,
    IAccessTokenIssuer tokens,
    IOptions<AuthOptions> options,
    TimeProvider clock,
    ILogger<AuthService> logger)
{
    // Hash computed once and used when the e-mail does not exist, so response time does not reveal registered accounts.
    private static string? _dummyHash;

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        // Checked before anything else, so a closed platform does not reveal which e-mails are registered.
        if (!options.Value.RegistrationEnabled)
            throw new ForbiddenException("registration_disabled", "New registrations are disabled.");

        new Validator()
            .Require(IsValidEmail(request.Email), "email", "Invalid e-mail address.")
            .Require(PasswordPolicy.Check(request.Password) is null, "password", PasswordPolicy.Check(request.Password) ?? "")
            .Require(!string.IsNullOrWhiteSpace(request.DisplayName)
                     && request.DisplayName.Trim().Length is >= User.DisplayNameMinLength and <= User.DisplayNameMaxLength,
                "displayName", $"Display name must have between {User.DisplayNameMinLength} and {User.DisplayNameMaxLength} characters.")
            .Require(User.IsValidCountry(request.Country), "country", "Country must be a two-letter ISO code.")
            .ThrowIfInvalid();

        var normalized = User.NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, ct))
            throw new ConflictException("email_taken", "An account with this e-mail already exists.");

        var now = clock.GetUtcNow().UtcDateTime;
        var user = User.Create(request.Email, request.DisplayName, hasher.Hash(request.Password));
        user.SetCountry(request.Country);
        user.RecordLogin(now);
        db.Users.Add(user);
        db.Subscriptions.Add(Subscription.StartFree(user.Id, now));

        var result = IssueTokens(user, Guid.CreateVersion7(), now);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("User {UserId} registered", user.Id);
        return result;
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            throw new UnauthorizedException("invalid_credentials", "Invalid e-mail or password.");

        var normalized = User.NormalizeEmail(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);

        if (user is null)
        {
            // Spend comparable time to avoid user enumeration through timing.
            hasher.Verify(DummyHashValue(), request.Password, out _);
            throw new UnauthorizedException("invalid_credentials", "Invalid e-mail or password.");
        }

        if (!hasher.Verify(user.PasswordHash, request.Password, out var needsRehash) || !user.IsActive)
        {
            logger.LogWarning("Failed login for user {UserId}", user.Id);
            throw new UnauthorizedException("invalid_credentials", "Invalid e-mail or password.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (needsRehash) user.ChangePasswordHash(hasher.Hash(request.Password));
        user.RecordLogin(now);

        var result = IssueTokens(user, Guid.CreateVersion7(), now);
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>Rotates a refresh token. Presenting an already-rotated token revokes the whole family.</summary>
    public async Task<AuthResult> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken)) throw new UnauthorizedException("invalid_refresh_token", "Invalid refresh token.");

        var now = clock.GetUtcNow().UtcDateTime;
        var hash = Secrets.Sha256Hex(request.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
                    ?? throw new UnauthorizedException("invalid_refresh_token", "Invalid refresh token.");

        if (token.IsRevoked && token.RevokedReason == "rotated" && token.RevokedAt > now.AddSeconds(-options.Value.RefreshReuseGraceSeconds)
            && !token.IsExpired(now))
        {
            // Parallel refreshes from the same client (e.g. several tabs) within the grace window:
            // not treated as theft; another token of the same family is issued.
            var sameUser = await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId && u.IsActive, ct)
                           ?? throw new UnauthorizedException("invalid_refresh_token", "Invalid refresh token.");
            var graceResult = IssueTokens(sameUser, token.FamilyId, now);
            await db.SaveChangesAsync(ct);
            return graceResult;
        }

        if (token.IsRevoked)
        {
            var family = await db.RefreshTokens.Where(t => t.FamilyId == token.FamilyId && t.RevokedAt == null).ToListAsync(ct);
            foreach (var t in family) t.Revoke(now, "reuse_detected");
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Refresh token reuse detected for user {UserId}; token family revoked", token.UserId);
            throw new UnauthorizedException("invalid_refresh_token", "Invalid refresh token.");
        }

        if (token.IsExpired(now)) throw new UnauthorizedException("invalid_refresh_token", "Refresh token expired.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || !user.IsActive) throw new UnauthorizedException("invalid_refresh_token", "Invalid refresh token.");

        var result = IssueTokens(user, token.FamilyId, now, out var newToken);
        token.Revoke(now, "rotated", newToken.Id);
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken)) return;
        var hash = Secrets.Sha256Hex(request.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null) return;

        var now = clock.GetUtcNow().UtcDateTime;
        var family = await db.RefreshTokens.Where(t => t.FamilyId == token.FamilyId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in family) t.Revoke(now, "logout");
        await db.SaveChangesAsync(ct);
    }

    private AuthResult IssueTokens(User user, Guid familyId, DateTime now) => IssueTokens(user, familyId, now, out _);

    private AuthResult IssueTokens(User user, Guid familyId, DateTime now, out RefreshToken refresh)
    {
        var access = tokens.Issue(user);
        var raw = Secrets.NewToken(48);
        refresh = RefreshToken.Issue(user.Id, Secrets.Sha256Hex(raw), familyId, now, TimeSpan.FromDays(options.Value.RefreshTokenDays));
        db.RefreshTokens.Add(refresh);
        return new AuthResult(access.Token, access.ExpiresAt, raw, refresh.ExpiresAt, UserDto.From(user));
    }

    private string DummyHashValue() => _dummyHash ??= hasher.Hash("timing-equalizer-password-1");

    internal static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > User.EmailMaxLength) return false;
        return MailAddress.TryCreate(email.Trim(), out var parsed) && parsed.Address == email.Trim();
    }
}
