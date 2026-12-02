using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Devices;
using SimTraceHub.Domain.Identity;
using SimTraceHub.Domain.Ingestion;
using SimTraceHub.Domain.Sessions;
using SimTraceHub.Domain.Subscriptions;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Infrastructure.Persistence;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        // Existing drivers get the same default as new ones (sharing on); false is still written explicitly.
        b.Property(x => x.ShareLaps).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.Country).HasMaxLength(2);
        b.Property(x => x.EmailSystem).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.EmailPersonal).HasDefaultValue(true).HasSentinel(true);
        b.ToTable("Users");
        b.Property(x => x.Email).HasMaxLength(User.EmailMaxLength).IsRequired();
        b.Property(x => x.NormalizedEmail).HasMaxLength(User.EmailMaxLength).IsRequired();
        b.HasIndex(x => x.NormalizedEmail).IsUnique();
        b.Property(x => x.DisplayName).HasMaxLength(User.DisplayNameMaxLength).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
        b.Property(x => x.Units).HasMaxLength(16).IsRequired();
        b.Property(x => x.TimeZone).HasMaxLength(64).IsRequired();
        b.Property(x => x.AccentColor).HasMaxLength(16).IsRequired().HasDefaultValue("green");
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.FamilyId);
        b.HasIndex(x => new { x.UserId, x.RevokedAt });
        b.Property(x => x.RevokedReason).HasMaxLength(32);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> b)
    {
        b.ToTable("Devices");
        b.Property(x => x.Name).HasMaxLength(Device.NameMaxLength).IsRequired();
        b.Property(x => x.AppVersion).HasMaxLength(32);
        b.Property(x => x.Platform).HasMaxLength(32);
        b.Property(x => x.KeyPrefix).HasMaxLength(16).IsRequired();
        b.Property(x => x.KeyHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.MachineId).HasMaxLength(Device.MachineIdMaxLength);
        b.HasIndex(x => x.KeyPrefix).IsUnique();
        b.HasIndex(x => new { x.UserId, x.Status });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SimulatorConfiguration : IEntityTypeConfiguration<Simulator>
{
    public void Configure(EntityTypeBuilder<Simulator> b)
    {
        b.ToTable("Simulators");
        b.Property(x => x.Code).HasMaxLength(CatalogCode.MaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class TrackConfiguration : IEntityTypeConfiguration<Track>
{
    public void Configure(EntityTypeBuilder<Track> b)
    {
        b.ToTable("Tracks");
        b.Property(x => x.Code).HasMaxLength(CatalogCode.MaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.HasIndex(x => new { x.SimulatorId, x.Code }).IsUnique();
        b.HasOne(x => x.Simulator).WithMany().HasForeignKey(x => x.SimulatorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.LimitsJson).HasColumnType("jsonb");
    }
}

internal sealed class TrackLimitRequestConfiguration : IEntityTypeConfiguration<TrackLimitRequest>
{
    public void Configure(EntityTypeBuilder<TrackLimitRequest> b)
    {
        b.ToTable("TrackLimitRequests");
        b.HasIndex(x => new { x.TrackId, x.UserId }).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne(x => x.Track).WithMany().HasForeignKey(x => x.TrackId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<SimTraceHub.Domain.Identity.User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CarConfiguration : IEntityTypeConfiguration<Car>
{
    public void Configure(EntityTypeBuilder<Car> b)
    {
        b.ToTable("Cars");
        b.Property(x => x.Code).HasMaxLength(CatalogCode.MaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.CarClass).HasMaxLength(40);
        b.HasIndex(x => new { x.SimulatorId, x.Code }).IsUnique();
        b.HasOne(x => x.Simulator).WithMany().HasForeignKey(x => x.SimulatorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SessionConfiguration : IEntityTypeConfiguration<RaceSession>
{
    public void Configure(EntityTypeBuilder<RaceSession> b)
    {
        b.ToTable("Sessions");
        b.Property(x => x.ClientSessionId).HasMaxLength(RaceSession.ClientSessionIdMaxLength).IsRequired();
        b.Property(x => x.SessionType).HasMaxLength(RaceSession.SessionTypeMaxLength);
        b.HasIndex(x => new { x.DeviceId, x.ClientSessionId }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.StartedAt });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Simulator).WithMany().HasForeignKey(x => x.SimulatorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Track).WithMany().HasForeignKey(x => x.TrackId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Car).WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Laps).WithOne(x => x.Session).HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Laps).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LapConfiguration : IEntityTypeConfiguration<Lap>
{
    public void Configure(EntityTypeBuilder<Lap> b)
    {
        b.ToTable("Laps");
        b.Property(x => x.TrackCondition).HasMaxLength(8);
        b.Property(x => x.Kind).HasMaxLength(8);
        b.Property(x => x.TyreCompound).HasMaxLength(Lap.MaxCompoundLength);
        b.HasIndex(x => new { x.SessionId, x.LapNumber }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.IsValid, x.LapTimeMs });
        b.HasOne(x => x.Result).WithOne().HasForeignKey<LapResult>(x => x.LapId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LapResultConfiguration : IEntityTypeConfiguration<LapResult>
{
    public void Configure(EntityTypeBuilder<LapResult> b)
    {
        b.ToTable("LapResults");
        b.HasIndex(x => x.LapId).IsUnique();
        b.HasIndex(x => x.UserId);
    }
}

internal sealed class TelemetrySampleConfiguration : IEntityTypeConfiguration<TelemetrySample>
{
    public void Configure(EntityTypeBuilder<TelemetrySample> b)
    {
        // Hypertable (see migration). The time column must be part of every unique index.
        b.ToTable("TelemetrySamples");
        b.HasKey(x => new { x.SessionId, x.Time });
        b.HasIndex(x => new { x.SessionId, x.LapNumber, x.Time });
        b.Property(x => x.Extra).HasColumnType("jsonb");
        b.HasOne<RaceSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PackedLapTelemetryConfiguration : IEntityTypeConfiguration<PackedLapTelemetry>
{
    public void Configure(EntityTypeBuilder<PackedLapTelemetry> b)
    {
        b.ToTable("PackedLapTelemetry");
        b.HasKey(x => new { x.SessionId, x.LapNumber });
        b.Property(x => x.Data).IsRequired();
        b.HasOne<RaceSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IngestionBatchConfiguration : IEntityTypeConfiguration<IngestionBatch>
{
    public void Configure(EntityTypeBuilder<IngestionBatch> b)
    {
        b.ToTable("IngestionBatches");
        b.HasIndex(x => new { x.DeviceId, x.ClientBatchId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.ReceivedAt });
        b.HasIndex(x => new { x.UserId, x.ClientBatchId });
        b.Property(x => x.PayloadSha256).HasMaxLength(64).IsRequired();
        b.Property(x => x.RawObjectKey).HasMaxLength(300);
        b.Property(x => x.LastError).HasMaxLength(1000);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<RaceSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> b)
    {
        b.ToTable("Subscriptions");
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
