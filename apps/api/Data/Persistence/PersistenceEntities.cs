using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Data.Persistence;

/// <summary>
/// EF Core persistence entities. These are deliberately separate from the
/// positional domain records so EF can materialize and track them without
/// changing the public domain model.
/// </summary>
public sealed class EquipmentEntity
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public EquipmentStatus Status { get; set; }
    public DateTimeOffset InstalledAt { get; set; }

    public ICollection<SensorEntity> Sensors { get; set; } = new List<SensorEntity>();
    public ICollection<MeasurementEntity> Measurements { get; set; } = new List<MeasurementEntity>();
    public ICollection<AlertEntity> Alerts { get; set; } = new List<AlertEntity>();
}

public sealed class SensorEntity
{
    public Guid Id { get; set; }
    public Guid EquipmentId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public double Target { get; set; }
    public double LowerSpecificationLimit { get; set; }
    public double UpperSpecificationLimit { get; set; }
    public int SamplingIntervalSeconds { get; set; }

    public EquipmentEntity Equipment { get; set; } = null!;
    public ICollection<MeasurementEntity> Measurements { get; set; } = new List<MeasurementEntity>();
    public ICollection<AlertEntity> Alerts { get; set; } = new List<AlertEntity>();
}

public sealed class LotEntity
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Product { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public LotStatus Status { get; set; }

    public ICollection<MeasurementEntity> Measurements { get; set; } = new List<MeasurementEntity>();
    public ICollection<AlertEntity> Alerts { get; set; } = new List<AlertEntity>();
}

