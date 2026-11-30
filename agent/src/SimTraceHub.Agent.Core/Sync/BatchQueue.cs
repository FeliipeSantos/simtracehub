using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sync;

/// <summary>A batch waiting on disk: gzip of the JSON body plus the SHA-256 (hex) of the uncompressed JSON.</summary>
public sealed record QueuedBatch(string Path, Guid BatchId, string Sha256);

/// <summary>
/// Durable FIFO of batches on disk. A batch is written (atomically) before any upload attempt and deleted only after
/// the platform acknowledges it, so nothing is lost if the PC, the network or the platform goes down.
/// Retries reuse the same file, hence the same batchId: the API deduplicates them.
/// </summary>
public sealed class BatchQueue
{
    private readonly string _pending;
    private readonly string _rejected;
    private readonly long _maxBytes;
    private long _sequence;

    public BatchQueue(string root, long maxBytes = 2L * 1024 * 1024 * 1024)
    {
        _pending = Path.Combine(root, "pending");
        _rejected = Path.Combine(root, "rejected");
        _maxBytes = maxBytes;
        Directory.CreateDirectory(_pending);
        Directory.CreateDirectory(_rejected);
        _sequence = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;
    }

    public event Action? Enqueued;

    public int PendingCount => Directory.EnumerateFiles(_pending, "*.json.gz").Count();
    public int RejectedCount => Directory.EnumerateFiles(_rejected, "*.json.gz").Count();

    public QueuedBatch Enqueue(TelemetryBatch batch)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(batch, TelemetryBatch.Json);
        var sha = Convert.ToHexStringLower(SHA256.HashData(json));
        var seq = Interlocked.Increment(ref _sequence);
        var name = $"{seq:D20}_{batch.BatchId:N}_{sha}.json.gz";
        var path = Path.Combine(_pending, name);
        var temp = path + ".tmp";

        using (var file = File.Create(temp))
        using (var gz = new GZipStream(file, CompressionLevel.Optimal))
            gz.Write(json);
        File.Move(temp, path);

        EnforceLimit();
        Enqueued?.Invoke();
        return new QueuedBatch(path, batch.BatchId, sha);
    }

    /// <summary>Oldest pending batches first.</summary>
    public IReadOnlyList<QueuedBatch> Peek(int max)
    {
        return Directory.EnumerateFiles(_pending, "*.json.gz")
            .Order(StringComparer.Ordinal)
            .Take(max)
            .Select(Parse)
            .Where(b => b is not null)
            .Select(b => b!)
            .ToList();
    }

    public void Acknowledge(QueuedBatch batch) => TryDelete(batch.Path);

    /// <summary>The platform refused the batch permanently (400/409): keep it aside for diagnosis, never resend.</summary>
    public void Reject(QueuedBatch batch, string reason)
    {
        try
        {
            var target = Path.Combine(_rejected, Path.GetFileName(batch.Path));
            File.Move(batch.Path, target, overwrite: true);
            File.WriteAllText(target + ".reason.txt", reason);
        }
        catch (IOException)
        {
            TryDelete(batch.Path);
        }
    }

    public static byte[] ReadBody(QueuedBatch batch) => File.ReadAllBytes(batch.Path);

    private static QueuedBatch? Parse(string path)
    {
        var parts = Path.GetFileName(path).Split('_');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[1], "N", out var id)) return null;
        var sha = parts[2].Split('.')[0];
        return sha.Length == 64 ? new QueuedBatch(path, id, sha) : null;
    }

    /// <summary>Protects the disk: beyond the limit the oldest batches are discarded (and logged by the caller).</summary>
    private void EnforceLimit()
    {
        var files = new DirectoryInfo(_pending).GetFiles("*.json.gz").OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        var total = files.Sum(f => f.Length);
        foreach (var f in files)
        {
            if (total <= _maxBytes) break;
            total -= f.Length;
            TryDelete(f.FullName);
            Dropped++;
        }
    }

    public int Dropped { get; private set; }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}
