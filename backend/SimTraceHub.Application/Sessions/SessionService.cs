using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Devices;
using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Common;
using SimTraceHub.Domain.Sessions;

namespace SimTraceHub.Application.Sessions;

/// <summary>Sessions and laps. Every read is scoped by the authenticated user id.</summary>
public sealed class SessionService(IAppDbContext db, ICatalogResolver catalog)
{
    public async Task<PagedResult<SessionSummaryDto>> ListAsync(Guid userId, SessionListQuery query, CancellationToken ct)
    {
        var paging = new PageQuery(query.Page, query.PageSize);
        var q = WithCatalog(db.Sessions.AsNoTracking()).Where(s => s.UserId == userId);

        if (!string.IsNullOrWhiteSpace(query.Simulator)) q = q.Where(s => s.Simulator!.Code == query.Simulator.ToLower());
        if (!string.IsNullOrWhiteSpace(query.Track)) q = q.Where(s => s.Track!.Code == query.Track.ToLower());
        if (!string.IsNullOrWhiteSpace(query.Car)) q = q.Where(s => s.Car!.Code == query.Car.ToLower());
        if (query.From is not null) q = q.Where(s => s.StartedAt >= query.From.Value.ToUniversalTime());
        if (query.To is not null) q = q.Where(s => s.StartedAt < query.To.Value.ToUniversalTime());

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(s => s.StartedAt).Skip(paging.Skip).Take(paging.SafePageSize).ToListAsync(ct);
        var stats = await LapStatsAsync(items.Select(s => s.Id).ToList(), ct);
        return new PagedResult<SessionSummaryDto>(items.Select(s =>
            {
                var st = stats.GetValueOrDefault(s.Id);
                return s.ToSummary(st.Valid, st.ActiveMs);
            }).ToList(),
            paging.SafePage, paging.SafePageSize, total);
    }

