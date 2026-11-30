using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Identity;

namespace SimTraceHub.Application.Catalog;

/// <summary>Left and right edges of a track, as [x, z] points in the game's world coordinates.</summary>
public sealed record TrackLimitsGeometry(float[][] Left, float[][] Right);

/// <summary>What the lap view needs: the limits when registered, and whether this driver already asked for them.</summary>
public sealed record TrackLimitsDto(
    Guid TrackId,
    bool Available,
    TrackLimitsGeometry? Limits,
    DateTime? UpdatedAt,
    bool RequestedByMe,
    DateTime? RequestedAt);

/// <summary>Pending requests for the administrators: tracks without limits that drivers asked for.</summary>
public sealed record TrackLimitRequestSummaryDto(
    Guid TrackId,
    string Simulator,
    string TrackCode,
    string TrackName,
    int Requests,
    DateTime FirstRequestedAt,
    DateTime LastRequestedAt);

public sealed class TrackLimitsService(IAppDbContext db, TimeProvider clock)
{
    public const int MinPoints = 10;
    public const int MaxPoints = 20_000;
    private const float MaxCoordinate = 1_000_000f;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TrackLimitsDto> GetAsync(Guid userId, Guid trackId, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == trackId, ct) ?? throw new NotFoundException("Track");
        var request = await db.TrackLimitRequests.AsNoTracking()
            .Where(r => r.TrackId == trackId && r.UserId == userId)
            .Select(r => (DateTime?)r.CreatedAt)
            .FirstOrDefaultAsync(ct);
        return ToDto(track, request);
    }

    /// <summary>Registers the request of this driver (idempotent). Nothing to request when the limits already exist.</summary>
    public async Task<TrackLimitsDto> RequestAsync(Guid userId, Guid trackId, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == trackId, ct) ?? throw new NotFoundException("Track");
        var existing = await db.TrackLimitRequests.FirstOrDefaultAsync(r => r.TrackId == trackId && r.UserId == userId, ct);
        if (existing is not null || track.LimitsJson is not null) return ToDto(track, existing?.CreatedAt);

        var request = TrackLimitRequest.Create(trackId, userId, clock.GetUtcNow().UtcDateTime);
        db.TrackLimitRequests.Add(request);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two clicks at the same time: the unique index kept a single request.
            db.TrackLimitRequests.Entry(request).State = EntityState.Detached;
            var saved = await db.TrackLimitRequests.AsNoTracking()
                .Where(r => r.TrackId == trackId && r.UserId == userId).Select(r => (DateTime?)r.CreatedAt).FirstOrDefaultAsync(ct);
            return ToDto(track, saved);
        }
        return ToDto(track, request.CreatedAt);
    }

    public async Task<IReadOnlyList<TrackLimitRequestSummaryDto>> ListPendingAsync(Guid adminId, CancellationToken ct)
    {
        await EnsureAdminAsync(adminId, ct);
        var rows = await db.TrackLimitRequests.AsNoTracking()
            .Where(r => r.Track!.LimitsJson == null)
            .GroupBy(r => new { r.TrackId, Sim = r.Track!.Simulator!.Code, r.Track.Code, r.Track.Name })
            .Select(g => new
            {
                g.Key.TrackId,
                g.Key.Sim,
                g.Key.Code,
                g.Key.Name,
                Count = g.Count(),
                First = g.Min(r => r.CreatedAt),
                Last = g.Max(r => r.CreatedAt),
            })
            .ToListAsync(ct);
        return rows
            .OrderByDescending(r => r.Count).ThenBy(r => r.First)
            .Select(r => new TrackLimitRequestSummaryDto(r.TrackId, r.Sim, r.Code, r.Name, r.Count, r.First, r.Last))
            .ToList();
    }

    /// <summary>Registers (or replaces) the limits of a track. Administrators only.</summary>
    public async Task<TrackLimitsDto> SetAsync(Guid adminId, Guid trackId, TrackLimitsGeometry limits, CancellationToken ct)
    {
        await EnsureAdminAsync(adminId, ct);
        Validate(limits);
        var track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == trackId, ct) ?? throw new NotFoundException("Track");
        track.SetLimits(JsonSerializer.Serialize(limits, Json), clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return ToDto(track, null);
    }

    public async Task ClearAsync(Guid adminId, Guid trackId, CancellationToken ct)
    {
        await EnsureAdminAsync(adminId, ct);
        var track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == trackId, ct) ?? throw new NotFoundException("Track");
        track.ClearLimits();
        await db.SaveChangesAsync(ct);
    }

    internal static void Validate(TrackLimitsGeometry? limits)
    {
        var errors = new Dictionary<string, string[]>();
        void Check(string name, float[][]? side)
        {
            if (side is null || side.Length is < MinPoints or > MaxPoints)
            {
                errors[name] = [$"Between {MinPoints} and {MaxPoints} points are required."];
                return;
            }
            if (side.Any(p => p is null || p.Length != 2 || !float.IsFinite(p[0]) || !float.IsFinite(p[1])
                              || Math.Abs(p[0]) > MaxCoordinate || Math.Abs(p[1]) > MaxCoordinate))
                errors[name] = ["Every point must be [x, z] with finite world coordinates."];
        }
        Check("left", limits?.Left);
        Check("right", limits?.Right);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private async Task EnsureAdminAsync(Guid userId, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (UserRole?)u.Role).FirstOrDefaultAsync(ct);
        if (role != UserRole.Admin) throw new ForbiddenException("admin_only", "Only administrators can manage track limits.");
    }

    private static TrackLimitsDto ToDto(Track track, DateTime? requestedAt)
    {
        var limits = track.LimitsJson is null ? null : JsonSerializer.Deserialize<TrackLimitsGeometry>(track.LimitsJson, Json);
        return new TrackLimitsDto(track.Id, limits is not null, limits, track.LimitsUpdatedAt, requestedAt is not null, requestedAt);
    }
}
