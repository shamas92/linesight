namespace ProcessLens.Api.Domain;

public enum EquipmentStatus
{
    Running,
    Idle,
    Maintenance,
    Alarm
}

public enum MeasurementQuality
{
    Good,
    Suspect,
    Missing,
    Late
}

public enum LotStatus
{
    InProcess,
    Completed,
    OnHold
}

public enum AlertSeverity
{
    Info,
    Warning,
    Critical
}

public sealed record Equipment(
    Guid Id,
    string Code,
    string Name,
    string Area,
    EquipmentStatus Status,
    DateTimeOffset InstalledAt);

public sealed record Sensor(
    Guid Id,
    Guid EquipmentId,
    string Code,
    string Name,
    string Unit,
    double Target,
    double LowerSpecificationLimit,
    double UpperSpecificationLimit,
    int SamplingIntervalSeconds);

public sealed record Measurement(
    Guid Id,
    Guid EquipmentId,
    Guid SensorId,
    Guid? LotId,
    DateTimeOffset Timestamp,
    double? Value,
    MeasurementQuality Quality,
    string Source);

public sealed record Lot(
    Guid Id,
    string Code,
    string Product,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    LotStatus Status);

public sealed record Alert(
    Guid Id,
    Guid EquipmentId,
    Guid SensorId,
    Guid? MeasurementId,
    Guid? LotId,
    AlertSeverity Severity,
    string Rule,
    string Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt,
    string? AcknowledgedBy = null,
    string? AcknowledgementComment = null);

public sealed record AuditEvent(
    Guid Id,
    DateTimeOffset Timestamp,
    string Actor,
    string Action,
    string EntityType,
    Guid EntityId,
    string Details);

public sealed record SimulationRun(
    Guid Id,
    DateTimeOffset StartedAt,
    string Scenario,
    int Seed,
    int RequestedPoints,
    int GeneratedMeasurements,
    int GeneratedAlerts);