public sealed class MeasurementEntity
{
    public Guid Id { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid SensorId { get; set; }
    public Guid? LotId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public double? Value { get; set; }
    public MeasurementQuality Quality { get; set; }
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Persistence-only natural-key hash. A repeated ingestion of the same
    /// source/sensor/timestamp/lot reading is skipped instead of duplicated.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? NaturalKey { get; set; }
    public string? ItemFingerprint { get; set; }
    public string? ClientMeasurementId { get; set; }

    public EquipmentEntity Equipment { get; set; } = null!;
    public SensorEntity Sensor { get; set; } = null!;
    public LotEntity? Lot { get; set; }
    public ICollection<AlertEntity> Alerts { get; set; } = new List<AlertEntity>();
}

public sealed class AlertEntity
{
    public Guid Id { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid SensorId { get; set; }
    public Guid? MeasurementId { get; set; }
    public Guid? LotId { get; set; }
    public AlertSeverity Severity { get; set; }
    public string Rule { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public string? AcknowledgedBy { get; set; }
    public string? AcknowledgementComment { get; set; }

    /// <summary>Persistence-only natural-key hash used to skip duplicate alerts.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    public EquipmentEntity Equipment { get; set; } = null!;
    public SensorEntity Sensor { get; set; } = null!;
    public MeasurementEntity? Measurement { get; set; }
    public LotEntity? Lot { get; set; }
}

public sealed class AuditEventEntity
{
    public Guid Id { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public string Actor { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string Details { get; set; } = string.Empty;
}

public sealed class SimulationRunEntity
{
    public Guid Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public string Scenario { get; set; } = string.Empty;
    public int Seed { get; set; }
    public int RequestedPoints { get; set; }
    public int GeneratedMeasurements { get; set; }
    public int GeneratedAlerts { get; set; }

    /// <summary>
    /// Persistence-only hash of the deterministic simulation inputs. It makes
    /// an exact rerun idempotent even though the service creates a new run ID.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;
}

public sealed class MeasurementIngestionBatchEntity
{
    public string IdempotencyKey { get; set; } = string.Empty;
    public string RequestFingerprint { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; }
    public string ResponseJson { get; set; } = string.Empty;
}

internal static class PersistenceMapping
{
    public static Equipment ToDomain(this EquipmentEntity entity) => new(
        entity.Id,
        entity.Code,
        entity.Name,
        entity.Area,
        entity.Status,
        entity.InstalledAt);

    public static EquipmentEntity ToEntity(this Equipment domain) => new()
    {
        Id = domain.Id,
        Code = domain.Code,
        Name = domain.Name,
        Area = domain.Area,
        Status = domain.Status,
        InstalledAt = domain.InstalledAt
    };

    public static Sensor ToDomain(this SensorEntity entity) => new(
        entity.Id,
        entity.EquipmentId,
        entity.Code,
        entity.Name,
        entity.Unit,
        entity.Target,
        entity.LowerSpecificationLimit,
        entity.UpperSpecificationLimit,
        entity.SamplingIntervalSeconds);

    public static SensorEntity ToEntity(this Sensor domain) => new()
    {
        Id = domain.Id,
        EquipmentId = domain.EquipmentId,
        Code = domain.Code,
        Name = domain.Name,
        Unit = domain.Unit,
        Target = domain.Target,
        LowerSpecificationLimit = domain.LowerSpecificationLimit,
        UpperSpecificationLimit = domain.UpperSpecificationLimit,
        SamplingIntervalSeconds = domain.SamplingIntervalSeconds
    };

    public static Lot ToDomain(this LotEntity entity) => new(
        entity.Id,
        entity.Code,
        entity.Product,
        entity.StartedAt,
        entity.CompletedAt,
        entity.Status);

    public static LotEntity ToEntity(this Lot domain) => new()
    {
        Id = domain.Id,
        Code = domain.Code,
        Product = domain.Product,
        StartedAt = domain.StartedAt,
        CompletedAt = domain.CompletedAt,
        Status = domain.Status
    };

    public static Measurement ToDomain(this MeasurementEntity entity) => new(
        entity.Id,
        entity.EquipmentId,
        entity.SensorId,
        entity.LotId,
        entity.Timestamp,
        entity.Value,
        entity.Quality,
        entity.Source);

    public static MeasurementEntity ToEntity(this Measurement domain) => new()
    {
        Id = domain.Id,
        EquipmentId = domain.EquipmentId,
        SensorId = domain.SensorId,
        LotId = domain.LotId,
        Timestamp = domain.Timestamp,
        Value = domain.Value,
        Quality = domain.Quality,
        Source = domain.Source,
        IdempotencyKey = MeasurementIdempotencyKey(domain)
    };

    public static Alert ToDomain(this AlertEntity entity) => new(
        entity.Id,
        entity.EquipmentId,
        entity.SensorId,
        entity.MeasurementId,
        entity.LotId,
        entity.Severity,
        entity.Rule,
        entity.Message,
        entity.CreatedAt,
        entity.AcknowledgedAt,
        entity.AcknowledgedBy,
        entity.AcknowledgementComment);

    public static AlertEntity ToEntity(this Alert domain) => new()
    {
        Id = domain.Id,
        EquipmentId = domain.EquipmentId,
        SensorId = domain.SensorId,
        MeasurementId = domain.MeasurementId,
        LotId = domain.LotId,
        Severity = domain.Severity,
        Rule = domain.Rule,
        Message = domain.Message,
        CreatedAt = domain.CreatedAt,
        AcknowledgedAt = domain.AcknowledgedAt,
        AcknowledgedBy = domain.AcknowledgedBy,
        AcknowledgementComment = domain.AcknowledgementComment,
        IdempotencyKey = AlertIdempotencyKey(domain)
    };

    public static AuditEvent ToDomain(this AuditEventEntity entity) => new(
        entity.Id,
        entity.Timestamp,
        entity.Actor,
        entity.Action,
        entity.EntityType,
        entity.EntityId,
        entity.Details);

    public static AuditEventEntity ToEntity(this AuditEvent domain) => new()
    {
        Id = domain.Id,
        Timestamp = domain.Timestamp,
        Actor = domain.Actor,
        Action = domain.Action,
        EntityType = domain.EntityType,
        EntityId = domain.EntityId,
        Details = domain.Details
    };

    public static SimulationRun ToDomain(this SimulationRunEntity entity) => new(
        entity.Id,
        entity.StartedAt,
        entity.Scenario,
        entity.Seed,
        entity.RequestedPoints,
        entity.GeneratedMeasurements,
        entity.GeneratedAlerts);

    public static SimulationRunEntity ToEntity(
        this SimulationRun domain,
        IEnumerable<Measurement> measurements) => new()
    {
        Id = domain.Id,
        StartedAt = domain.StartedAt,
        Scenario = domain.Scenario,
        Seed = domain.Seed,
        RequestedPoints = domain.RequestedPoints,
        GeneratedMeasurements = domain.GeneratedMeasurements,
        GeneratedAlerts = domain.GeneratedAlerts,
        IdempotencyKey = SimulationRunIdempotencyKey(domain, measurements)
    };

    public static string MeasurementIdempotencyKey(Measurement measurement) => Hash(
        "measurement",
        measurement.Source.Trim().ToLowerInvariant(),
        measurement.SensorId.ToString("D"),
        measurement.Timestamp.UtcTicks.ToString(CultureInfo.InvariantCulture),
        measurement.LotId?.ToString("D") ?? string.Empty);

    public static string AlertIdempotencyKey(Alert alert) => Hash(
        "alert",
        alert.EquipmentId.ToString("D"),
        alert.SensorId.ToString("D"),
        alert.MeasurementId?.ToString("D") ?? string.Empty,
        alert.LotId?.ToString("D") ?? string.Empty,
        alert.Rule.Trim(),
        alert.CreatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
        alert.Message.Trim());

    public static string SimulationRunIdempotencyKey(
        SimulationRun run,
        IEnumerable<Measurement> measurements)
    {
        var sensorIds = measurements
            .Select(measurement => measurement.SensorId.ToString("D"))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal);

        return Hash(
            "simulation-run",
            run.Scenario.Trim().ToLowerInvariant(),
            run.Seed.ToString(CultureInfo.InvariantCulture),
            run.StartedAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            run.RequestedPoints.ToString(CultureInfo.InvariantCulture),
            string.Join(",", sensorIds));
    }

    private static string Hash(params string[] parts)
    {
        var payload = string.Join("\u001f", parts);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))
            .ToLowerInvariant();
    }
}
