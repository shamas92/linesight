using Microsoft.EntityFrameworkCore;
using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Data.Persistence;

/// <summary>
/// Inserts the deterministic synthetic ProcessLens baseline only when the
/// database has no ProcessLens rows yet. It never updates or tops up a
/// partially populated database.
/// </summary>
public static class ProcessLensSeedInitializer
{
    private static readonly Guid EtchId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid DepositionId =
        Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid MetrologyId =
        Guid.Parse("10000000-0000-0000-0000-000000000003");

    private static readonly Guid EtchTemperatureId =
        Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid EtchPressureId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid DepositionRateId =
        Guid.Parse("20000000-0000-0000-0000-000000000003");
    private static readonly Guid MetrologyCdId =
        Guid.Parse("20000000-0000-0000-0000-000000000004");

    private static readonly Guid ActiveLotId =
        Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid CompletedLotId =
        Guid.Parse("30000000-0000-0000-0000-000000000002");

    /// <summary>
    /// Seeds synthetic data if every ProcessLens table is empty.
    /// </summary>
    /// <param name="dbContext">Context connected to the migrated database.</param>
    /// <param name="seedTime">
    /// Optional anchor time. Supplying the same value always produces the same
    /// IDs, timestamps and measurement values. When omitted, the current UTC
    /// time truncated to the minute is used so the demo starts near "now".
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when seed rows were inserted.</returns>
    public static async Task<bool> InitializeAsync(
        ProcessLensDbContext dbContext,
        DateTimeOffset? seedTime = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (await HasAnyRowsAsync(dbContext, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var anchor = TruncateToMinute(seedTime ?? DateTimeOffset.UtcNow);
        var equipment = CreateEquipment(anchor);
        var sensors = CreateSensors();
        var lots = CreateLots(anchor);
        var measurements = CreateMeasurements(anchor, sensors);
        var alerts = CreateAlerts(anchor);
        var auditEvents = CreateAuditEvents(anchor);

        dbContext.Equipment.AddRange(equipment.Select(item => item.ToEntity()));
        dbContext.Sensors.AddRange(sensors.Select(item => item.ToEntity()));
        dbContext.Lots.AddRange(lots.Select(item => item.ToEntity()));
        dbContext.Measurements.AddRange(measurements.Select(item => item.ToEntity()));
        dbContext.Alerts.AddRange(alerts.Select(item => item.ToEntity()));
        dbContext.AuditEvents.AddRange(auditEvents.Select(item => item.ToEntity()));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static async Task<bool> HasAnyRowsAsync(
        ProcessLensDbContext dbContext,
        CancellationToken cancellationToken) =>
        await dbContext.Equipment.AnyAsync(cancellationToken) ||
        await dbContext.Sensors.AnyAsync(cancellationToken) ||
        await dbContext.Lots.AnyAsync(cancellationToken) ||
        await dbContext.Measurements.AnyAsync(cancellationToken) ||
        await dbContext.Alerts.AnyAsync(cancellationToken) ||
        await dbContext.AuditEvents.AnyAsync(cancellationToken) ||
        await dbContext.SimulationRuns.AnyAsync(cancellationToken);

    private static Equipment[] CreateEquipment(DateTimeOffset seedTime) =>
    [
        new Equipment(
            EtchId,
            "ETCH-01",
            "Synthetic Plasma Etcher",
            "Etch Bay",
            EquipmentStatus.Running,
            seedTime.AddYears(-2)),
        new Equipment(
            DepositionId,
            "DEP-01",
            "Synthetic Deposition Tool",
            "Deposition Bay",
            EquipmentStatus.Running,
            seedTime.AddYears(-1)),
        new Equipment(
            MetrologyId,
            "MET-01",
            "Synthetic Metrology Station",
            "Metrology Lab",
            EquipmentStatus.Idle,
            seedTime.AddMonths(-8))
    ];

    private static Sensor[] CreateSensors() =>
    [
        new Sensor(
            EtchTemperatureId,
            EtchId,
            "ETCH-TEMP",
            "Chamber temperature",
            "°C",
            65,
            60,
            70,
            60),
        new Sensor(
            EtchPressureId,
            EtchId,
            "ETCH-PRESS",
            "Chamber pressure",
            "mTorr",
            42,
            38,
            46,
            60),
        new Sensor(
            DepositionRateId,
            DepositionId,
            "DEP-RATE",
            "Deposition rate",
            "nm/min",
            12.5,
            11.5,
            13.5,
            60),
        new Sensor(
            MetrologyCdId,
            MetrologyId,
            "MET-CD",
            "Critical dimension",
            "nm",
            45,
            43,
            47,
            300)
    ];

    private static Lot[] CreateLots(DateTimeOffset seedTime) =>
    [
        new Lot(
            ActiveLotId,
            "LOT-SYN-2401",
            "Synthetic logic wafer",
            seedTime.AddHours(-6),
            null,
            LotStatus.InProcess),
        new Lot(
            CompletedLotId,
            "LOT-SYN-2400",
            "Synthetic sensor wafer",
            seedTime.AddDays(-1),
            seedTime.AddHours(-8),
            LotStatus.Completed)
    ];

    private static Measurement[] CreateMeasurements(
        DateTimeOffset seedTime,
        IReadOnlyList<Sensor> sensors)
    {
        var measurements = new List<Measurement>(sensors.Count * 48);

        for (var sensorIndex = 0; sensorIndex < sensors.Count; sensorIndex++)
        {
            var sensor = sensors[sensorIndex];
            var specificationWidth =
                sensor.UpperSpecificationLimit - sensor.LowerSpecificationLimit;
            var standardDeviation = specificationWidth / 18;

            for (var index = 0; index < 48; index++)
            {
                // A fixed trigonometric pattern replaces Random so the seed
                // is byte-for-byte repeatable for a supplied anchor time.
                var wave = Math.Sin((index + sensorIndex * 3) / 7.0) *
                           standardDeviation * 0.7;
                var ripple = Math.Cos((index * 2 + sensorIndex) / 5.0) *
                             standardDeviation * 0.35;
                var value = sensor.Target + wave + ripple;

                measurements.Add(new Measurement(
                    SeedMeasurementId(sensorIndex, index),
                    sensor.EquipmentId,
                    sensor.Id,
                    ActiveLotId,
                    seedTime.AddMinutes(-(47 - index) * 5),
                    Math.Round(value, 4),
                    MeasurementQuality.Good,
                    "synthetic-seed"));
            }
        }

        return measurements.ToArray();
    }

    private static Alert[] CreateAlerts(DateTimeOffset seedTime) =>
    [
        new Alert(
            Guid.Parse("40000000-0000-0000-0000-000000000001"),
            EtchId,
            EtchTemperatureId,
            null,
            ActiveLotId,
            AlertSeverity.Info,
            "SyntheticBaseline",
            "Synthetic baseline established for ETCH-TEMP; no real equipment data is used.",
            seedTime.AddMinutes(-30),
            null)
    ];

    private static AuditEvent[] CreateAuditEvents(DateTimeOffset seedTime) =>
    [
        new AuditEvent(
            Guid.Parse("50000000-0000-0000-0000-000000000001"),
            seedTime,
            "system",
            "SeededSyntheticData",
            "Repository",
            Guid.Empty,
            "PostgreSQL repository initialized with synthetic ProcessLens data only.")
    ];

    private static Guid SeedMeasurementId(int sensorIndex, int measurementIndex) =>
        Guid.Parse(
            $"60000000-0000-0000-{sensorIndex + 1:x4}-{measurementIndex + 1:x12}");

    private static DateTimeOffset TruncateToMinute(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(
            utc.Year,
            utc.Month,
            utc.Day,
            utc.Hour,
            utc.Minute,
            0,
            TimeSpan.Zero);
    }
}
