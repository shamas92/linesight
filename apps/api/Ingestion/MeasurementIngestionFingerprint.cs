using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ProcessLens.Api.Ingestion;

/// <summary>
/// Deterministic canonicalisation and SHA-256 fingerprinting. Item order,
/// timestamp offset representation, surrounding source whitespace, and
/// negative zero do not change the fingerprint.
/// </summary>
public static class MeasurementIngestionFingerprint
{
    public static string ForBatch(MeasurementBatchIngestionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var items = request.Measurements ?? [];
        var canonicalItems = items
            .Select(CanonicalItem)
            .OrderBy(value => value, StringComparer.Ordinal);
        return Sha256Hex("processlens.measurement-batch.v1\n" +
                         string.Join("\n", canonicalItems));
    }

    public static string ForItem(MeasurementIngestionItemRequest item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Sha256Hex("processlens.measurement-item.v1\n" + CanonicalItem(item));
    }

    /// <summary>
    /// Natural identity of a reading, independent of the batch
    /// Idempotency-Key. The same equipment/sensor/source/client ID is the
    /// same logical measurement even when retried in another batch.
    /// </summary>
    public static string NaturalKey(MeasurementIngestionItemRequest item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.Join('|',
            item.EquipmentId.ToString("D"),
            item.SensorId.ToString("D"),
            NormalizeSource(item.Source),
            item.ClientMeasurementId.Trim());
    }

    public static Guid DeterministicMeasurementId(string naturalKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(naturalKey);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            "processlens.measurement-id.v1\n" + naturalKey));
        var bytes = hash[..16];
        // Mark as a version-5-style, RFC 4122 variant UUID for readability.
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes);
    }

    internal static string CanonicalItem(MeasurementIngestionItemRequest item)
    {
        var value = item.Value switch
        {
            null => "null",
            0d => "0",
            double number => number.ToString("R", CultureInfo.InvariantCulture)
        };

        return string.Join('|',
            Escape(item.ClientMeasurementId.Trim()),
            item.EquipmentId.ToString("D"),
            item.SensorId.ToString("D"),
            item.LotId?.ToString("D") ?? "null",
            item.Timestamp.UtcTicks.ToString(CultureInfo.InvariantCulture),
            value,
            ((int)item.Quality).ToString(CultureInfo.InvariantCulture),
            Escape(NormalizeSource(item.Source)));
    }

    internal static string NormalizeSource(string? source) =>
        (source ?? string.Empty).Trim().ToLowerInvariant();

    private static string Escape(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\r", "\\r", StringComparison.Ordinal);

    private static string Sha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant();
}
