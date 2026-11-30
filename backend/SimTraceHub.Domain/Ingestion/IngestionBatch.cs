using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Ingestion;

public enum IngestionBatchStatus
{
    /// <summary>Samples are durably stored; post-processing pending.</summary>
    Persisted = 0,
    /// <summary>Claimed by a worker.</summary>
    Processing = 1,
    /// <summary>Aggregates computed.</summary>
    Processed = 2,
    /// <summary>Post-processing failed too many times. Samples are still stored; can be reprocessed.</summary>
    Failed = 3,
}

/// <summary>
/// Receipt of a telemetry batch. (DeviceId, ClientBatchId) is unique, which makes uploads idempotent:
/// the desktop app can retry safely and gets the same receipt back.
/// </summary>
public sealed class IngestionBatch : Entity, IUserOwned
{
    public const int MaxAttempts = 5;

    private IngestionBatch() { }

    public Guid UserId { get; private set; }
    public Guid DeviceId { get; private set; }
    public Guid ClientBatchId { get; private set; }
    public int SchemaVersion { get; private set; }
    public Guid SessionId { get; private set; }
    public int SampleCount { get; private set; }
    public int SamplesInserted { get; private set; }
    public int LapCount { get; private set; }
    public string PayloadSha256 { get; private set; } = string.Empty;
    public int PayloadBytes { get; private set; }
    public string? RawObjectKey { get; private set; }
    public IngestionBatchStatus Status { get; private set; } = IngestionBatchStatus.Persisted;
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTime ReceivedAt { get; private set; }
    public DateTime? ClaimedAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    public static IngestionBatch Receive(Guid userId, Guid deviceId, Guid clientBatchId, int schemaVersion, Guid sessionId,
        int sampleCount, int samplesInserted, int lapCount, string payloadSha256, int payloadBytes, DateTime utcNow) =>
        new()
        {
            UserId = userId,
            DeviceId = deviceId,
            ClientBatchId = clientBatchId,
            SchemaVersion = schemaVersion,
            SessionId = sessionId,
            SampleCount = sampleCount,
            SamplesInserted = samplesInserted,
            LapCount = lapCount,
            PayloadSha256 = payloadSha256,
            PayloadBytes = payloadBytes,
            ReceivedAt = utcNow,
        };

    public void AttachRawObject(string key) => RawObjectKey = key;

    public void MarkProcessed(DateTime utcNow)
    {
        Status = IngestionBatchStatus.Processed;
        ProcessedAt = utcNow;
        LastError = null;
    }

    public void MarkAttemptFailed(string error)
    {
        Attempts++;
        LastError = error.Length > 1000 ? error[..1000] : error;
        Status = Attempts >= MaxAttempts ? IngestionBatchStatus.Failed : IngestionBatchStatus.Persisted;
        ClaimedAt = null;
    }

    /// <summary>Queues the batch to be processed again (e.g. after an analytics fix).</summary>
    public void RequestReprocess()
    {
        Status = IngestionBatchStatus.Persisted;
        Attempts = 0;
        LastError = null;
        ClaimedAt = null;
    }
}
