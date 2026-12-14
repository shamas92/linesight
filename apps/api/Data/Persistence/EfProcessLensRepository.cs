using Microsoft.EntityFrameworkCore;
using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Data.Persistence;

/// <summary>
/// Synchronous EF Core implementation of the existing repository contract.
/// Register this repository and <see cref="ProcessLensDbContext"/> as scoped;
/// a DbContext must not be shared as a singleton across requests.
/// </summary>
public sealed class EfProcessLensRepository(ProcessLensDbContext dbContext)
    : IProcessLensRepository
{
    public IReadOnlyList<Equipment> GetEquipment() => dbContext.Equipment
        .AsNoTracking()
        .OrderBy(item => item.Code)
        .ToArray()
        .Select(item => item.ToDomain())
        .ToArray();

    public Equipment? GetEquipmentById(Guid equipmentId) => dbContext.Equipment
        .AsNoTracking()
        .FirstOrDefault(item => item.Id == equipmentId)
        ?.ToDomain();

    public IReadOnlyList<Sensor> GetSensors(Guid? equipmentId = null)
    {
        var query = dbContext.Sensors.AsNoTracking();
        if (equipmentId.HasValue)
        {
            query = query.Where(item => item.EquipmentId == equipmentId.Value);
        }

        return query
            .OrderBy(item => item.Code)
            .ToArray()
            .Select(item => item.ToDomain())
            .ToArray();
    }

    public Sensor? GetSensorById(Guid sensorId) => dbContext.Sensors
        .AsNoTracking()
        .FirstOrDefault(item => item.Id == sensorId)
        ?.ToDomain();

    public IReadOnlyList<Lot> GetLots() => dbContext.Lots
        .AsNoTracking()
        .OrderByDescending(item => item.StartedAt)
        .ToArray()
        .Select(item => item.ToDomain())
        .ToArray();

    public Lot? GetLotById(Guid lotId) => dbContext.Lots
        .AsNoTracking()
        .FirstOrDefault(item => item.Id == lotId)
        ?.ToDomain();

    public Alert? GetAlertById(Guid alertId) => dbContext.Alerts
        .AsNoTracking()
        .FirstOrDefault(item => item.Id == alertId)
        ?.ToDomain();

    public Alert? AcknowledgeAlert(
        Guid alertId,
        string actor,
        string? comment,
        DateTimeOffset timestamp)
    {
        using var transaction = dbContext.Database.BeginTransaction();
        var alert = dbContext.Alerts.FirstOrDefault(item => item.Id == alertId);
        if (alert is null)
        {
            return null;
        }

        if (alert.AcknowledgedAt.HasValue)
        {
            return alert.ToDomain();
        }

        alert.AcknowledgedAt = timestamp;
        alert.AcknowledgedBy = actor;
        alert.AcknowledgementComment = comment;
        dbContext.AuditEvents.Add(new AuditEvent(
            Guid.NewGuid(),
            timestamp,
            actor,
            "AlertAcknowledged",
            "Alert",
            alertId,
            string.IsNullOrWhiteSpace(comment)
                ? $"Alert acknowledged by {actor}."
                : $"Alert acknowledged by {actor}: {comment}").ToEntity());
        dbContext.SaveChanges();
        transaction.Commit();
        return alert.ToDomain();
    }

    public IReadOnlyList<Measurement> GetMeasurements(MeasurementQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var measurements = dbContext.Measurements.AsNoTracking();
        if (query.EquipmentId.HasValue)
        {
            measurements = measurements.Where(
                item => item.EquipmentId == query.EquipmentId.Value);
        }

        if (query.SensorId.HasValue)
        {
            measurements = measurements.Where(
                item => item.SensorId == query.SensorId.Value);
        }

        if (query.LotId.HasValue)
        {
            measurements = measurements.Where(item => item.LotId == query.LotId.Value);
        }

        if (query.From.HasValue)
        {
            measurements = measurements.Where(item => item.Timestamp >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            measurements = measurements.Where(item => item.Timestamp <= query.To.Value);
        }

        return measurements
            .OrderByDescending(item => item.Timestamp)
            .ThenByDescending(item => item.Id)
            .Take(Math.Clamp(query.Take, 1, 500))
            .ToArray()
            .Select(item => item.ToDomain())
            .ToArray();
    }

    public IReadOnlyList<Alert> GetAlerts(AlertQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var alerts = dbContext.Alerts.AsNoTracking();
        if (query.EquipmentId.HasValue)
        {
            alerts = alerts.Where(item => item.EquipmentId == query.EquipmentId.Value);
        }

        if (query.Severity.HasValue)
        {
            alerts = alerts.Where(item => item.Severity == query.Severity.Value);
        }

        if (query.Acknowledged.HasValue)
        {
            alerts = query.Acknowledged.Value
                ? alerts.Where(item => item.AcknowledgedAt != null)
                : alerts.Where(item => item.AcknowledgedAt == null);
        }

        return alerts
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Take(Math.Clamp(query.Take, 1, 500))
            .ToArray()
            .Select(item => item.ToDomain())
            .ToArray();
    }

    public IReadOnlyList<AuditEvent> GetAuditEvents(int take = 100) => dbContext.AuditEvents
        .AsNoTracking()
        .OrderByDescending(item => item.Timestamp)
        .ThenByDescending(item => item.Id)
        .Take(Math.Clamp(take, 1, 500))
        .ToArray()
        .Select(item => item.ToDomain())
        .ToArray();

    public void AddMeasurements(IReadOnlyList<Measurement> measurements)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        AddMeasurementsIdempotently(measurements);
        dbContext.SaveChanges();
    }

    public void AddSimulationResult(
        SimulationRun run,
        IReadOnlyList<Measurement> measurements,
        IReadOnlyList<Alert> alerts,
        AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(measurements);
        ArgumentNullException.ThrowIfNull(alerts);
        ArgumentNullException.ThrowIfNull(auditEvent);

        using var transaction = dbContext.Database.BeginTransaction();

        var measurementIdMap = AddMeasurementsIdempotently(measurements);
        AddAlertsIdempotently(alerts, measurementIdMap);
        AddRunAndAuditIdempotently(run, measurements, auditEvent);

        dbContext.SaveChanges();
        transaction.Commit();
    }

    private Dictionary<Guid, Guid> AddMeasurementsIdempotently(
        IReadOnlyList<Measurement> measurements)
    {
        var idMap = new Dictionary<Guid, Guid>();
        if (measurements.Count == 0)
        {
            return idMap;
        }

        var candidates = measurements
            .GroupBy(item => item.Id)
            .Select(group => group.First())
            .ToArray();
        var candidateIds = candidates.Select(item => item.Id).ToArray();
        var candidateKeys = candidates
            .Select(PersistenceMapping.MeasurementIdempotencyKey)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var existing = dbContext.Measurements
            .AsNoTracking()
            .Where(item => candidateIds.Contains(item.Id) ||
                           candidateKeys.Contains(item.IdempotencyKey))
            .Select(item => new { item.Id, item.IdempotencyKey })
            .ToArray();
        var existingById = existing.ToDictionary(item => item.Id);
        var existingByKey = existing.ToDictionary(
            item => item.IdempotencyKey,
            StringComparer.Ordinal);
        var queuedKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var measurement in candidates)
        {
            var key = PersistenceMapping.MeasurementIdempotencyKey(measurement);
            if (existingById.ContainsKey(measurement.Id))
            {
                idMap[measurement.Id] = measurement.Id;
                continue;
            }

            if (existingByKey.TryGetValue(key, out var existingMeasurement))
            {
                idMap[measurement.Id] = existingMeasurement.Id;
                continue;
            }

            if (!queuedKeys.Add(key))
            {
                // Duplicate natural key inside this batch. Point alerts at the
                // first queued measurement with that key.
                var queued = candidates.First(item =>
                    PersistenceMapping.MeasurementIdempotencyKey(item) == key);
                idMap[measurement.Id] = queued.Id;
                continue;
            }

            dbContext.Measurements.Add(measurement.ToEntity());
            idMap[measurement.Id] = measurement.Id;
        }

        return idMap;
    }

    private void AddAlertsIdempotently(
        IReadOnlyList<Alert> alerts,
        IReadOnlyDictionary<Guid, Guid> measurementIdMap)
    {
        if (alerts.Count == 0)
        {
            return;
        }

        var remappedAlerts = alerts
            .Select(alert => alert.MeasurementId.HasValue &&
                             measurementIdMap.TryGetValue(
                                 alert.MeasurementId.Value,
                                 out var persistedMeasurementId)
                ? alert with { MeasurementId = persistedMeasurementId }
                : alert)
            .GroupBy(item => item.Id)
            .Select(group => group.First())
            .ToArray();

        var candidateIds = remappedAlerts.Select(item => item.Id).ToArray();
        var candidateKeys = remappedAlerts
            .Select(PersistenceMapping.AlertIdempotencyKey)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var existingIds = dbContext.Alerts
            .AsNoTracking()
            .Where(item => candidateIds.Contains(item.Id))
            .Select(item => item.Id)
            .ToHashSet();
        var existingKeys = dbContext.Alerts
            .AsNoTracking()
            .Where(item => candidateKeys.Contains(item.IdempotencyKey))
            .Select(item => item.IdempotencyKey)
            .ToHashSet(StringComparer.Ordinal);
        var queuedKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var alert in remappedAlerts)
        {
            var key = PersistenceMapping.AlertIdempotencyKey(alert);
            if (existingIds.Contains(alert.Id) ||
                existingKeys.Contains(key) ||
                !queuedKeys.Add(key))
            {
                continue;
            }

            dbContext.Alerts.Add(alert.ToEntity());
        }
    }

    private void AddRunAndAuditIdempotently(
        SimulationRun run,
        IReadOnlyList<Measurement> measurements,
        AuditEvent auditEvent)
    {
        var runEntity = run.ToEntity(measurements);
        var runExists = dbContext.SimulationRuns
            .AsNoTracking()
            .Any(item => item.Id == run.Id ||
                         item.IdempotencyKey == runEntity.IdempotencyKey);
        if (!runExists)
        {
            dbContext.SimulationRuns.Add(runEntity);
        }

        var auditExists = dbContext.AuditEvents
            .AsNoTracking()
            .Any(item => item.Id == auditEvent.Id);
        if (!auditExists)
        {
            // On an exact simulation rerun the run is skipped, but retaining
            // the new audit event records that the rerun was attempted.
            dbContext.AuditEvents.Add(auditEvent.ToEntity());
        }
    }
}
