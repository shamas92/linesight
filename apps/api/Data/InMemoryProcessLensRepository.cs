using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Data;

public sealed class InMemoryProcessLensRepository : IProcessLensRepository
{
    private readonly object _gate = new();
    private readonly List<Equipment> _equipment;
    private readonly List<Sensor> _sensors;
    private readonly List<Lot> _lots;
    private readonly List<Measurement> _measurements;
    private readonly List<Alert> _alerts;
    private readonly List<AuditEvent> _auditEvents;
    private readonly List<SimulationRun> _simulationRuns = [];

    public InMemoryProcessLensRepository()
        : this(DateTimeOffset.UtcNow)
    {
    }

    internal InMemoryProcessLensRepository(DateTimeOffset seedTime)
    {
        var etch = new Equipment(
            Guid.Parse("10000000-0000-0000-0000-000000000001"),
            "ETCH-01",
            "Synthetic Plasma Etcher",
            "Etch Bay",
            EquipmentStatus.Running,
            seedTime.AddYears(-2));
        var deposition = new Equipment(
            Guid.Parse("10000000-0000-0000-0000-000000000002"),
            "DEP-01",
            "Synthetic Deposition Tool",
            "Deposition Bay",
            EquipmentStatus.Running,
            seedTime.AddYears(-1));
        var metrology = new Equipment(
            Guid.Parse("10000000-0000-0000-0000-000000000003"),
            "MET-01",
            "Synthetic Metrology Station",
            "Metrology Lab",
            EquipmentStatus.Idle,
            seedTime.AddMonths(-8));

        _equipment = [etch, deposition, metrology];

        _sensors =
        [
            new Sensor(
                Guid.Parse("20000000-0000-0000-0000-000000000001"),
                etch.Id,
                "ETCH-TEMP",
                "Chamber temperature",
                "°C",
                65,
                60,
                70,
                60),
            new Sensor(
                Guid.Parse("20000000-0000-0000-0000-000000000002"),
                etch.Id,
                "ETCH-PRESS",
                "Chamber pressure",
                "mTorr",
                42,
                38,
                46,
                60),
            new Sensor(
                Guid.Parse("20000000-0000-0000-0000-000000000003"),
                deposition.Id,
                "DEP-RATE",
                "Deposition rate",
                "nm/min",
                12.5,
                11.5,
                13.5,
                60),
            new Sensor(
                Guid.Parse("20000000-0000-0000-0000-000000000004"),
                metrology.Id,
                "MET-CD",
                "Critical dimension",
                "nm",
                45,
                43,
                47,
                300)
        ];

        var activeLot = new Lot(
            Guid.Parse("30000000-0000-0000-0000-000000000001"),
            "LOT-SYN-2401",
            "Synthetic logic wafer",
            seedTime.AddHours(-6),
            null,
            LotStatus.InProcess);
        var completedLot = new Lot(
            Guid.Parse("30000000-0000-0000-0000-000000000002"),
            "LOT-SYN-2400",
            "Synthetic sensor wafer",
            seedTime.AddDays(-1),
            seedTime.AddHours(-8),
            LotStatus.Completed);

        _lots = [activeLot, completedLot];
        _measurements = SeedMeasurements(seedTime, activeLot.Id);
        _alerts = SeedAlerts(seedTime);
        _auditEvents =
        [
            new AuditEvent(
                Guid.Parse("50000000-0000-0000-0000-000000000001"),
                seedTime,
                "system",
                "SeededSyntheticData",
                "Repository",
                Guid.Empty,
                "In-memory repository initialized with synthetic ProcessLens data only.")
        ];
    }

    public IReadOnlyList<Equipment> GetEquipment()
    {
        lock (_gate)
        {
            return _equipment.OrderBy(item => item.Code).ToArray();
        }
    }

    public Equipment? GetEquipmentById(Guid equipmentId)
    {
        lock (_gate)
        {
            return _equipment.FirstOrDefault(item => item.Id == equipmentId);
        }
    }

    public IReadOnlyList<Sensor> GetSensors(Guid? equipmentId = null)
    {
        lock (_gate)
        {
            return _sensors
                .Where(sensor => equipmentId is null || sensor.EquipmentId == equipmentId)
                .OrderBy(sensor => sensor.Code)
                .ToArray();
        }
    }

    public Sensor? GetSensorById(Guid sensorId)
    {
        lock (_gate)
        {
            return _sensors.FirstOrDefault(sensor => sensor.Id == sensorId);
        }
    }

    public IReadOnlyList<Lot> GetLots()
    {
        lock (_gate)
        {
            return _lots.OrderByDescending(lot => lot.StartedAt).ToArray();
        }
    }

    public Lot? GetLotById(Guid lotId)
    {
        lock (_gate)
        {
            return _lots.FirstOrDefault(lot => lot.Id == lotId);
        }
    }

