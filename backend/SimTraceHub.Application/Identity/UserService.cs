using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Common;

namespace SimTraceHub.Application.Identity;

public sealed class UserService(IAppDbContext db, IPasswordHasher hasher, TimeProvider clock)
{
    public async Task<UserDto> GetAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException("User");
        return UserDto.From(user);
    }

    public async Task<UserDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException("User");
        try
        {
            if (request.DisplayName is not null) user.Rename(request.DisplayName);
            if (request.Units is not null || request.TimeZone is not null)
                user.SetPreferences(request.Units ?? user.Units, request.TimeZone ?? user.TimeZone);
            if (request.ShareLaps is { } share) user.SetLapSharing(share);
            if (request.Country is not null) user.SetCountry(request.Country);
            if (request.AccentColor is not null) user.SetAccentColor(request.AccentColor);
            user.SetEmailPreferences(request.EmailSystem, request.EmailPersonal);
        }
        catch (DomainException ex)
        {
            throw ValidationException.Single(ex.Code, ex.Message);
        }
        await db.SaveChangesAsync(ct);
        return UserDto.From(user);
    }

    /// <summary>Changes the password and revokes every refresh token, signing out other browsers/devices.</summary>
    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException("User");
        if (!hasher.Verify(user.PasswordHash, request.CurrentPassword ?? string.Empty, out _))
            throw ValidationException.Single("currentPassword", "Current password is incorrect.");

        var policy = PasswordPolicy.Check(request.NewPassword);
        if (policy is not null) throw ValidationException.Single("newPassword", policy);

        user.ChangePasswordHash(hasher.Hash(request.NewPassword));

        var now = clock.GetUtcNow().UtcDateTime;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.Revoke(now, "password_changed");

        await db.SaveChangesAsync(ct);
    }
}
