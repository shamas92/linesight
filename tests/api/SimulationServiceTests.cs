using ProcessLens.Api.Contracts;
using ProcessLens.Api.Data;
using ProcessLens.Api.Domain;
using ProcessLens.Api.Services;
using Xunit;

namespace ProcessLens.Api.Tests;

public sealed class SimulationServiceTests
{
    [Fact]
    public void Run_WithValidRequest_GeneratesMeasurementsAndAuditEvent()
    {
        var repository = new InMemoryProcessLensRepository();
        var service = new SimulationService(repository);
        var sensor = repository.GetSensors().First();

        var result = service.Run(new SimulationRunRequest(
            EquipmentId: sensor.EquipmentId,
            SensorId: sensor.Id,
            Scenario: "Normal",
            Points: 25,
            Seed: 123,
            StartTime: DateTimeOffset.UtcNow.AddHours(-1)));

        Assert.True(result.IsValid);
        Assert.NotNull(result.Response);
        Assert.Equal(25, result.Response.GeneratedMeasurements);
        Assert.Equal(25, result.Response.Measurements.Count);
        Assert.Contains(
            repository.GetAuditEvents(),
            auditEvent => auditEvent.Action == "SimulationRun" &&
                          auditEvent.EntityId == result.Response.Id);
    }

    [Fact]
    public void Run_IsDeterministicForSameSeedAndStartTime()
    {
        var start = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
        var firstRepository = new InMemoryProcessLensRepository();
        var secondRepository = new InMemoryProcessLensRepository();
        var firstSensor = firstRepository.GetSensors().First();
        var secondSensor = secondRepository.GetSensors().First();
        var request = new SimulationRunRequest(
            SensorId: firstSensor.Id,
            Scenario: "Drift",
            Points: 30,
            Seed: 777,
            StartTime: start);

        var first = new SimulationService(firstRepository).Run(request);
        var second = new SimulationService(secondRepository).Run(
            request with { SensorId = secondSensor.Id });

        Assert.True(first.IsValid);
        Assert.True(second.IsValid);
        Assert.Equal(
            first.Response!.Measurements.Select(item => item.Value),
            second.Response!.Measurements.Select(item => item.Value));
    }

    [Fact]
    public void Run_SpikeScenario_CreatesCriticalSpecificationAlert()
    {
        var repository = new InMemoryProcessLensRepository();
        var service = new SimulationService(repository);

        var result = service.Run(new SimulationRunRequest(
            Scenario: "Spike",
            Points: 21,
            Seed: 42,
            StartTime: DateTimeOffset.UtcNow.AddHours(-1)));

        Assert.True(result.IsValid);
        Assert.Contains(
            result.Response!.Alerts,
            alert => alert.Rule == "OutsideSpecification" &&
                     alert.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void Run_MissingDataScenario_MarksSomeMeasurementsMissing()
    {
        var repository = new InMemoryProcessLensRepository();
        var service = new SimulationService(repository);

        var result = service.Run(new SimulationRunRequest(
            Scenario: "MissingData",
            Points: 30,
            Seed: 42,
            StartTime: DateTimeOffset.UtcNow.AddHours(-1)));

        Assert.True(result.IsValid);
        Assert.Contains(
            result.Response!.Measurements,
            measurement => measurement.Quality == MeasurementQuality.Missing &&
                           measurement.Value is null);
    }

    [Theory]
    [InlineData(0, "Normal")]
    [InlineData(501, "Normal")]
    [InlineData(10, "UnknownScenario")]
    public void Run_InvalidPointsOrScenario_ReturnsValidationErrors(
        int points,
        string scenario)
    {
        var repository = new InMemoryProcessLensRepository();
        var service = new SimulationService(repository);

        var result = service.Run(new SimulationRunRequest(
            Scenario: scenario,
            Points: points));

        Assert.False(result.IsValid);
        Assert.Null(result.Response);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Run_SensorFromDifferentEquipment_ReturnsValidationError()
    {
        var repository = new InMemoryProcessLensRepository();
        var service = new SimulationService(repository);
        var equipment = repository.GetEquipment();
        var sensorFromOtherEquipment = repository
            .GetSensors(equipment[1].Id)
            .First();

        var result = service.Run(new SimulationRunRequest(
            EquipmentId: equipment[0].Id,
            SensorId: sensorFromOtherEquipment.Id,
            Scenario: "Normal",
            Points: 10));

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            error => error.Field == nameof(SimulationRunRequest.SensorId));
    }
}
