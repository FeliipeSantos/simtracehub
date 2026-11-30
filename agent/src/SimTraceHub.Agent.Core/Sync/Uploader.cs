namespace SimTraceHub.Agent.Core.Sync;

/// <summary>
/// Drains the disk queue in order. Network/5xx errors back off exponentially (2 s → 5 min) and keep the batch;
/// 401 pauses uploads until the user pairs again; 400/409 set the batch aside. With nothing to send it asks the platform
/// whether the device is still connected, so a disconnection made on the site is noticed without playing.
/// </summary>
public sealed class Uploader(BatchQueue queue, PlatformClient client, Func<string?> deviceKey, Action<string> log)
{
    private static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    /// <summary>How often an idle agent checks that it is still connected.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _signal = new(0);
    private TimeSpan _backoff = MinBackoff;

    public UploadResult? LastResult { get; private set; }
    public DateTimeOffset? LastSuccessAt { get; private set; }
    public long Uploaded { get; private set; }
    public bool PausedUnauthorized { get; private set; }

    /// <summary>Wakes the loop (new batch queued, or the device was paired again).</summary>
    public void Signal()
    {
        if (_signal.CurrentCount == 0) _signal.Release();
    }

    public void ResumeAfterPairing()
    {
        PausedUnauthorized = false;
        _backoff = MinBackoff;
        Signal();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var delay = await DrainOnceAsync(ct);
            try
            {
                await _signal.WaitAsync(delay, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Uploads what it can and returns how long to wait before trying again.</summary>
    public async Task<TimeSpan> DrainOnceAsync(CancellationToken ct)
    {
        var key = deviceKey();
        if (key is null || PausedUnauthorized) return TimeSpan.FromSeconds(30);

        var answered = false; // an upload just answered: the key is known to be valid
        while (!ct.IsCancellationRequested)
        {
            var next = queue.Peek(1);
            if (next.Count == 0)
            {
                _backoff = MinBackoff;
                if (!answered && await client.CheckAsync(key, ct) is { } check && deviceKey() == key)
                {
                    if (check.Outcome == UploadOutcome.Unauthorized) Pause();
                    LastResult = check;
                }
                return CheckInterval;
            }

            var batch = next[0];
            byte[] body;
            try
            {
                body = BatchQueue.ReadBody(batch);
            }
            catch (IOException)
            {
                return MinBackoff;
            }

            var result = await client.UploadAsync(key, batch, body, ct);
            LastResult = result;
            answered = true;
            switch (result.Outcome)
            {
                case UploadOutcome.Accepted:
                    queue.Acknowledge(batch);
                    Uploaded++;
                    LastSuccessAt = DateTimeOffset.UtcNow;
                    _backoff = MinBackoff;
                    continue;

                case UploadOutcome.Rejected:
                    log($"Batch {batch.BatchId} rejected by the platform ({result.StatusCode}): {result.Detail}");
                    queue.Reject(batch, $"{result.StatusCode}: {result.Detail}");
                    continue;

                case UploadOutcome.Unauthorized:
                    // Ignored when the user signed in again while this request was in flight.
                    if (deviceKey() != key) return MinBackoff;
                    Pause();
                    return TimeSpan.FromSeconds(30);

                default:
                    var wait = _backoff;
                    _backoff = TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, _backoff.Ticks * 2));
                    log($"Upload failed ({result.StatusCode?.ToString() ?? "network"}); retrying in {wait.TotalSeconds:0}s. {result.Detail}");
                    return wait;
            }
        }
        return MinBackoff;
    }

    private void Pause()
    {
        log("Device key rejected (401). Uploads paused until the agent is paired again.");
        PausedUnauthorized = true;
    }
}
