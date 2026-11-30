using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SimTraceHub.Application.Devices;
using SimTraceHub.Application.Identity;
using SimTraceHub.Application.Ingestion;
using SimTraceHub.Application.Processing;

namespace SimTraceHub.Tests.Integration;

/// <summary>
/// Integration tests need PostgreSQL + TimescaleDB. Set TEST_DB_ADMIN_CONNECTION (done by
/// "docker compose --profile test run --rm backend-tests"); otherwise these tests are skipped.
/// </summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(ApiFixture.AdminConnection))
            Skip = "TEST_DB_ADMIN_CONNECTION not set (run via docker compose --profile test).";
    }
}

/// <summary>Boots the real API against a throwaway database (created and migrated once, dropped at the end).</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public static string? AdminConnection => Environment.GetEnvironmentVariable("TEST_DB_ADMIN_CONNECTION");

    private readonly string _database = "sth_test_" + Guid.NewGuid().ToString("N")[..12];
    private WebApplicationFactory<Program>? _factory;

    public WebApplicationFactory<Program> Factory => _factory ?? throw new InvalidOperationException("Integration DB not configured.");

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(AdminConnection)) return;

        await using (var admin = new NpgsqlConnection(AdminConnection))
        {
            await admin.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE {_database}", admin);
            await cmd.ExecuteNonQueryAsync();
        }

        var connection = new NpgsqlConnectionStringBuilder(AdminConnection) { Database = _database }.ConnectionString;
        var storage = Path.Combine(Path.GetTempPath(), _database);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", connection);
            b.UseSetting("Database:MigrateOnStartup", "true");
            b.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
            b.UseSetting("Storage:Provider", "Local");
            b.UseSetting("Storage:LocalPath", storage);
            b.UseSetting("RateLimiting:AuthPerMinute", "100000");
            b.UseSetting("Auth:RefreshReuseGraceSeconds", "0"); // test strict reuse detection
            b.UseSetting("RateLimiting:IngestionPerMinute", "100000");
        });
        _ = _factory.Server; // start + migrate
    }

    public async Task DisposeAsync()
    {
        if (_factory is null) return;
        await _factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(AdminConnection);
        await admin.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)", admin);
        await cmd.ExecuteNonQueryAsync();
    }

    public HttpClient Client() => Factory.CreateClient();

    public async Task<int> RunWorkerAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BatchProcessor>().ProcessPendingAsync(100, CancellationToken.None);
    }

    public async Task<long> ScalarAsync(string sql, params object[] args)
    {
        var connection = new NpgsqlConnectionStringBuilder(AdminConnection) { Database = _database }.ConnectionString;
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue($"p{i}", args[i]);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    // ---------- helpers ----------

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<(HttpClient Client, AuthResult Auth)> NewUserAsync(string? name = null)
    {
        var client = Client();
        var email = $"u{Guid.NewGuid():N}@example.test";
        var res = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "IntegrationTest123", name ?? "Test Driver"));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var auth = (await res.Content.ReadFromJsonAsync<AuthResult>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    public async Task<(HttpClient Device, DeviceRegistered Registration)> NewDeviceAsync(HttpClient user)
    {
        var res = await user.PostAsJsonAsync("/api/v1/devices/register", new RegisterDeviceRequest("Test rig", "1.0.0", "windows"));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var reg = (await res.Content.ReadFromJsonAsync<DeviceRegistered>(Json))!;
        var device = Client();
        device.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Device", reg.DeviceKey);
        return (device, reg);
    }

    /// <summary>Synthetic test batch (not real telemetry).</summary>
    public static TelemetryBatchV1 Batch(string? clientSessionId = null, int laps = 2, int samplesPerLap = 50, DateTime? start = null)
    {
        var t0 = start ?? DateTime.UtcNow.AddMinutes(-30);
        var batch = new TelemetryBatchV1
        {
            BatchId = Guid.NewGuid(),
            SchemaVersion = 1,
            Session = new BatchSessionV1
            {
                ClientSessionId = clientSessionId ?? "it-" + Guid.NewGuid().ToString("N"),
                Simulator = "it-sim", Track = "it-track", Car = "it-car", SessionType = "practice", StartedAt = t0,
            },
            Laps = [],
            Samples = [],
        };
        for (var lap = 1; lap <= laps; lap++)
        {
            batch.Laps.Add(new BatchLapV1 { LapNumber = lap, LapTimeMs = 60_000 + lap * 500, IsValid = true, SectorTimesMs = [20_000, 20_000, 20_000 + lap * 500], TrackCondition = "dry", TyreCompound = "dry_compound", AirTempC = 27.1f, TrackTempC = 27.8f });
            for (var i = 0; i < samplesPerLap; i++)
            {
                batch.Samples.Add(new BatchSampleV1
                {
                    T = t0.AddSeconds(lap * 100 + i * 0.05),
                    Lap = lap,
                    Distance = i * 10f,
                    Speed = 100 + i,
                    Throttle = i % 2 == 0 ? 1f : 0.3f,
                    Brake = i % 5 == 0 ? 0.6f : 0f,
                    Rpm = 6000,
                    Gear = 4,
                    Extra = new Dictionary<string, double> { ["fuel"] = 40 - i * 0.01 },
                });
            }
        }
        return batch;
    }

    public static ByteArrayContent JsonBody(object value, out string sha256, bool gzip = false)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var payload = bytes;
        if (gzip)
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(bytes);
            payload = ms.ToArray();
        }
        var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (gzip) content.Headers.ContentEncoding.Add("gzip");
        return content;
    }

    public static StringContent RawJson(string json) => new(json, Encoding.UTF8, "application/json");
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
