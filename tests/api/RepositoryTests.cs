using ProcessLens.Api.Data;
using ProcessLens.Api.Domain;
using Xunit;

namespace ProcessLens.Api.Tests;

public sealed class RepositoryTests
{
    [Fact]
    public void SeededRepository_ContainsSyntheticEquipmentSensorsAndMeasurements()
    {
        var repository = new InMemoryProcessLensRepository();

        var equipment = repository.GetEquipment();
        var sensors = repository.GetSensors();
        var measurements = repository.GetMeasurements(new MeasurementQuery(Take: 500));

        Assert.Equal(3, equipment.Count);
        Assert.Equal(4, sensors.Count);
        Assert.NotEmpty(measurements);
        Assert.All(measurements, measurement =>
            Assert.Equal("synthetic-seed", measurement.Source));
    }

    [Fact]
    public void GetMeasurements_FiltersByEquipmentAndOrdersNewestFirst()
    {
        var repository = new InMemoryProcessLensRepository();
        var equipment = repository.GetEquipment().First();

        var measurements = repository.GetMeasurements(
            new MeasurementQuery(EquipmentId: equipment.Id, Take: 20));

        Assert.NotEmpty(measurements);
        Assert.All(measurements, measurement =>
            Assert.Equal(equipment.Id, measurement.EquipmentId));
        Assert.Equal(
            measurements.OrderByDescending(item => item.Timestamp).Select(item => item.Id),
            measurements.Select(item => item.Id));
    }

    [Fact]
    public void GetEquipmentById_ReturnsNullForUnknownEquipment()
    {
        var repository = new InMemoryProcessLensRepository();

        Assert.Null(repository.GetEquipmentById(Guid.NewGuid()));
    }

    [Fact]
    public void GetAlerts_FiltersAcknowledgedState()
    {
        var repository = new InMemoryProcessLensRepository();

        var openAlerts = repository.GetAlerts(new AlertQuery(Acknowledged: false));
        var acknowledgedAlerts = repository.GetAlerts(new AlertQuery(Acknowledged: true));

        Assert.NotEmpty(openAlerts);
        Assert.All(openAlerts, alert => Assert.Null(alert.AcknowledgedAt));
        Assert.Empty(acknowledgedAlerts);
    }
}
