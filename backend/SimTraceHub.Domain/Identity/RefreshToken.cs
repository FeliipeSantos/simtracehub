using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Identity;

/// <summary>
/// Opaque refresh token. Only the SHA-256 hash is stored. Tokens issued from the same login share a
/// <see cref="FamilyId"/>; reuse of a rotated token revokes the whole family (theft detection).
/// </summary>
public sealed class RefreshToken : Entity, IUserOwned
{
    private RefreshToken() { }

    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid FamilyId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public string? RevokedReason { get; private set; }
    public Guid? ReplacedById { get; private set; }

    public static RefreshToken Issue(Guid userId, string tokenHash, Guid familyId, DateTime utcNow, TimeSpan lifetime) =>
        new()
        {
            UserId = userId,
            TokenHash = tokenHash,
            FamilyId = familyId,
            CreatedAt = utcNow,
            ExpiresAt = utcNow.Add(lifetime),
        };

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTime utcNow) => ExpiresAt <= utcNow;

    public void Revoke(DateTime utcNow, string reason, Guid? replacedBy = null)
    {
        if (IsRevoked) return;
        RevokedAt = utcNow;
        RevokedReason = reason;
        ReplacedById = replacedBy;
    }
}
