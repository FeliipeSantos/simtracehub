using System.Diagnostics.Metrics;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Devices;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Domain.Common;
using SimTraceHub.Domain.Ingestion;
using SimTraceHub.Domain.Sessions;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Ingestion;

/// <summary>
/// Receives telemetry batches from SimTraceHub Desktop.
/// Guarantees: (1) a successful response means the samples are committed; (2) retries with the same batchId
/// return the original receipt without duplicating data; (3) ownership comes from the authenticated device only.
/// Heavy post-processing (lap indicators) is deferred to the Worker.
/// </summary>
public sealed class IngestionService(
    IAppDbContext db,
    SessionService sessions,
    ITelemetryWriter writer,
    IObjectStorage storage,
    IOptions<IngestionOptions> options,
    TimeProvider clock,
    ILogger<IngestionService> logger)
{
    public static readonly Meter Meter = new("SimTraceHub.Ingestion");
    private static readonly Counter<long> BatchesAccepted = Meter.CreateCounter<long>("ingestion.batches.accepted");
    private static readonly Counter<long> BatchesDuplicate = Meter.CreateCounter<long>("ingestion.batches.duplicate");
    private static readonly Counter<long> BatchesRejected = Meter.CreateCounter<long>("ingestion.batches.rejected");
    private static readonly Counter<long> SamplesInserted = Meter.CreateCounter<long>("ingestion.samples.inserted");

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IngestionReceiptDto> IngestAsync(DevicePrincipal device, byte[] body, string? declaredSha256, CancellationToken ct)
    {
        try
        {
            return await IngestCoreAsync(device, body, declaredSha256, ct);
        }
        catch (AppException ex) when (ex is ValidationException or ConflictException)
        {
            BatchesRejected.Add(1);
            logger.LogWarning("Batch rejected for device {DeviceId}: {Code}", device.DeviceId, ex.Code);
            throw;
        }
    }

    private async Task<IngestionReceiptDto> IngestCoreAsync(DevicePrincipal device, byte[] body, string? declaredSha256, CancellationToken ct)
    {
        var opts = options.Value;
        if (body.Length == 0) throw ValidationException.Single("body", "Empty request body.");
        if (body.Length > opts.MaxPayloadBytes) throw ValidationException.Single("body", $"Payload exceeds {opts.MaxPayloadBytes} bytes.");

        // Integrity: optional SHA-256 of the (decompressed) JSON body, sent in X-Content-SHA256.
        var sha = Secrets.Sha256Hex(body);
        if (!string.IsNullOrWhiteSpace(declaredSha256) && !string.Equals(declaredSha256.Trim(), sha, StringComparison.OrdinalIgnoreCase))
            throw ValidationException.Single("X-Content-SHA256", "Payload hash does not match. The batch may be corrupted; resend it.");

        var batch = Parse(body);
        var now = clock.GetUtcNow().UtcDateTime;
        IngestionValidator.Validate(batch, opts, now);

        var existing = await FindAsync(device.DeviceId, batch.BatchId, ct);
        if (existing is not null) return Duplicate(existing, sha);

        var samples = batch.Samples ?? [];
        var laps = batch.Laps ?? [];
        IngestionBatch record;
        int inserted;

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            try
            {
                var s = batch.Session!;
                var session = await sessions.GetOrCreateAsync(device, s.ClientSessionId, s.Simulator, s.Track, s.Car, s.SessionType,
                    s.StartedAt.UtcDateTime, ct);

                // Persist the session first: telemetry rows reference it by foreign key.
                await db.SaveChangesAsync(ct);

                await UpsertLapsAsync(session, laps, samples, ct);

                var rows = samples.Select(x => ToEntity(session.Id, x)).ToList();
                if (rows.Count > 0)
                {
                    session.ExtendWindow(rows.Min(r => r.Time), rows.Max(r => r.Time));
                }
                if (batch.SessionCompleted) session.Complete(session.EndedAt ?? now);
                await db.SaveChangesAsync(ct);

                inserted = rows.Count > 0 ? await writer.WriteAsync(rows, ct) : 0;

                record = IngestionBatch.Receive(device.UserId, device.DeviceId, batch.BatchId, batch.SchemaVersion, session.Id,
                    samples.Count, inserted, laps.Count, sha, body.Length, now);
                db.IngestionBatches.Add(record);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Lost a race against a concurrent retry of the same batch: return that receipt instead.
                await tx.RollbackAsync(ct);
                var winner = await FindAsync(device.DeviceId, batch.BatchId, ct);
                if (winner is not null) return Duplicate(winner, sha);
                throw;
            }
        }

        BatchesAccepted.Add(1);
        SamplesInserted.Add(inserted);
        logger.LogInformation(
            "Batch {BatchId} accepted for device {DeviceId}: session {SessionId}, {Samples} samples ({Inserted} new), {Laps} laps",
            batch.BatchId, device.DeviceId, record.SessionId, samples.Count, inserted, laps.Count);

        if (opts.StoreRawPayload) await StoreRawAsync(record, body, ct);

        return ToReceipt(record, duplicate: false);
    }

    public async Task<IngestionReceiptDto> GetAsync(Guid userId, Guid clientBatchId, CancellationToken ct)
    {
        var record = await db.IngestionBatches.AsNoTracking()
                         .Where(b => b.UserId == userId && b.ClientBatchId == clientBatchId)
                         .OrderByDescending(b => b.ReceivedAt)
                         .FirstOrDefaultAsync(ct)
                     ?? throw new NotFoundException("Batch");
        return ToReceipt(record, duplicate: false);
    }

    /// <summary>Queues a batch for post-processing again (samples are not re-inserted).</summary>
    public async Task<IngestionReceiptDto> ReprocessAsync(Guid userId, Guid clientBatchId, CancellationToken ct)
    {
        var record = await db.IngestionBatches.Where(b => b.UserId == userId && b.ClientBatchId == clientBatchId)
                         .OrderByDescending(b => b.ReceivedAt).FirstOrDefaultAsync(ct)
                     ?? throw new NotFoundException("Batch");
        record.RequestReprocess();
        await db.SaveChangesAsync(ct);
        return ToReceipt(record, duplicate: false);
    }

    private static TelemetryBatchV1 Parse(byte[] body)
    {
        int version;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("schemaVersion", out var sv) || !sv.TryGetInt32(out version))
                throw ValidationException.Single("schemaVersion", "schemaVersion is required.");
        }
        catch (JsonException)
        {
            throw ValidationException.Single("body", "Malformed JSON.");
        }

        if (!IngestionOptions.SupportedSchemaVersions.Contains(version))
            throw ValidationException.Single("schemaVersion",
                $"Unsupported schemaVersion {version}. Supported: {string.Join(", ", IngestionOptions.SupportedSchemaVersions)}.");

        try
        {
            return JsonSerializer.Deserialize<TelemetryBatchV1>(body, Json) ?? throw ValidationException.Single("body", "Empty batch.");
        }
        catch (JsonException ex)
        {
            throw ValidationException.Single(ex.Path ?? "body", "Invalid value: " + (ex.Path ?? "body"));
        }
    }

    private async Task UpsertLapsAsync(RaceSession session, List<BatchLapV1> laps, List<BatchSampleV1> samples, CancellationToken ct)
    {
        var numbers = laps.Select(l => l.LapNumber).Concat(samples.Select(s => s.Lap)).Distinct().ToList();
        if (numbers.Count == 0) return;

        var existing = await db.Laps.Where(l => l.SessionId == session.Id && numbers.Contains(l.LapNumber))
            .ToDictionaryAsync(l => l.LapNumber, ct);

        foreach (var n in numbers.Where(n => !existing.ContainsKey(n)))
        {
            var lap = Lap.Create(session.Id, session.UserId, n);
            db.Laps.Add(lap);
            existing[n] = lap;
        }

        foreach (var info in laps)
        {
            try
            {
                existing[info.LapNumber].UpdateTiming(info.LapTimeMs, info.IsValid, info.StartedAt?.UtcDateTime, info.SectorTimesMs);
                existing[info.LapNumber].UpdateConditions(info.TrackCondition, info.TyreCompound, info.AirTempC, info.TrackTempC);
                existing[info.LapNumber].UpdateKind(info.Kind);
            }
            catch (DomainException ex)
            {
                throw ValidationException.Single($"laps[{info.LapNumber}]", ex.Message);
            }
        }
    }

    private static TelemetrySample ToEntity(Guid sessionId, BatchSampleV1 s) => new()
    {
        SessionId = sessionId,
        Time = s.T.UtcDateTime,
        LapNumber = s.Lap,
        DistanceMeters = s.Distance,
        SpeedKph = s.Speed,
        Throttle = s.Throttle,
        Brake = s.Brake,
        Rpm = s.Rpm,
        Gear = s.Gear,
        SteeringAngle = s.Steering,
        PositionX = s.PosX,
        PositionY = s.PosY,
        PositionZ = s.PosZ,
        TyreTempFl = s.TyreTemp?.Fl,
        TyreTempFr = s.TyreTemp?.Fr,
        TyreTempRl = s.TyreTemp?.Rl,
        TyreTempRr = s.TyreTemp?.Rr,
        Extra = s.Extra is { Count: > 0 } ? JsonSerializer.Serialize(s.Extra, Json) : null,
    };

    private Task<IngestionBatch?> FindAsync(Guid deviceId, Guid clientBatchId, CancellationToken ct) =>
        db.IngestionBatches.AsNoTracking().FirstOrDefaultAsync(b => b.DeviceId == deviceId && b.ClientBatchId == clientBatchId, ct);

    private IngestionReceiptDto Duplicate(IngestionBatch existing, string sha)
    {
        if (!string.Equals(existing.PayloadSha256, sha, StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("batch_id_reused", "This batchId was already used with a different payload.");
        BatchesDuplicate.Add(1);
        logger.LogInformation("Duplicate batch {BatchId} from device {DeviceId} acknowledged", existing.ClientBatchId, existing.DeviceId);
        return ToReceipt(existing, duplicate: true);
    }

    private async Task StoreRawAsync(IngestionBatch record, byte[] body, CancellationToken ct)
    {
        var key = $"raw/{record.UserId}/{record.ReceivedAt:yyyy/MM/dd}/{record.ClientBatchId}.json.gz";
        try
        {
            using var buffer = new MemoryStream();
            await using (var gz = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
                await gz.WriteAsync(body, ct);
            buffer.Position = 0;
            await storage.PutAsync(key, buffer, "application/gzip", ct);

            var tracked = await db.IngestionBatches.FirstAsync(b => b.Id == record.Id, ct);
            tracked.AttachRawObject(key);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Samples are already committed; the raw copy is a convenience for reprocessing.
            logger.LogWarning(ex, "Could not store raw payload for batch {BatchId}", record.ClientBatchId);
        }
    }

    private static IngestionReceiptDto ToReceipt(IngestionBatch b, bool duplicate) => new(
        b.ClientBatchId,
        b.Status.ToString().ToLowerInvariant(),
        b.SessionId,
        b.SampleCount,
        b.SamplesInserted,
        b.LapCount,
        duplicate,
        b.ReceivedAt,
        b.ProcessedAt,
        b.LastError);
}
