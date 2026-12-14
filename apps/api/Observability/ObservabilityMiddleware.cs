using System.Diagnostics;

namespace ProcessLens.Api.Observability;

/// <summary>
/// Correlation IDs, structured request logging (no bodies or secrets) and
/// HTTP metrics. Accepts a sanitized X-Correlation-ID or generates a GUID,
/// and always echoes it on the response.
/// </summary>
public sealed class ObservabilityMiddleware(
    RequestDelegate next,
    ILogger<ObservabilityMiddleware> logger,
    ProcessLensMetrics metrics)
{
    public const string CorrelationHeader = "X-Correlation-ID";
    public const string CorrelationItemKey = "ProcessLensCorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Sanitize(
            context.Request.Headers[CorrelationHeader].FirstOrDefault())
            ?? Guid.NewGuid().ToString();
        context.Items[CorrelationItemKey] = correlationId;
        context.Response.Headers[CorrelationHeader] = correlationId;

        var stopwatch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(
            new Dictionary<string, object> { ["CorrelationId"] = correlationId });
        try
        {
            await next(context);
        }
        finally
        {
            stopwatch.Stop();
            metrics.Record(
                context.Request.Method, context.Response.StatusCode, stopwatch.Elapsed);
            logger.LogInformation(
                "HTTP {Method} {Path} responded {StatusCode} in {DurationMs} ms " +
                "(correlation {CorrelationId})",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.StatusCode,
                Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
                correlationId);
        }
    }

    private static string? Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var trimmed = value.Trim();
        if (trimmed.Length is < 1 or > 64)
        {
            return null;
        }
        return trimmed.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.')
            ? trimmed
            : null;
    }
}
