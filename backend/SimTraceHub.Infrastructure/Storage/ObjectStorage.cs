using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using SimTraceHub.Application.Common;

namespace SimTraceHub.Infrastructure.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>"Local" (development) or "S3" (Amazon S3 / Cloudflare R2 / any S3-compatible service).</summary>
    public string Provider { get; set; } = "Local";
    public string LocalPath { get; set; } = "storage";
    public S3Settings S3 { get; set; } = new();

    public sealed class S3Settings
    {
        /// <summary>Custom endpoint, e.g. https://&lt;account&gt;.r2.cloudflarestorage.com. Empty = AWS.</summary>
        public string? ServiceUrl { get; set; }
        public string Bucket { get; set; } = string.Empty;
        public string Region { get; set; } = "auto";
        public string? AccessKey { get; set; }
        public string? SecretKey { get; set; }
    }
}

internal sealed class LocalFileObjectStorage(IOptions<StorageOptions> options) : IObjectStorage
{
    private string Root => Path.GetFullPath(options.Value.LocalPath);

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file, ct);
    }

    public Task<Stream?> GetAsync(string key, CancellationToken ct)
    {
        var path = Resolve(key);
        return Task.FromResult<Stream?>(File.Exists(path) ? File.OpenRead(path) : null);
    }

    /// <summary>Rejects keys that would escape the storage root.</summary>
    private string Resolve(string key)
    {
        var full = Path.GetFullPath(Path.Combine(Root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Invalid object key.", nameof(key));
        return full;
    }
}

internal sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly string _bucket;

    public S3ObjectStorage(IOptions<StorageOptions> options)
    {
        var s3 = options.Value.S3;
        if (string.IsNullOrWhiteSpace(s3.Bucket)) throw new InvalidOperationException("Storage:S3:Bucket is required.");

        var config = new AmazonS3Config { ForcePathStyle = true, AuthenticationRegion = s3.Region };
        if (!string.IsNullOrWhiteSpace(s3.ServiceUrl)) config.ServiceURL = s3.ServiceUrl;

        _client = string.IsNullOrWhiteSpace(s3.AccessKey)
            ? new AmazonS3Client(config)
            : new AmazonS3Client(new BasicAWSCredentials(s3.AccessKey, s3.SecretKey), config);
        _bucket = s3.Bucket;
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        await _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
        }, ct);
    }

    public async Task<Stream?> GetAsync(string key, CancellationToken ct)
    {
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, key, ct);
            var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, ct);
            buffer.Position = 0;
            return buffer;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public void Dispose() => _client.Dispose();
}
