using ProcessLens.Api.Domain;
using Xunit;

namespace ProcessLens.Api.Tests;

public sealed class SpcEvaluatorTests
{
    private static readonly Sensor Sensor = new(
        Guid.Parse("20000000-0000-0000-0000-000000000001"),
        Guid.Parse("10000000-0000-0000-0000-000000000001"),
        "ETCH-TEMP",
        "Chamber temperature",
        "°C",
        65,
        60,
        70,
        60);

    [Fact]
    public void CalculateCapability_ReturnsCpAndCpkForStableProcess()
    {
        var capability = SpcEvaluator.CalculateCapability(
            [64, 65, 66, 64.5, 65.5, 65],
            Sensor.LowerSpecificationLimit,
            Sensor.UpperSpecificationLimit);

        Assert.Equal(6, capability.SampleSize);
        Assert.Equal(65, capability.Mean, precision: 6);
        Assert.NotNull(capability.Cp);
        Assert.NotNull(capability.Cpk);
        Assert.True(capability.Cpk > 1);
    }

    [Fact]
    public void CalculateCapability_RejectsInvalidSpecificationLimits()
    {
        Assert.Throws<ArgumentException>(() =>
            SpcEvaluator.CalculateCapability([1, 2, 3], 10, 10));
    }

    [Fact]
    public void Evaluate_FlagsMeasurementOutsideSpecificationAsCritical()
    {
        var measurements = CreateMeasurements([65, 65.2, 71]);

        var violations = SpcEvaluator.Evaluate(measurements, Sensor);

        var violation = Assert.Single(
            violations,
            item => item.Rule == "OutsideSpecification");
        Assert.Equal(AlertSeverity.Critical, violation.Severity);
        Assert.Equal(measurements[^1].Id, violation.MeasurementId);
    }

    [Fact]
    public void Evaluate_DetectsRunOfEightOnOneSideOfMean()
    {
        var measurements = CreateMeasurements(
            [60.5, 60.6, 60.7, 60.8, 66, 66.1, 66.2, 66.3, 66.4, 66.5, 66.6, 66.7]);

        var violations = SpcEvaluator.Evaluate(measurements, Sensor);

        Assert.Contains(violations, item => item.Rule == "RunOfEight");
    }

    [Fact]
    public void Evaluate_DetectsTrendOfSix()
    {
        var measurements = CreateMeasurements([63, 63.5, 64, 64.5, 65, 65.5]);

        var violations = SpcEvaluator.Evaluate(measurements, Sensor);

        Assert.Contains(violations, item => item.Rule == "TrendOfSix");
    }

    [Fact]
    public void Evaluate_IgnoresMissingMeasurementsForNumericRules()
    {
        var measurements = CreateMeasurements([65, null, 65.1, null, 64.9]);

        var violations = SpcEvaluator.Evaluate(measurements, Sensor);

        Assert.DoesNotContain(violations, item => item.Rule == "OutsideSpecification");
    }

    private static Measurement[] CreateMeasurements(IEnumerable<double?> values)
    {
        var start = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
        return values
            .Select((value, index) => new Measurement(
                Guid.NewGuid(),
                Sensor.EquipmentId,
                Sensor.Id,
                null,
                start.AddMinutes(index),
                value,
                value.HasValue ? MeasurementQuality.Good : MeasurementQuality.Missing,
                "unit-test"))
            .ToArray();
    }
}
