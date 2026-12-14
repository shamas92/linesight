using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Data.Persistence;

/// <summary>
/// PostgreSQL persistence model for ProcessLens. Domain records remain the
/// application-facing model; these entities exist only at the EF boundary.
/// </summary>
public sealed class ProcessLensDbContext(DbContextOptions<ProcessLensDbContext> options)
    : DbContext(options)
{
    public DbSet<EquipmentEntity> Equipment => Set<EquipmentEntity>();
    public DbSet<SensorEntity> Sensors => Set<SensorEntity>();
    public DbSet<LotEntity> Lots => Set<LotEntity>();
    public DbSet<MeasurementEntity> Measurements => Set<MeasurementEntity>();
    public DbSet<AlertEntity> Alerts => Set<AlertEntity>();
    public DbSet<AuditEventEntity> AuditEvents => Set<AuditEventEntity>();
    public DbSet<SimulationRunEntity> SimulationRuns => Set<SimulationRunEntity>();
    public DbSet<MeasurementIngestionBatchEntity> MeasurementIngestionBatches =>
        Set<MeasurementIngestionBatchEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureEquipment(modelBuilder.Entity<EquipmentEntity>());
        ConfigureSensor(modelBuilder.Entity<SensorEntity>());
        ConfigureLot(modelBuilder.Entity<LotEntity>());
        ConfigureMeasurement(modelBuilder.Entity<MeasurementEntity>());
        ConfigureAlert(modelBuilder.Entity<AlertEntity>());
        ConfigureAuditEvent(modelBuilder.Entity<AuditEventEntity>());
        ConfigureSimulationRun(modelBuilder.Entity<SimulationRunEntity>());
        ConfigureMeasurementIngestionBatch(
            modelBuilder.Entity<MeasurementIngestionBatchEntity>());

        UseSnakeCaseColumnNames(modelBuilder);
    }

    private static void ConfigureEquipment(EntityTypeBuilder<EquipmentEntity> entity)
    {
        entity.ToTable("equipment");
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Code).HasMaxLength(64).IsRequired();
        entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
        entity.Property(item => item.Area).HasMaxLength(120).IsRequired();
        entity.Property(item => item.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        entity.Property(item => item.InstalledAt).IsRequired();

        entity.HasIndex(item => item.Code)
            .IsUnique()
            .HasDatabaseName("ux_equipment_code");
        entity.HasIndex(item => item.Status)
            .HasDatabaseName("ix_equipment_status");
    }

    private static void ConfigureSensor(EntityTypeBuilder<SensorEntity> entity)
    {
        entity.ToTable("sensors", table =>
        {
            table.HasCheckConstraint(
                "ck_sensors_specification_limits",
                "lower_specification_limit < upper_specification_limit");
            table.HasCheckConstraint(
                "ck_sensors_sampling_interval",
                "sampling_interval_seconds > 0");
        });
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Code).HasMaxLength(64).IsRequired();
        entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
        entity.Property(item => item.Unit).HasMaxLength(32).IsRequired();
        entity.Property(item => item.Target).IsRequired();
        entity.Property(item => item.LowerSpecificationLimit).IsRequired();
        entity.Property(item => item.UpperSpecificationLimit).IsRequired();
        entity.Property(item => item.SamplingIntervalSeconds).IsRequired();

        entity.HasOne(item => item.Equipment)
            .WithMany(item => item.Sensors)
            .HasForeignKey(item => item.EquipmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasIndex(item => item.Code)
            .IsUnique()
            .HasDatabaseName("ux_sensors_code");
        entity.HasIndex(item => new { item.EquipmentId, item.Code })
            .HasDatabaseName("ix_sensors_equipment_code");
    }

    private static void ConfigureLot(EntityTypeBuilder<LotEntity> entity)
    {
        entity.ToTable("lots", table =>
        {
            table.HasCheckConstraint(
                "ck_lots_completion_after_start",
                "completed_at IS NULL OR completed_at >= started_at");
        });
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Code).HasMaxLength(64).IsRequired();
        entity.Property(item => item.Product).HasMaxLength(160).IsRequired();
        entity.Property(item => item.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        entity.HasIndex(item => item.Code)
            .IsUnique()
            .HasDatabaseName("ux_lots_code");
        entity.HasIndex(item => new { item.Status, item.StartedAt })
            .HasDatabaseName("ix_lots_status_started_at");
    }

    private static void ConfigureMeasurement(EntityTypeBuilder<MeasurementEntity> entity)
    {
        entity.ToTable("measurements", table =>
        {
            table.HasCheckConstraint(
                "ck_measurements_missing_value",
                "(quality = 'Missing' AND value IS NULL) OR " +
                "(quality <> 'Missing' AND value IS NOT NULL)");
        });
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Quality)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        entity.Property(item => item.Source).HasMaxLength(80).IsRequired();
        entity.Property(item => item.IdempotencyKey).HasMaxLength(64).IsRequired();

        entity.HasOne(item => item.Equipment)
            .WithMany(item => item.Measurements)
            .HasForeignKey(item => item.EquipmentId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(item => item.Sensor)
            .WithMany(item => item.Measurements)
            .HasForeignKey(item => item.SensorId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(item => item.Lot)
            .WithMany(item => item.Measurements)
            .HasForeignKey(item => item.LotId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.Property(item => item.NaturalKey).HasMaxLength(512);
        entity.Property(item => item.ItemFingerprint).HasMaxLength(64);
        entity.Property(item => item.ClientMeasurementId).HasMaxLength(128);
        entity.HasIndex(item => item.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("ux_measurements_idempotency_key");
        entity.HasIndex(item => item.NaturalKey)
            .IsUnique()
            .HasFilter("natural_key IS NOT NULL")
            .HasDatabaseName("ux_measurements_natural_key");
        entity.HasIndex(item => new { item.EquipmentId, item.Timestamp })
            .IsDescending(false, true)
            .HasDatabaseName("ix_measurements_equipment_timestamp");
        entity.HasIndex(item => new { item.SensorId, item.Timestamp })
            .IsDescending(false, true)
            .HasDatabaseName("ix_measurements_sensor_timestamp");
        entity.HasIndex(item => new { item.LotId, item.Timestamp })
            .IsDescending(false, true)
            .HasDatabaseName("ix_measurements_lot_timestamp");
        entity.HasIndex(item => new { item.Quality, item.Timestamp })
            .IsDescending(false, true)
            .HasDatabaseName("ix_measurements_quality_timestamp");
    }

    private static void ConfigureAlert(EntityTypeBuilder<AlertEntity> entity)
    {
        entity.ToTable("alerts");
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Severity)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        entity.Property(item => item.Rule).HasMaxLength(120).IsRequired();
        entity.Property(item => item.Message).HasMaxLength(1000).IsRequired();
        entity.Property(item => item.AcknowledgedBy).HasMaxLength(80);
        entity.Property(item => item.AcknowledgementComment).HasMaxLength(500);
        entity.Property(item => item.IdempotencyKey).HasMaxLength(64).IsRequired();

        entity.HasOne(item => item.Equipment)
            .WithMany(item => item.Alerts)
            .HasForeignKey(item => item.EquipmentId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(item => item.Sensor)
            .WithMany(item => item.Alerts)
            .HasForeignKey(item => item.SensorId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(item => item.Measurement)
            .WithMany(item => item.Alerts)
            .HasForeignKey(item => item.MeasurementId)
            .OnDelete(DeleteBehavior.SetNull);
        entity.HasOne(item => item.Lot)
            .WithMany(item => item.Alerts)
            .HasForeignKey(item => item.LotId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.HasIndex(item => item.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("ux_alerts_idempotency_key");
        entity.HasIndex(item => new { item.EquipmentId, item.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("ix_alerts_equipment_created_at");
        entity.HasIndex(item => new { item.AcknowledgedAt, item.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("ix_alerts_acknowledged_created_at");
        entity.HasIndex(item => new { item.Severity, item.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("ix_alerts_severity_created_at");
        entity.HasIndex(item => item.MeasurementId)
            .HasDatabaseName("ix_alerts_measurement_id");
    }

    private static void ConfigureAuditEvent(EntityTypeBuilder<AuditEventEntity> entity)
    {
        entity.ToTable("audit_events");
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Actor).HasMaxLength(120).IsRequired();
        entity.Property(item => item.Action).HasMaxLength(120).IsRequired();
        entity.Property(item => item.EntityType).HasMaxLength(120).IsRequired();
        entity.Property(item => item.Details).HasMaxLength(2000).IsRequired();

        entity.HasIndex(item => item.Timestamp)
            .IsDescending()
            .HasDatabaseName("ix_audit_events_timestamp");
        entity.HasIndex(item => new { item.EntityType, item.EntityId, item.Timestamp })
            .IsDescending(false, false, true)
            .HasDatabaseName("ix_audit_events_entity_timestamp");
    }

    private static void ConfigureSimulationRun(EntityTypeBuilder<SimulationRunEntity> entity)
    {
        entity.ToTable("simulation_runs", table =>
        {
            table.HasCheckConstraint(
                "ck_simulation_runs_counts",
                "requested_points >= 0 AND generated_measurements >= 0 " +
                "AND generated_alerts >= 0");
        });
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).ValueGeneratedNever();

        entity.Property(item => item.Scenario).HasMaxLength(64).IsRequired();
        entity.Property(item => item.IdempotencyKey).HasMaxLength(64).IsRequired();

        entity.HasIndex(item => item.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("ux_simulation_runs_idempotency_key");
        entity.HasIndex(item => new { item.StartedAt, item.Scenario })
            .IsDescending(true, false)
            .HasDatabaseName("ix_simulation_runs_started_at_scenario");
    }

    private static void ConfigureMeasurementIngestionBatch(
        EntityTypeBuilder<MeasurementIngestionBatchEntity> entity)
    {
        entity.ToTable("measurement_ingestion_batches");
        entity.HasKey(item => item.IdempotencyKey);
        entity.Property(item => item.IdempotencyKey).HasMaxLength(128).IsRequired();
        entity.Property(item => item.RequestFingerprint).HasMaxLength(64).IsRequired();
        entity.Property(item => item.ResponseJson).IsRequired();
        entity.HasIndex(item => item.ReceivedAt)
            .IsDescending()
            .HasDatabaseName("ix_measurement_ingestion_batches_received_at");
    }

    private static void UseSnakeCaseColumnNames(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }
        }
    }

    private static string ToSnakeCase(string value)
    {
        var characters = new List<char>(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsUpper(character))
            {
                if (index > 0 &&
                    (char.IsLower(value[index - 1]) ||
                     char.IsDigit(value[index - 1]) ||
                     (index + 1 < value.Length && char.IsLower(value[index + 1]))))
                {
                    characters.Add('_');
                }

                characters.Add(char.ToLowerInvariant(character));
            }
            else
            {
                characters.Add(character);
            }
        }

        return new string(characters.ToArray());
    }
}
