using ProcessLens.Api.Contracts;
using ProcessLens.Api.Data;
using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Services;

public sealed record SimulationValidationError(string Field, string Message);

public sealed record SimulationResult(
    SimulationRunResponse? Response,
    IReadOnlyList<SimulationValidationError> Errors)
{
    public bool IsValid => Errors.Count == 0 && Response is not null;
}

public sealed class SimulationService(IProcessLensRepository repository)
{
    private static readonly string[] SupportedScenarios =
    [
        "Normal",
        "Drift",
        "Shift",
        "Spike",
        "MissingData"
    ];

    public SimulationResult Run(SimulationRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = Validate(request, out var sensor);
        if (errors.Count > 0 || sensor is null)
        {
            return new SimulationResult(null, errors);
        }

        var scenario = SupportedScenarios.First(
            item => string.Equals(item, request.Scenario, StringComparison.OrdinalIgnoreCase));
        var startedAt = request.StartTime ?? DateTimeOffset.UtcNow;
        var lot = repository.GetLots().FirstOrDefault(item => item.Status == LotStatus.InProcess);
        var random = new Random(request.Seed);
        var specificationWidth =
            sensor.UpperSpecificationLimit - sensor.LowerSpecificationLimit;
        var standardDeviation = specificationWidth / 18;
        var measurements = new List<Measurement>(request.Points);

        for (var index = 0; index < request.Points; index++)
        {
            var progress = request.Points == 1 ? 0 : (double)index / (request.Points - 1);
            var value = sensor.Target + (NextGaussian(random) * standardDeviation);
            var quality = MeasurementQuality.Good;

            switch (scenario)
            {
                case "Drift":
                    value += progress * specificationWidth * 0.42;
                    break;
                case "Shift":
                    if (progress >= 0.5)
                    {
                        value += specificationWidth * 0.28;
                    }
                    break;
                case "Spike":
                    if (index == request.Points / 2)
                    {
                        value = sensor.UpperSpecificationLimit + (specificationWidth * 0.18);
                        quality = MeasurementQuality.Suspect;
                    }
                    break;
                case "MissingData":
                    if (index % 9 == 4)
                    {
                        quality = MeasurementQuality.Missing;
                    }
                    else if (index % 13 == 7)
                    {
                        quality = MeasurementQuality.Late;
                    }
                    break;
            }

            measurements.Add(new Measurement(
                Guid.NewGuid(),
                sensor.EquipmentId,
                sensor.Id,
                lot?.Id,
                startedAt.AddSeconds(index * sensor.SamplingIntervalSeconds),
                quality == MeasurementQuality.Missing ? null : Math.Round(value, 4),
                quality,
                "synthetic-simulation"));
        }

        var violations = SpcEvaluator.Evaluate(measurements, sensor);
        var alerts = violations
            .Select(violation =>
            {
                var measurement = measurements.FirstOrDefault(
                    item => item.Id == violation.MeasurementId);
                return new Alert(
                    Guid.NewGuid(),
                    sensor.EquipmentId,
                    sensor.Id,
                    violation.MeasurementId,
                    measurement?.LotId,
                    violation.Severity,
                    violation.Rule,
                    violation.Message,
                    measurement?.Timestamp ?? startedAt,
                    null);
            })
            .ToArray();

        var run = new SimulationRun(
            Guid.NewGuid(),
            startedAt,
            scenario,
            request.Seed,
            request.Points,
            measurements.Count,
            alerts.Length);

        var auditEvent = new AuditEvent(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "api-user",
            "SimulationRun",
            nameof(SimulationRun),
            run.Id,
            $"Synthetic {scenario} simulation generated {measurements.Count} measurements " +
            $"and {alerts.Length} alerts for {sensor.Code} using seed {request.Seed}.");

        repository.AddSimulationResult(run, measurements, alerts, auditEvent);

        var response = new SimulationRunResponse(
            run.Id,
            run.StartedAt,
            run.Scenario,
            run.Seed,
            run.RequestedPoints,
            run.GeneratedMeasurements,
            run.GeneratedAlerts,
            measurements.Select(MeasurementResponse.FromDomain).ToArray(),
            alerts.Select(AlertResponse.FromDomain).ToArray());

        return new SimulationResult(response, []);
    }

    private List<SimulationValidationError> Validate(
        SimulationRunRequest request,
        out Sensor? sensor)
    {
        var errors = new List<SimulationValidationError>();
        sensor = null;

        if (request.Points is < 1 or > 500)
        {
            errors.Add(new SimulationValidationError(
                nameof(request.Points),
                "Points must be between 1 and 500."));
        }

        if (string.IsNullOrWhiteSpace(request.Scenario) ||
            !SupportedScenarios.Contains(request.Scenario, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add(new SimulationValidationError(
                nameof(request.Scenario),
                $"Scenario must be one of: {string.Join(", ", SupportedScenarios)}."));
        }

        Equipment? equipment = null;
        if (request.EquipmentId.HasValue)
        {
            equipment = repository.GetEquipmentById(request.EquipmentId.Value);
            if (equipment is null)
            {
                errors.Add(new SimulationValidationError(
                    nameof(request.EquipmentId),
                    "Equipment was not found."));
            }
        }

        if (request.SensorId.HasValue)
        {
            sensor = repository.GetSensorById(request.SensorId.Value);
            if (sensor is null)
            {
                errors.Add(new SimulationValidationError(
                    nameof(request.SensorId),
                    "Sensor was not found."));
            }
        }
        else if (equipment is not null)
        {
            sensor = repository.GetSensors(equipment.Id).FirstOrDefault();
            if (sensor is null)
            {
                errors.Add(new SimulationValidationError(
                    nameof(request.EquipmentId),
                    "Equipment has no sensors available for simulation."));
            }
        }
        else
        {
            sensor = repository.GetSensors().FirstOrDefault();
            if (sensor is null)
            {
                errors.Add(new SimulationValidationError(
                    nameof(request.SensorId),
                    "No sensors are available for simulation."));
            }
        }

        if (equipment is not null && sensor is not null && sensor.EquipmentId != equipment.Id)
        {
            errors.Add(new SimulationValidationError(
                nameof(request.SensorId),
                "Sensor does not belong to the selected equipment."));
        }

        if (request.StartTime.HasValue &&
            request.StartTime.Value > DateTimeOffset.UtcNow.AddDays(1))
        {
            errors.Add(new SimulationValidationError(
                nameof(request.StartTime),
                "StartTime cannot be more than one day in the future."));
        }

        return errors;
    }

    private static double NextGaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
