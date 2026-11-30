using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Identity;

public enum UserRole
{
    Driver = 0,
    Admin = 1,
}

public sealed class User : AuditableEntity
{
    public const int DisplayNameMinLength = 2;
    public const int DisplayNameMaxLength = 60;
    public const int EmailMaxLength = 254;

    private User() { }

    public string Email { get; private set; } = string.Empty;
    public string NormalizedEmail { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; } = UserRole.Driver;
    public bool IsActive { get; private set; } = true;
    public DateTime? LastLoginAt { get; private set; }

    /// <summary>Display preference: "metric" or "imperial".</summary>
    public string Units { get; private set; } = "metric";

    /// <summary>IANA time zone used to present dates (storage is always UTC).</summary>
    public string TimeZone { get; private set; } = "UTC";

    /// <summary>
    /// Whether other drivers can compare against this driver's laps (name, car, date, lap time, conditions and the
    /// lap's telemetry). Sessions, devices and everything else stay private. On by default; the driver can turn it off.
    /// </summary>
    public bool ShareLaps { get; private set; } = true;

    public void SetLapSharing(bool share) => ShareLaps = share;

    /// <summary>Country / region (ISO 3166-1 alpha-2, upper case), optional.</summary>
    public string? Country { get; private set; }

    /// <summary>E-mail preferences: system news and personal notices (records lost, support replies).</summary>
    public bool EmailSystem { get; private set; } = true;
    public bool EmailPersonal { get; private set; } = true;

    public void SetCountry(string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
        {
            Country = null;
            return;
        }
        var code = country.Trim().ToUpperInvariant();
        if (code.Length != 2 || !code.All(char.IsAsciiLetterUpper))
            throw new DomainException("invalid_country", "Country must be a two-letter ISO code.");
        Country = code;
    }

    public void SetEmailPreferences(bool? system, bool? personal)
    {
        if (system is { } s) EmailSystem = s;
        if (personal is { } p) EmailPersonal = p;
    }

    public static User Create(string email, string displayName, string passwordHash)
    {
        var user = new User();
        user.SetEmail(email);
        user.Rename(displayName);
        user.PasswordHash = passwordHash;
        return user;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    public void Rename(string displayName)
    {
        var name = displayName.Trim();
        if (name.Length is < DisplayNameMinLength or > DisplayNameMaxLength)
            throw new DomainException("invalid_display_name",
                $"Display name must have between {DisplayNameMinLength} and {DisplayNameMaxLength} characters.");
        DisplayName = name;
    }

    public void SetPreferences(string units, string timeZone)
    {
        if (units is not ("metric" or "imperial"))
            throw new DomainException("invalid_units", "Units must be 'metric' or 'imperial'.");
        if (string.IsNullOrWhiteSpace(timeZone) || timeZone.Length > 64)
            throw new DomainException("invalid_time_zone", "Invalid time zone.");
        Units = units;
        TimeZone = timeZone.Trim();
    }

    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void RecordLogin(DateTime utcNow) => LastLoginAt = utcNow;

    public void Deactivate() => IsActive = false;

    private void SetEmail(string email)
    {
        var value = email.Trim();
        if (value.Length is 0 or > EmailMaxLength || !value.Contains('@'))
            throw new DomainException("invalid_email", "Invalid e-mail address.");
        Email = value;
        NormalizedEmail = NormalizeEmail(value);
    }
}