    public async Task<SessionDetailDto> GetAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var session = await WithCatalog(db.Sessions.AsNoTracking()).FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct)
                      ?? throw new NotFoundException("Session");
        var laps = await LapsQuery(userId).Where(l => l.SessionId == sessionId).OrderBy(l => l.LapNumber).ToListAsync(ct);
        var validCount = laps.Count(l => l.IsValid && l.LapTimeMs is > 0);
        var activeMs = laps.Where(l => l.LapTimeMs is > 0).Sum(l => (long)l.LapTimeMs!.Value);
        return new SessionDetailDto(session.ToSummary(validCount, activeMs), laps.Select(l => l.ToDto()).ToList());
    }

    public async Task<IReadOnlyList<LapDto>> ListLapsAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        await EnsureOwnedAsync(userId, sessionId, ct);
        var laps = await LapsQuery(userId).Where(l => l.SessionId == sessionId).OrderBy(l => l.LapNumber).ToListAsync(ct);
        return laps.Select(l => l.ToDto()).ToList();
    }

    public async Task<LapHistoryItemDto> GetLapAsync(Guid userId, Guid lapId, CancellationToken ct)
    {
        var lap = await LapsQuery(userId).FirstOrDefaultAsync(l => l.Id == lapId, ct) ?? throw new NotFoundException("Lap");
        var session = await WithCatalog(db.Sessions.AsNoTracking()).FirstAsync(s => s.Id == lap.SessionId, ct);
        return new LapHistoryItemDto(lap.ToDto(), session.ToSummary());
    }

    /// <summary>
    /// Removes a lap with its telemetry and indicators, then recomputes the session's lap count and best lap.
    /// Removing the last timed lap removes the session.
    /// </summary>
    public async Task DeleteLapAsync(Guid userId, Guid lapId, CancellationToken ct)
    {
        var lap = await db.Laps.FirstOrDefaultAsync(l => l.Id == lapId && l.UserId == userId, ct) ?? throw new NotFoundException("Lap");
        var session = await db.Sessions.FirstAsync(s => s.Id == lap.SessionId && s.UserId == userId, ct);

        if (lap.LapTimeMs > 0 && !await db.Laps.AnyAsync(l => l.SessionId == session.Id && l.Id != lap.Id && l.LapTimeMs > 0, ct))
        {
            await RemoveAsync(session.Id, ct);
            return;
        }

        db.Laps.Remove(lap); // the lap result goes with it (cascade)
        var remaining = await db.Laps.AsNoTracking()
            .Where(l => l.SessionId == session.Id && l.Id != lap.Id && l.LapTimeMs > 0)
            .Select(l => new { l.IsValid, l.LapTimeMs })
            .ToListAsync(ct);
        session.ApplyLapSummary(remaining.Count, remaining.Where(l => l.IsValid).Select(l => l.LapTimeMs).Min());
        await db.SaveChangesAsync(ct);

        await db.TelemetrySamples.Where(s => s.SessionId == session.Id && s.LapNumber == lap.LapNumber).ExecuteDeleteAsync(ct);
        await db.PackedLapTelemetry.Where(p => p.SessionId == session.Id && p.LapNumber == lap.LapNumber).ExecuteDeleteAsync(ct);
    }

    /// <summary>Removes a session with its laps and telemetry.</summary>
    public async Task DeleteAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        await EnsureOwnedAsync(userId, sessionId, ct);
        await RemoveAsync(sessionId, ct);
    }

    private async Task RemoveAsync(Guid sessionId, CancellationToken ct)
    {
        // Laps, indicators and batches go with the session (cascade); the bulky telemetry is removed first.
        await db.TelemetrySamples.Where(s => s.SessionId == sessionId).ExecuteDeleteAsync(ct);
        await db.PackedLapTelemetry.Where(p => p.SessionId == sessionId).ExecuteDeleteAsync(ct);
        await db.Sessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(ct);
    }

    public async Task<PagedResult<LapHistoryItemDto>> ListLapHistoryAsync(Guid userId, LapListQuery query, CancellationToken ct)
    {
        var paging = new PageQuery(query.Page, query.PageSize);
        var q = db.Laps.AsNoTracking().Include(l => l.Result)
            .Include(l => l.Session!).ThenInclude(s => s.Simulator)
            .Include(l => l.Session!).ThenInclude(s => s.Track)
            .Include(l => l.Session!).ThenInclude(s => s.Car)
            .Where(l => l.UserId == userId && l.LapTimeMs != null);

        if (!string.IsNullOrWhiteSpace(query.Track)) q = q.Where(l => l.Session!.Track!.Code == query.Track.ToLower());
        if (!string.IsNullOrWhiteSpace(query.Car)) q = q.Where(l => l.Session!.Car!.Code == query.Car.ToLower());
        if (query.ValidOnly == true) q = q.Where(l => l.IsValid);

        var total = await q.CountAsync(ct);
        var laps = await q.OrderByDescending(l => l.Session!.StartedAt).ThenByDescending(l => l.LapNumber)
            .Skip(paging.Skip).Take(paging.SafePageSize).ToListAsync(ct);

        var items = laps.Select(l => new LapHistoryItemDto(l.ToDto(), l.Session!.ToSummary())).ToList();
        return new PagedResult<LapHistoryItemDto>(items, paging.SafePage, paging.SafePageSize, total);
    }

    /// <summary>Creates a session for a device, or returns the existing one with the same clientSessionId.</summary>
    public async Task<SessionSummaryDto> CreateForDeviceAsync(DevicePrincipal device, CreateSessionRequest request, CancellationToken ct)
    {
        var session = await GetOrCreateAsync(device, request.ClientSessionId, request.Simulator, request.Track, request.Car,
            request.SessionType, request.StartedAt.UtcDateTime, ct);
        await db.SaveChangesAsync(ct);
        var loaded = await WithCatalog(db.Sessions.AsNoTracking()).FirstAsync(s => s.Id == session.Id, ct);
        return loaded.ToSummary();
    }

    /// <summary>Shared by the ingestion module. Does not save; the caller owns the unit of work.</summary>
    internal async Task<RaceSession> GetOrCreateAsync(DevicePrincipal device, string clientSessionId, string simulator, string track,
        string car, string? sessionType, DateTime startedAtUtc, CancellationToken ct)
    {
        var v = new Validator()
            .Require(!string.IsNullOrWhiteSpace(clientSessionId) && clientSessionId.Trim().Length <= RaceSession.ClientSessionIdMaxLength,
                "clientSessionId", "clientSessionId is required (max 128 characters).")
            .Require(IsCode(simulator), "simulator", "simulator code is required (max 64 characters).")
            .Require(IsCode(track), "track", "track code is required (max 64 characters).")
            .Require(IsCode(car), "car", "car code is required (max 64 characters).")
            .Require(sessionType is null || sessionType.Trim().Length <= RaceSession.SessionTypeMaxLength, "sessionType",
                "sessionType must have at most 32 characters.")
            .Require(startedAtUtc.Year >= 2000, "startedAt", "startedAt is required.");
        v.ThrowIfInvalid();

        var clientId = clientSessionId.Trim();
        var existing = await db.Sessions.FirstOrDefaultAsync(s => s.DeviceId == device.DeviceId && s.ClientSessionId == clientId, ct);
        if (existing is not null) return existing;

        var (simId, trackId, carId) = await catalog.ResolveAsync(simulator, track, car, ct);
        try
        {
            var session = RaceSession.Start(device.UserId, device.DeviceId, clientId, simId, trackId, carId, sessionType, startedAtUtc);
            db.Sessions.Add(session);
            return session;
        }
        catch (DomainException ex)
        {
            throw ValidationException.Single(ex.Code, ex.Message);
        }
    }

    /// <summary>Valid timed laps and time on track (sum of timed laps) per session, in one grouped query.</summary>
    private async Task<Dictionary<Guid, (int Valid, long ActiveMs)>> LapStatsAsync(List<Guid> sessionIds, CancellationToken ct) =>
        sessionIds.Count == 0
            ? []
            : await db.Laps.AsNoTracking()
                .Where(l => sessionIds.Contains(l.SessionId) && l.LapTimeMs > 0)
                .GroupBy(l => l.SessionId)
                .Select(g => new { g.Key, Valid = g.Count(l => l.IsValid), ActiveMs = g.Sum(l => (long)l.LapTimeMs!.Value) })
                .ToDictionaryAsync(x => x.Key, x => (x.Valid, x.ActiveMs), ct);

    private async Task EnsureOwnedAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        if (!await db.Sessions.AnyAsync(s => s.Id == sessionId && s.UserId == userId, ct)) throw new NotFoundException("Session");
    }

    private IQueryable<Lap> LapsQuery(Guid userId) => db.Laps.AsNoTracking().Include(l => l.Result).Where(l => l.UserId == userId);

    private static IQueryable<RaceSession> WithCatalog(IQueryable<RaceSession> q) =>
        q.Include(s => s.Simulator).Include(s => s.Track).Include(s => s.Car);

    private static bool IsCode(string? code) => !string.IsNullOrWhiteSpace(code) && code.Trim().Length <= CatalogCode.MaxLength;
}
