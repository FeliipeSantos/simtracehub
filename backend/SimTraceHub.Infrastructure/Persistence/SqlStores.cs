using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Ingestion;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Infrastructure.Persistence;

/// <summary>Get-or-create catalog rows with INSERT ... ON CONFLICT, safe under concurrent ingestion.</summary>
internal sealed class CatalogResolver(AppDbContext db) : ICatalogResolver
{
    public async Task<(Guid SimulatorId, Guid TrackId, Guid CarId)> ResolveAsync(string simulatorCode, string trackCode, string carCode,
        CancellationToken ct)
    {
        var sim = CatalogCode.Normalize(simulatorCode);
        var track = CatalogCode.Normalize(trackCode);
        var car = CatalogCode.Normalize(carCode);

        var simId = await UpsertAsync(
            "INSERT INTO simulators (id, code, name, created_at) VALUES ({0}, {1}, {1}, now()) ON CONFLICT (code) DO NOTHING",
            "SELECT id AS \"Value\" FROM simulators WHERE code = {0}", [sim], ct);
        var trackId = await UpsertAsync(
            "INSERT INTO tracks (id, simulator_id, code, name, created_at) VALUES ({0}, {1}, {2}, {3}, now()) ON CONFLICT (simulator_id, code) DO NOTHING",
            "SELECT id AS \"Value\" FROM tracks WHERE simulator_id = {0} AND code = {1}", [simId, track], ct, CatalogNames.Track(sim, track));
        var carId = await UpsertAsync(
            "INSERT INTO cars (id, simulator_id, code, name, created_at) VALUES ({0}, {1}, {2}, {3}, now()) ON CONFLICT (simulator_id, code) DO NOTHING",
            "SELECT id AS \"Value\" FROM cars WHERE simulator_id = {0} AND code = {1}", [simId, car], ct, CatalogNames.Car(sim, car));

        return (simId, trackId, carId);
    }

    private async Task<Guid> UpsertAsync(string insertSql, string selectSql, object[] keys, CancellationToken ct, string? name = null)
    {
        object[] insertArgs = name is null ? [Guid.CreateVersion7(), .. keys] : [Guid.CreateVersion7(), .. keys, name];
        await db.Database.ExecuteSqlRawAsync(insertSql, insertArgs, ct);
        return await db.Database.SqlQueryRaw<Guid>(selectSql, keys).SingleAsync(ct);
    }
}

/// <summary>
/// Bulk telemetry insert via binary COPY into a temporary table, then INSERT ... ON CONFLICT DO NOTHING so overlapping
/// samples from retried or overlapping batches are ignored. Runs on the DbContext connection, inside its transaction.
/// </summary>
internal sealed class NpgsqlTelemetryWriter(AppDbContext db) : ITelemetryWriter
{
    private const string Columns =
        "session_id, time, lap_number, distance_meters, speed_kph, throttle, brake, rpm, gear, steering_angle, " +
        "position_x, position_y, position_z, tyre_temp_fl, tyre_temp_fr, tyre_temp_rl, tyre_temp_rr, extra";

    public async Task<int> WriteAsync(IReadOnlyList<TelemetrySample> samples, CancellationToken ct)
    {
        if (samples.Count == 0) return 0;
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Telemetry must be written inside a transaction.");

        var conn = (NpgsqlConnection)db.Database.GetDbConnection();

        await using (var create = new NpgsqlCommand(
                         "CREATE TEMP TABLE IF NOT EXISTS tmp_telemetry (LIKE telemetry_samples INCLUDING DEFAULTS) ON COMMIT DROP; " +
                         "TRUNCATE tmp_telemetry;", conn))
        {
            await create.ExecuteNonQueryAsync(ct);
        }

        await using (var importer = await conn.BeginBinaryImportAsync($"COPY tmp_telemetry ({Columns}) FROM STDIN (FORMAT BINARY)", ct))
        {
            foreach (var s in samples)
            {
                await importer.StartRowAsync(ct);
                await importer.WriteAsync(s.SessionId, NpgsqlDbType.Uuid, ct);
                await importer.WriteAsync(s.Time, NpgsqlDbType.TimestampTz, ct);
                await importer.WriteAsync(s.LapNumber, NpgsqlDbType.Integer, ct);
                await WriteNullable(importer, s.DistanceMeters, ct);
                await WriteNullable(importer, s.SpeedKph, ct);
                await WriteNullable(importer, s.Throttle, ct);
                await WriteNullable(importer, s.Brake, ct);
                await WriteNullable(importer, s.Rpm, ct);
                if (s.Gear is null) await importer.WriteNullAsync(ct);
                else await importer.WriteAsync(s.Gear.Value, NpgsqlDbType.Smallint, ct);
                await WriteNullable(importer, s.SteeringAngle, ct);
                await WriteNullable(importer, s.PositionX, ct);
                await WriteNullable(importer, s.PositionY, ct);
                await WriteNullable(importer, s.PositionZ, ct);
                await WriteNullable(importer, s.TyreTempFl, ct);
                await WriteNullable(importer, s.TyreTempFr, ct);
                await WriteNullable(importer, s.TyreTempRl, ct);
                await WriteNullable(importer, s.TyreTempRr, ct);
                if (s.Extra is null) await importer.WriteNullAsync(ct);
                else await importer.WriteAsync(s.Extra, NpgsqlDbType.Jsonb, ct);
            }
            await importer.CompleteAsync(ct);
        }

        await using var insert = new NpgsqlCommand(
            $"INSERT INTO telemetry_samples ({Columns}) SELECT {Columns} FROM tmp_telemetry ON CONFLICT DO NOTHING", conn);
        return await insert.ExecuteNonQueryAsync(ct);
    }

    private static Task WriteNullable(NpgsqlBinaryImporter importer, float? value, CancellationToken ct) =>
        value is null ? importer.WriteNullAsync(ct) : importer.WriteAsync(value.Value, NpgsqlDbType.Real, ct);
}

/// <summary>Claims batches with FOR UPDATE SKIP LOCKED so several workers never process the same batch.</summary>
internal sealed class SqlBatchClaimer(AppDbContext db, TimeProvider clock) : IBatchClaimer
{
    public async Task<IReadOnlyList<Guid>> ClaimPendingAsync(int max, TimeSpan staleAfter, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var staleBefore = now - staleAfter;
        const string sql = """
            UPDATE ingestion_batches SET status = {0}, claimed_at = {1}
            WHERE id IN (
                SELECT id FROM ingestion_batches
                WHERE status = {2} OR (status = {0} AND claimed_at < {3})
                ORDER BY received_at
                LIMIT {4}
                FOR UPDATE SKIP LOCKED)
            RETURNING id AS "Value"
            """;
        return await db.Database.SqlQueryRaw<Guid>(sql,
                (int)IngestionBatchStatus.Processing, now, (int)IngestionBatchStatus.Persisted, staleBefore, max)
            .ToListAsync(ct);
    }
}
