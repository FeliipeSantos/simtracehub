using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Devices;
using SimTraceHub.Domain.Identity;
using SimTraceHub.Domain.Ingestion;
using SimTraceHub.Domain.Sessions;
using SimTraceHub.Domain.Subscriptions;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Common;

/// <summary>Persistence boundary used by the use cases. Implemented by Infrastructure.</summary>
public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Device> Devices { get; }
    DbSet<Simulator> Simulators { get; }
    DbSet<Track> Tracks { get; }
    DbSet<TrackLimitRequest> TrackLimitRequests { get; }
    DbSet<Car> Cars { get; }
    DbSet<RaceSession> Sessions { get; }
    DbSet<Lap> Laps { get; }
    DbSet<LapResult> LapResults { get; }
    DbSet<TelemetrySample> TelemetrySamples { get; }
    DbSet<PackedLapTelemetry> PackedLapTelemetry { get; }
    DbSet<IngestionBatch> IngestionBatches { get; }
    DbSet<Subscription> Subscriptions { get; }

    DatabaseFacade Database { get; }

    Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Who is calling. Resolved from the authenticated request, never from the payload.</summary>
public interface ICurrentActor
{
    Guid? UserId { get; }
    Guid? DeviceId { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password, out bool needsRehash);
}

public sealed record AccessToken(string Token, DateTime ExpiresAt);

public interface IAccessTokenIssuer
{
    AccessToken Issue(User user);
}

/// <summary>Resolves (creating when missing) simulator/track/car rows by code. Safe under concurrency.</summary>
public interface ICatalogResolver
{
    Task<(Guid SimulatorId, Guid TrackId, Guid CarId)> ResolveAsync(string simulatorCode, string trackCode, string carCode,
        CancellationToken ct);
}

/// <summary>High-throughput telemetry writer (bulk COPY). Duplicate (session, time) keys are ignored.</summary>
public interface ITelemetryWriter
{
    /// <returns>Number of rows actually inserted.</returns>
    Task<int> WriteAsync(IReadOnlyList<TelemetrySample> samples, CancellationToken ct);
}

/// <summary>S3-compatible object storage (Amazon S3, Cloudflare R2) or local disk in development.</summary>
public interface IObjectStorage
{
    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream?> GetAsync(string key, CancellationToken ct);
}

/// <summary>Atomically claims pending ingestion batches for processing (FOR UPDATE SKIP LOCKED).</summary>
public interface IBatchClaimer
{
    Task<IReadOnlyList<Guid>> ClaimPendingAsync(int max, TimeSpan staleAfter, CancellationToken ct);
}
