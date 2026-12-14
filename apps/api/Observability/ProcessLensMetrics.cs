using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace ProcessLens.Api.Observability;

/// <summary>Thread-safe in-process HTTP metrics rendered in Prometheus text format.</summary>
public sealed class ProcessLensMetrics
{
    private static readonly double[] Buckets =
        [0.01, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5];

    private readonly ConcurrentDictionary<string, long> _requests = new();
    private readonly ConcurrentDictionary<string, long> _durationCount = new();
    private readonly ConcurrentDictionary<string, long> _bucketCounts = new();
    private readonly ConcurrentDictionary<string, double> _durationSum = new();
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;

    public void Record(string method, int statusCode, TimeSpan duration)
    {
        var normalizedMethod = method.ToUpperInvariant();
        var statusClass = $"{statusCode / 100}xx";
        _requests.AddOrUpdate($"{normalizedMethod}|{statusClass}", 1, (_, v) => v + 1);
        _durationCount.AddOrUpdate(normalizedMethod, 1, (_, v) => v + 1);
        _durationSum.AddOrUpdate(
            normalizedMethod, duration.TotalSeconds, (_, v) => v + duration.TotalSeconds);
        foreach (var bucket in Buckets)
        {
            if (duration.TotalSeconds <= bucket)
            {
                _bucketCounts.AddOrUpdate(
                    $"{normalizedMethod}|{bucket.ToString(CultureInfo.InvariantCulture)}",
                    1, (_, v) => v + 1);
            }
        }
    }

    public string Render(long openAlerts, long measurements)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# HELP processlens_http_requests_total HTTP requests by method and status class.");
        builder.AppendLine("# TYPE processlens_http_requests_total counter");
        foreach (var entry in _requests.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var parts = entry.Key.Split('|');
            builder.AppendLine(
                $"processlens_http_requests_total{{method=\"{parts[0]}\",status_class=\"{parts[1]}\"}} {entry.Value}");
        }

        builder.AppendLine("# HELP processlens_http_request_duration_seconds HTTP request duration.");
        builder.AppendLine("# TYPE processlens_http_request_duration_seconds histogram");
        foreach (var method in _durationCount.Keys.OrderBy(item => item, StringComparer.Ordinal))
        {
            foreach (var bucket in Buckets)
            {
                var label = bucket.ToString(CultureInfo.InvariantCulture);
                var count = _bucketCounts.GetValueOrDefault($"{method}|{label}");
                builder.AppendLine(
                    $"processlens_http_request_duration_seconds_bucket{{method=\"{method}\",le=\"{label}\"}} {count}");
            }
            builder.AppendLine(
                $"processlens_http_request_duration_seconds_bucket{{method=\"{method}\",le=\"+Inf\"}} {_durationCount[method]}");
            builder.AppendLine(
                $"processlens_http_request_duration_seconds_sum{{method=\"{method}\"}} " +
                _durationSum.GetValueOrDefault(method).ToString("R", CultureInfo.InvariantCulture));
            builder.AppendLine(
                $"processlens_http_request_duration_seconds_count{{method=\"{method}\"}} {_durationCount[method]}");
        }

        builder.AppendLine("# HELP processlens_alerts_open Unacknowledged alerts (repository query capped at 500).");
        builder.AppendLine("# TYPE processlens_alerts_open gauge");
        builder.AppendLine($"processlens_alerts_open {openAlerts}");
        builder.AppendLine("# HELP processlens_measurements_total Measurements visible to the repository query (capped at 500).");
        builder.AppendLine("# TYPE processlens_measurements_total gauge");
        builder.AppendLine($"processlens_measurements_total {measurements}");
        builder.AppendLine("# HELP processlens_uptime_seconds Seconds since the API process started.");
        builder.AppendLine("# TYPE processlens_uptime_seconds gauge");
        builder.AppendLine(
            "processlens_uptime_seconds " +
            (DateTimeOffset.UtcNow - _startedAt).TotalSeconds
                .ToString("R", CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