    public Alert? GetAlertById(Guid alertId)
    {
        lock (_gate)
        {
            return _alerts.FirstOrDefault(alert => alert.Id == alertId);
        }
    }

    public Alert? AcknowledgeAlert(
        Guid alertId,
        string actor,
        string? comment,
        DateTimeOffset timestamp)
    {
        lock (_gate)
        {
            var index = _alerts.FindIndex(alert => alert.Id == alertId);
            if (index < 0)
            {
                return null;
            }

            var existing = _alerts[index];
            if (existing.AcknowledgedAt.HasValue)
            {
                return existing;
            }

            var updated = existing with
            {
                AcknowledgedAt = timestamp,
                AcknowledgedBy = actor,
                AcknowledgementComment = comment
            };
            _alerts[index] = updated;
            _auditEvents.Add(new AuditEvent(
                Guid.NewGuid(),
                timestamp,
                actor,
                "AlertAcknowledged",
                "Alert",
                alertId,
                string.IsNullOrWhiteSpace(comment)
                    ? $"Alert acknowledged by {actor}."
                    : $"Alert acknowledged by {actor}: {comment}"));
            return updated;
        }
    }

    public IReadOnlyList<Measurement> GetMeasurements(MeasurementQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        lock (_gate)
        {
            return _measurements
                .Where(measurement =>
                    (query.EquipmentId is null || measurement.EquipmentId == query.EquipmentId) &&
                    (query.SensorId is null || measurement.SensorId == query.SensorId) &&
                    (query.LotId is null || measurement.LotId == query.LotId) &&
                    (query.From is null || measurement.Timestamp >= query.From) &&
                    (query.To is null || measurement.Timestamp <= query.To))
                .OrderByDescending(measurement => measurement.Timestamp)
                .Take(Math.Clamp(query.Take, 1, 500))
                .ToArray();
        }
    }

    public IReadOnlyList<Alert> GetAlerts(AlertQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        lock (_gate)
        {
            return _alerts
                .Where(alert =>
                    (query.EquipmentId is null || alert.EquipmentId == query.EquipmentId) &&
                    (query.Severity is null || alert.Severity == query.Severity) &&
                    (query.Acknowledged is null ||
                     (query.Acknowledged.Value
                         ? alert.AcknowledgedAt is not null
                         : alert.AcknowledgedAt is null)))
                .OrderByDescending(alert => alert.CreatedAt)
                .Take(Math.Clamp(query.Take, 1, 500))
                .ToArray();
        }
    }

    public IReadOnlyList<AuditEvent> GetAuditEvents(int take = 100)
    {
        lock (_gate)
        {
            return _auditEvents
                .OrderByDescending(auditEvent => auditEvent.Timestamp)
                .Take(Math.Clamp(take, 1, 500))
                .ToArray();
        }
    }

    public void AddMeasurements(IReadOnlyList<Measurement> measurements)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        lock (_gate)
        {
            var existingIds = _measurements.Select(item => item.Id).ToHashSet();
            _measurements.AddRange(measurements.Where(item => existingIds.Add(item.Id)));
        }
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

        lock (_gate)
        {
            _simulationRuns.Add(run);
            _measurements.AddRange(measurements);
            _alerts.AddRange(alerts);
            _auditEvents.Add(auditEvent);
        }
    }

    private List<Measurement> SeedMeasurements(DateTimeOffset seedTime, Guid lotId)
    {
        var measurements = new List<Measurement>();
        var random = new Random(20261214);

        foreach (var sensor in _sensors)
        {
            var specificationWidth =
                sensor.UpperSpecificationLimit - sensor.LowerSpecificationLimit;
            var standardDeviation = specificationWidth / 18;

            for (var index = 0; index < 48; index++)
            {
                var timestamp = seedTime.AddMinutes(-(47 - index) * 5);
                var wave = Math.Sin(index / 7.0) * standardDeviation * 0.7;
                var noise = NextGaussian(random) * standardDeviation;
                var value = sensor.Target + wave + noise;

                measurements.Add(new Measurement(
                    Guid.NewGuid(),
                    sensor.EquipmentId,
                    sensor.Id,
                    lotId,
                    timestamp,
                    Math.Round(value, 4),
                    MeasurementQuality.Good,
                    "synthetic-seed"));
            }
        }

        return measurements;
    }

    private List<Alert> SeedAlerts(DateTimeOffset seedTime)
    {
        var sensor = _sensors[0];
        return
        [
            new Alert(
                Guid.Parse("40000000-0000-0000-0000-000000000001"),
                sensor.EquipmentId,
                sensor.Id,
                null,
                _lots[0].Id,
                AlertSeverity.Info,
                "SyntheticBaseline",
                "Synthetic baseline established for ETCH-TEMP; no real equipment data is used.",
                seedTime.AddMinutes(-30),
                null)
        ];
    }

    private static double NextGaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
