using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Sessions;

public enum SessionStatus
{
    Active = 0,
    Completed = 1,
    Abandoned = 2,
}

/// <summary>A driving session in a simulator, identified on the device by <see cref="ClientSessionId"/>.</summary>
public sealed class RaceSession : AuditableEntity, IUserOwned
{
    public const int ClientSessionIdMaxLength = 128;
    public const int SessionTypeMaxLength = 32;

    private readonly List<Lap> _laps = [];

    private RaceSession() { }

    public Guid UserId { get; private set; }
    public Guid? DeviceId { get; private set; }
    public string ClientSessionId { get; private set; } = string.Empty;
    public Guid SimulatorId { get; private set; }
    public Guid TrackId { get; private set; }
    public Guid CarId { get; private set; }
    public string? SessionType { get; private set; }
    public DateTime StartedAt { get; private set; }
    public DateTime? EndedAt { get; private set; }
    public long DurationMs { get; private set; }
    public int LapCount { get; private set; }
    public int? BestLapMs { get; private set; }
    public SessionStatus Status { get; private set; } = SessionStatus.Active;

    public Simulator? Simulator { get; private set; }
    public Track? Track { get; private set; }
    public Car? Car { get; private set; }
    public IReadOnlyList<Lap> Laps => _laps;

    public static RaceSession Start(Guid userId, Guid? deviceId, string clientSessionId, Guid simulatorId, Guid trackId,
        Guid carId, string? sessionType, DateTime startedAtUtc)
    {
        var clientId = clientSessionId.Trim();
        if (clientId.Length is 0 or > ClientSessionIdMaxLength)
            throw new DomainException("invalid_client_session_id",
                $"clientSessionId must have between 1 and {ClientSessionIdMaxLength} characters.");

        var type = string.IsNullOrWhiteSpace(sessionType) ? null : sessionType.Trim().ToLowerInvariant();
        if (type is { Length: > SessionTypeMaxLength })
            throw new DomainException("invalid_session_type", $"sessionType must have at most {SessionTypeMaxLength} characters.");

        return new RaceSession
        {
            UserId = userId,
            DeviceId = deviceId,
            ClientSessionId = clientId,
            SimulatorId = simulatorId,
            TrackId = trackId,
            CarId = carId,
            SessionType = type,
            StartedAt = startedAtUtc,
        };
    }

    /// <summary>Extends the session time window with newly received data.</summary>
    public void ExtendWindow(DateTime firstSampleUtc, DateTime lastSampleUtc)
    {
        if (firstSampleUtc < StartedAt) StartedAt = firstSampleUtc;
        if (EndedAt is null || lastSampleUtc > EndedAt) EndedAt = lastSampleUtc;
        DurationMs = (long)((EndedAt.Value - StartedAt).TotalMilliseconds);
    }

    /// <summary>Recomputes lap aggregates from the given laps (called by the processing worker).</summary>
    public void ApplyLapSummary(int lapCount, int? bestLapMs)
    {
        LapCount = lapCount;
        BestLapMs = bestLapMs;
    }

    public void Complete(DateTime endedAtUtc)
    {
        Status = SessionStatus.Completed;
        if (EndedAt is null || endedAtUtc > EndedAt) EndedAt = endedAtUtc;
        DurationMs = (long)((EndedAt.Value - StartedAt).TotalMilliseconds);
    }
}
