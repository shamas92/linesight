namespace ProcessLens.Api.Domain;

public sealed record SpcViolation(
    string Rule,
    AlertSeverity Severity,
    string Message,
    Guid? MeasurementId);

public sealed record ProcessCapability(
    int SampleSize,
    double Mean,
    double StandardDeviation,
    double? Cp,
    double? Cpk);

public static class SpcEvaluator
{
    public static ProcessCapability CalculateCapability(
        IEnumerable<double> values,
        double lowerSpecificationLimit,
        double upperSpecificationLimit)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (upperSpecificationLimit <= lowerSpecificationLimit)
        {
            throw new ArgumentException(
                "Upper specification limit must be greater than the lower limit.",
                nameof(upperSpecificationLimit));
        }

        var samples = values.Where(double.IsFinite).ToArray();
        if (samples.Length == 0)
        {
            return new ProcessCapability(0, 0, 0, null, null);
        }

        var mean = samples.Average();
        if (samples.Length < 2)
        {
            return new ProcessCapability(samples.Length, mean, 0, null, null);
        }

        var variance = samples.Sum(value => Math.Pow(value - mean, 2)) / (samples.Length - 1);
        var standardDeviation = Math.Sqrt(variance);
        if (standardDeviation <= double.Epsilon)
        {
            return new ProcessCapability(samples.Length, mean, 0, null, null);
        }

        var cp = (upperSpecificationLimit - lowerSpecificationLimit) / (6 * standardDeviation);
        var cpu = (upperSpecificationLimit - mean) / (3 * standardDeviation);
        var cpl = (mean - lowerSpecificationLimit) / (3 * standardDeviation);

        return new ProcessCapability(
            samples.Length,
            mean,
            standardDeviation,
            cp,
            Math.Min(cpu, cpl));
    }

    public static IReadOnlyList<SpcViolation> Evaluate(
        IReadOnlyList<Measurement> measurements,
        Sensor sensor)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        ArgumentNullException.ThrowIfNull(sensor);

        var ordered = measurements
            .Where(measurement => measurement.SensorId == sensor.Id)
            .OrderBy(measurement => measurement.Timestamp)
            .ToArray();

        var violations = new List<SpcViolation>();

        foreach (var measurement in ordered)
        {
            if (measurement.Value is not { } value || !double.IsFinite(value))
            {
                continue;
            }

            if (value < sensor.LowerSpecificationLimit || value > sensor.UpperSpecificationLimit)
            {
                violations.Add(new SpcViolation(
                    "OutsideSpecification",
                    AlertSeverity.Critical,
                    $"{sensor.Code} value {value:0.###} {sensor.Unit} is outside specification " +
                    $"[{sensor.LowerSpecificationLimit:0.###}, {sensor.UpperSpecificationLimit:0.###}] {sensor.Unit}.",
                    measurement.Id));
            }
        }

        var numeric = ordered
            .Where(measurement => measurement.Value.HasValue && double.IsFinite(measurement.Value.Value))
            .ToArray();

        if (numeric.Length >= 3)
        {
            var values = numeric.Select(measurement => measurement.Value!.Value).ToArray();
            var capability = CalculateCapability(
                values,
                sensor.LowerSpecificationLimit,
                sensor.UpperSpecificationLimit);

            if (capability.StandardDeviation > double.Epsilon)
            {
                var lowerControlLimit = capability.Mean - (3 * capability.StandardDeviation);
                var upperControlLimit = capability.Mean + (3 * capability.StandardDeviation);

                foreach (var measurement in numeric)
                {
                    var value = measurement.Value!.Value;
                    var alreadyOutsideSpecification =
                        value < sensor.LowerSpecificationLimit ||
                        value > sensor.UpperSpecificationLimit;

                    if (!alreadyOutsideSpecification &&
                        (value < lowerControlLimit || value > upperControlLimit))
                    {
                        violations.Add(new SpcViolation(
                            "BeyondThreeSigma",
                            AlertSeverity.Warning,
                            $"{sensor.Code} value {value:0.###} {sensor.Unit} is beyond the " +
                            $"three-sigma control limits [{lowerControlLimit:0.###}, {upperControlLimit:0.###}] {sensor.Unit}.",
                            measurement.Id));
                    }
                }
            }

            AddRunViolation(numeric, capability.Mean, sensor, violations);
            AddTrendViolation(numeric, sensor, violations);
        }

        return violations;
    }

    private static void AddRunViolation(
        IReadOnlyList<Measurement> numeric,
        double mean,
        Sensor sensor,
        ICollection<SpcViolation> violations)
    {
        const int runLength = 8;
        if (numeric.Count < runLength)
        {
            return;
        }

        for (var start = 0; start <= numeric.Count - runLength; start++)
        {
            var window = numeric.Skip(start).Take(runLength).ToArray();
            var allAbove = window.All(measurement => measurement.Value!.Value > mean);
            var allBelow = window.All(measurement => measurement.Value!.Value < mean);

            if (allAbove || allBelow)
            {
                var side = allAbove ? "above" : "below";
                violations.Add(new SpcViolation(
                    "RunOfEight",
                    AlertSeverity.Warning,
                    $"{sensor.Code} has eight consecutive points {side} the process mean.",
                    window[^1].Id));
                return;
            }
        }
    }

    private static void AddTrendViolation(
        IReadOnlyList<Measurement> numeric,
        Sensor sensor,
        ICollection<SpcViolation> violations)
    {
        const int trendLength = 6;
        if (numeric.Count < trendLength)
        {
            return;
        }

        for (var start = 0; start <= numeric.Count - trendLength; start++)
        {
            var values = numeric
                .Skip(start)
                .Take(trendLength)
                .Select(measurement => measurement.Value!.Value)
                .ToArray();

            var increasing = true;
            var decreasing = true;
            for (var index = 1; index < values.Length; index++)
            {
                increasing &= values[index] > values[index - 1];
                decreasing &= values[index] < values[index - 1];
            }

            if (increasing || decreasing)
            {
                var direction = increasing ? "increasing" : "decreasing";
                violations.Add(new SpcViolation(
                    "TrendOfSix",
                    AlertSeverity.Warning,
                    $"{sensor.Code} has six consecutive {direction} points.",
                    numeric[start + trendLength - 1].Id));
                return;
            }
        }
    }
}
