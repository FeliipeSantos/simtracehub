using SimTraceHub.Domain.Identity;

namespace SimTraceHub.Application.Identity;

public sealed record RegisterRequest(string Email, string Password, string DisplayName, string? Country = null);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record UserDto(Guid Id, string Email, string DisplayName, string Role, string Units, string TimeZone,
    DateTime CreatedAt, DateTime? LastLoginAt, bool ShareLaps, string? Country, bool EmailSystem, bool EmailPersonal,
    string AccentColor)
{
    public static UserDto From(User u) =>
        new(u.Id, u.Email, u.DisplayName, u.Role.ToString().ToLowerInvariant(), u.Units, u.TimeZone, u.CreatedAt, u.LastLoginAt, u.ShareLaps,
            u.Country, u.EmailSystem, u.EmailPersonal, u.AccentColor);
}

public sealed record AuthResult(string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken,
    DateTime RefreshTokenExpiresAt, UserDto User);

/// <summary>Partial update: null keeps the current value. <c>Country</c> = "" clears it.</summary>
public sealed record UpdateProfileRequest(string? DisplayName, string? Units, string? TimeZone, bool? ShareLaps = null, string? Country = null,
    bool? EmailSystem = null, bool? EmailPersonal = null, string? AccentColor = null);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed class AuthOptions
{
    /// <summary>When false, nobody can create an account; existing users keep signing in.</summary>
    public bool RegistrationEnabled { get; set; } = true;

    public const string SectionName = "Auth";

    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>
    /// A rotated refresh token may be presented again within this window (concurrent refreshes) without
    /// triggering reuse detection. After it, reuse revokes the whole token family. 0 disables the grace period.
    /// </summary>
    public int RefreshReuseGraceSeconds { get; set; } = 20;
}

public static class PasswordPolicy
{
    public const int MinLength = 10;
    public const int MaxLength = 128;

    public static string? Check(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            return $"Password must have at least {MinLength} characters.";
        if (password.Length > MaxLength)
            return $"Password must have at most {MaxLength} characters.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "Password must contain letters and numbers.";
        return null;
    }
}
