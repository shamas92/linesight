using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Data;

public sealed record MeasurementQuery(
    Guid? EquipmentId = null,
    Guid? SensorId = null,
    Guid? LotId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Take = 100);

public sealed record AlertQuery(
    Guid? EquipmentId = null,
    AlertSeverity? Severity = null,
    bool? Acknowledged = null,
    int Take = 100);

/// <summary>
/// Persistence boundary for ProcessLens.
///
/// The first implementation is deliberately in-memory and seeded with synthetic
/// data. PostgreSQL/EF Core can replace it later without changing endpoint or
/// simulation code.
/// </summary>
public interface IProcessLensRepository
{
    IReadOnlyList<Equipment> GetEquipment();

    Equipment? GetEquipmentById(Guid equipmentId);

    IReadOnlyList<Sensor> GetSensors(Guid? equipmentId = null);

    Sensor? GetSensorById(Guid sensorId);

    IReadOnlyList<Lot> GetLots();

    Lot? GetLotById(Guid lotId);

    Alert? GetAlertById(Guid alertId);

    Alert? AcknowledgeAlert(
        Guid alertId,
        string actor,
        string? comment,
        DateTimeOffset timestamp);

    IReadOnlyList<Measurement> GetMeasurements(MeasurementQuery query);

    IReadOnlyList<Alert> GetAlerts(AlertQuery query);

    IReadOnlyList<AuditEvent> GetAuditEvents(int take = 100);

    void AddMeasurements(IReadOnlyList<Measurement> measurements);

    void AddSimulationResult(
        SimulationRun run,
        IReadOnlyList<Measurement> measurements,
        IReadOnlyList<Alert> alerts,
        AuditEvent auditEvent);
}
