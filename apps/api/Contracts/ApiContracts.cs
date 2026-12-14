using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Contracts;

public sealed record HealthResponse(
    string Status,
    string Service,
    string DataMode,
    DateTimeOffset Timestamp);

public sealed record LoginRequest(string? Username = null, string? Password = null);

public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string Username,
    string Role);

public sealed record AuthMeResponse(bool AuthEnabled, string Username, string Role);

public sealed record ReadinessResponse(
    string Status,
    int EquipmentCount,
    string Database,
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
    DateTimeOffset? AcknowledgedAt,
    string? AcknowledgedBy = null,
    string? AcknowledgementComment = null)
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
        alert.AcknowledgedAt,
        alert.AcknowledgedBy,
        alert.AcknowledgementComment);
}

public sealed record AcknowledgeAlertRequest(
    string? Actor = null,
    string? Comment = null);

public sealed record AuditEventResponse(
    Guid Id,
    DateTimeOffset Timestamp,
    string Actor,
    string Action,
    string EntityType,
    Guid EntityId,
    string Details)
{
    public static AuditEventResponse FromDomain(AuditEvent auditEvent) => new(
        auditEvent.Id,
        auditEvent.Timestamp,
        auditEvent.Actor,
        auditEvent.Action,
        auditEvent.EntityType,
        auditEvent.EntityId,
        auditEvent.Details);
}

public sealed record LotResponse(
    Guid Id,
    string Code,
    string Product,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    LotStatus Status,
    int MeasurementCount,
    int MissingCount,
    int AlertCount,
    int OpenAlertCount,
    IReadOnlyList<string> EquipmentCodes,
    DateTimeOffset? LatestMeasurementAt);

public sealed record LotDetailResponse(
    Guid Id,
    string Code,
    string Product,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    LotStatus Status,
    int MeasurementCount,
    int MissingCount,
    int AlertCount,
    int OpenAlertCount,
    IReadOnlyList<string> EquipmentCodes,
    DateTimeOffset? LatestMeasurementAt,
    IReadOnlyList<MeasurementResponse> RecentMeasurements,
    IReadOnlyList<AlertResponse> RecentAlerts);

public sealed record EquipmentDetailResponse(
    EquipmentResponse Equipment,
    IReadOnlyList<string> LotCodes,
    IReadOnlyList<MeasurementResponse> RecentMeasurements,
    IReadOnlyList<AlertResponse> RecentAlerts,
    IReadOnlyList<AuditEventResponse> RecentAuditEvents);

public sealed record ExportMeasurementResponse(
    DateTimeOffset TimestampUtc,
    string EquipmentCode,
    string SensorCode,
    string LotCode,
    double? Value,
    string Unit,
    string Quality,
    string Source,
    bool Synthetic);

public sealed record MeasurementExportResponse(
    DateTimeOffset GeneratedAt,
    bool Synthetic,
    int Count,
    IReadOnlyList<ExportMeasurementResponse> Measurements);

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
    string Shift,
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
    bool Acknowledged,
    string? AcknowledgedBy = null,
    string? AcknowledgementComment = null);

public sealed record DashboardLotResponse(
    string Id,
    string Product,
    string Status,
    int MeasurementCount,
    int OpenAlertCount);

public sealed record DashboardAuditEventResponse(
    string Id,
    string Timestamp,
    string Actor,
    string Action,
    string EntityType,
    string EntityId,
    string Details);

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
    DashboardControlLimitsResponse ControlLimits,
    IReadOnlyList<DashboardLotResponse> Lots,
    IReadOnlyList<DashboardAuditEventResponse> AuditEvents);
