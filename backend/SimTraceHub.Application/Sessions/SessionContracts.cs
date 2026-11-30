using SimTraceHub.Domain.Sessions;

namespace SimTraceHub.Application.Sessions;

public sealed record CatalogRefDto(Guid Id, string Code, string Name);

public sealed record SessionSummaryDto(
    Guid Id,
    string ClientSessionId,
    CatalogRefDto Simulator,
    CatalogRefDto Track,
    CatalogRefDto Car,
    string? SessionType,
    string Status,
    DateTime StartedAt,
    DateTime? EndedAt,
    long DurationMs,
    int LapCount,
    int? BestLapMs,
    Guid? DeviceId,
    /// <summary>Timed laps the game reported as valid.</summary>
    int ValidLapCount,
    /// <summary>Time on track: sum of the timed laps (excludes garage, pit exit, out lap and an unfinished last lap).</summary>
    long ActiveTimeMs);

public sealed record LapDto(
    Guid Id,
    Guid SessionId,
    int LapNumber,
    int? LapTimeMs,
    bool IsValid,
    DateTime? StartedAt,
    int[] SectorTimesMs,
    LapResultDto? Result,
    /// <summary>"dry" | "wet" | null.</summary>
    string? TrackCondition,
    string? TyreCompound,
    float? AirTempC,
    float? TrackTempC,
    /// <summary>pace | out | in | pit | start | caution | null (unknown).</summary>
    string? Kind);

public sealed record LapResultDto(int SampleCount, float? MaxSpeedKph, float? AvgSpeedKph, float? FullThrottleRatio,
    float? BrakingRatio, DateTime ComputedAt);

public sealed record SessionDetailDto(SessionSummaryDto Session, IReadOnlyList<LapDto> Laps);

public sealed record LapHistoryItemDto(LapDto Lap, SessionSummaryDto Session);

public sealed record SessionListQuery(
    int Page = 1,
    int PageSize = 20,
    string? Simulator = null,
    string? Track = null,
    string? Car = null,
    DateTime? From = null,
    DateTime? To = null);

public sealed record LapListQuery(
    int Page = 1,
    int PageSize = 50,
    string? Track = null,
    string? Car = null,
    bool? ValidOnly = null);

/// <summary>Opens (or returns the existing) session for a device. Idempotent on (device, clientSessionId).</summary>
public sealed record CreateSessionRequest(
    string ClientSessionId,
    string Simulator,
    string Track,
    string Car,
    string? SessionType,
    DateTimeOffset StartedAt);

internal static class SessionMapping
{
    public static SessionSummaryDto ToSummary(this RaceSession s, int validLapCount = 0, long activeTimeMs = 0) => new(
        s.Id,
        s.ClientSessionId,
        new CatalogRefDto(s.SimulatorId, s.Simulator?.Code ?? "", s.Simulator?.Name ?? ""),
        new CatalogRefDto(s.TrackId, s.Track?.Code ?? "", s.Track?.Name ?? ""),
        new CatalogRefDto(s.CarId, s.Car?.Code ?? "", s.Car?.Name ?? ""),
        s.SessionType,
        s.Status.ToString().ToLowerInvariant(),
        s.StartedAt,
        s.EndedAt,
        s.DurationMs,
        s.LapCount,
        s.BestLapMs,
        s.DeviceId,
        validLapCount,
        activeTimeMs);

    public static LapDto ToDto(this Lap l) => new(
        l.Id, l.SessionId, l.LapNumber, l.LapTimeMs, l.IsValid, l.StartedAt, l.SectorTimesMs,
        l.Result is null
            ? null
            : new LapResultDto(l.Result.SampleCount, l.Result.MaxSpeedKph, l.Result.AvgSpeedKph, l.Result.FullThrottleRatio,
                l.Result.BrakingRatio, l.Result.ComputedAt),
        l.TrackCondition,
        l.TyreCompound,
        l.AirTempC,
        l.TrackTempC,
        l.Kind);
}
