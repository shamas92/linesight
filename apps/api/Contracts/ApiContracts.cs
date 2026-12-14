using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Contracts;

public sealed record HealthResponse(
    string Status,
    string Service,
    string DataMode,
    DateTimeOffset Timestamp);

public sealed record SensorResponse(
    Guid Id,
    Guid EquipmentId,
    string Code,
    string Name,
    string Unit,
    double Target,
    double LowerSpecificationLimit,
    double UpperSpecificationLimit,
    int SamplingIntervalSeconds)
{
    public static SensorResponse FromDomain(Sensor sensor) => new(
        sensor.Id,
        sensor.EquipmentId,
        sensor.Code,
        sensor.Name,
        sensor.Unit,
        sensor.Target,
        sensor.LowerSpecificationLimit,
        sensor.UpperSpecificationLimit,
        sensor.SamplingIntervalSeconds);
}

public sealed record EquipmentResponse(
    Guid Id,
    string Code,
    string Name,
    string Area,
    EquipmentStatus Status,
    DateTimeOffset InstalledAt,
    int SensorCount,
    int OpenAlertCount,
    DateTimeOffset? LatestMeasurementAt,
    IReadOnlyList<SensorResponse> Sensors);

public sealed record MeasurementResponse(
    Guid Id,
    Guid EquipmentId,
    Guid SensorId,
    Guid? LotId,
    DateTimeOffset Timestamp,
    double? Value,
    MeasurementQuality Quality,
    string Source)
{
    public static MeasurementResponse FromDomain(Measurement measurement) => new(
        measurement.Id,
        measurement.EquipmentId,
        measurement.SensorId,
        measurement.LotId,
        measurement.Timestamp,
        measurement.Value,
        measurement.Quality,
        measurement.Source);
}

public sealed record AlertResponse(
    Guid Id,
    Guid EquipmentId,
    Guid SensorId,
    Guid? MeasurementId,
    Guid? LotId,
    AlertSeverity Severity,
    string Rule,
    string Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt)
{
    public static AlertResponse FromDomain(Alert alert) => new(
        alert.Id,
        alert.EquipmentId,
        alert.SensorId,
        alert.MeasurementId,
        alert.LotId,
        alert.Severity,
        alert.Rule,
        alert.Message,
        alert.CreatedAt,
        alert.AcknowledgedAt);
}

public sealed record SimulationRunRequest(
    Guid? EquipmentId = null,
    Guid? SensorId = null,
    string Scenario = "Normal",
    int Points = 60,
    int Seed = 42,
    DateTimeOffset? StartTime = null);

public sealed record SimulationRunResponse(
    Guid Id,
    DateTimeOffset StartedAt,
    string Scenario,
    int Seed,
    int RequestedPoints,
    int GeneratedMeasurements,
    int GeneratedAlerts,
    IReadOnlyList<MeasurementResponse> Measurements,
    IReadOnlyList<AlertResponse> Alerts);

public sealed record DashboardEquipmentResponse(
    string Id,
    string Name,
    string Area,
    string Status,
    string Recipe,
    string LotId,
    int ThroughputPerHour,
    double YieldPercent,
    string LastSeen);

public sealed record DashboardMeasurementResponse(
    DateTimeOffset Timestamp,
    double? Value,
    string LotId,
    string EquipmentId);

public sealed record DashboardAlertResponse(
    string Id,
    string Severity,
    string EquipmentId,
    string LotId,
    string Rule,
    string Message,
    string DetectedAt,
    bool Acknowledged);

public sealed record DashboardControlLimitsResponse(
    double CenterLine,
    double UpperControlLimit,
    double LowerControlLimit,
    string Unit,
    string Metric);

public sealed record DashboardResponse(
    DateTimeOffset GeneratedAt,
    bool Synthetic,
    IReadOnlyList<DashboardEquipmentResponse> Equipment,
    IReadOnlyList<DashboardMeasurementResponse> Measurements,
    IReadOnlyList<DashboardAlertResponse> Alerts,
    DashboardControlLimitsResponse ControlLimits);
