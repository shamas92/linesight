using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Ingestion;

public sealed record PreparedMeasurementIngestionItem(
    MeasurementIngestionItemRequest Request,
    Measurement Measurement,
    string NaturalKey,
    string ItemFingerprint);

public sealed record PreparedMeasurementBatch(
    string IdempotencyKey,
    string RequestFingerprint,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<PreparedMeasurementIngestionItem> Items);

public enum MeasurementIngestionStoreDisposition
{
    Committed,
    Replayed,
    Conflict
}

public sealed record MeasurementIngestionStoreResult(
    MeasurementIngestionStoreDisposition Disposition,
    MeasurementBatchIngestionResponse? Response = null,
    IReadOnlyList<MeasurementIngestionConflict>? Conflicts = null);

/// <summary>
/// Atomic persistence boundary. Implementations must perform the
/// idempotency-key lookup, natural-key duplicate/conflict checks, insertion
/// of new measurements, and storage of the replay response in one atomic
/// unit. A check-then-insert sequence outside a transaction/lock is not a
/// valid implementation.
/// </summary>
public interface IMeasurementIngestionStore
{
    Task<MeasurementIngestionStoreResult> CommitAsync(
        PreparedMeasurementBatch batch,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Thread-safe in-memory store for tests and local fallback. It is not a
/// production substitute for PostgreSQL because state is process-local.
/// </summary>
public sealed class InMemoryMeasurementIngestionStore : IMeasurementIngestionStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, StoredBatch> _batchesByKey =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, StoredMeasurement> _measurementsByNaturalKey =
        new(StringComparer.Ordinal);

    public InMemoryMeasurementIngestionStore(
        IEnumerable<Measurement>? existingMeasurements = null)
    {
        if (existingMeasurements is null)
        {
            return;
        }

        foreach (var measurement in existingMeasurements)
        {
            // Seeded/domain rows have no client ID. Their synthetic natural
            // key prevents accidental replacement while allowing inspection.
            var naturalKey = string.Join('|',
                measurement.EquipmentId.ToString("D"),
                measurement.SensorId.ToString("D"),
                MeasurementIngestionFingerprint.NormalizeSource(measurement.Source),
                $"existing:{measurement.Id:D}");
            _measurementsByNaturalKey[naturalKey] = new StoredMeasurement(
                measurement,
                ItemFingerprintForExisting(measurement));
        }
    }

    public IReadOnlyList<Measurement> SnapshotMeasurements()
    {
        lock (_gate)
        {
            return _measurementsByNaturalKey.Values
                .Select(item => item.Measurement)
                .OrderBy(item => item.Timestamp)
                .ThenBy(item => item.Id)
                .ToArray();
        }
    }

    public Task<MeasurementIngestionStoreResult> CommitAsync(
        PreparedMeasurementBatch batch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_batchesByKey.TryGetValue(batch.IdempotencyKey, out var existingBatch))
            {
                if (string.Equals(
                        existingBatch.RequestFingerprint,
                        batch.RequestFingerprint,
                        StringComparison.Ordinal))
                {
                    var replay = existingBatch.Response with
                    {
                        Outcome = MeasurementBatchOutcome.Replayed
                    };
                    return Task.FromResult(new MeasurementIngestionStoreResult(
                        MeasurementIngestionStoreDisposition.Replayed,
                        replay));
                }

                return Task.FromResult(Conflict(
                    "idempotency_key_reused",
                    "The Idempotency-Key was already used with a different measurement batch."));
            }

            var conflicts = new List<MeasurementIngestionConflict>();
            foreach (var item in batch.Items)
            {
                if (_measurementsByNaturalKey.TryGetValue(item.NaturalKey, out var existing) &&
                    !string.Equals(
                        existing.ItemFingerprint,
                        item.ItemFingerprint,
                        StringComparison.Ordinal))
                {
                    conflicts.Add(new MeasurementIngestionConflict(
                        "measurement_identity_conflict",
                        "A measurement with the same equipment, sensor, source and client ID already exists with different values.",
                        item.Request.ClientMeasurementId,
                        existing.Measurement.Id));
                }
            }

            if (conflicts.Count > 0)
            {
                return Task.FromResult(new MeasurementIngestionStoreResult(
                    MeasurementIngestionStoreDisposition.Conflict,
                    Conflicts: conflicts));
            }

            var itemResponses = new List<MeasurementIngestionItemResponse>(batch.Items.Count);
            var accepted = 0;
            foreach (var item in batch.Items)
            {
                if (_measurementsByNaturalKey.TryGetValue(item.NaturalKey, out var existing))
                {
                    itemResponses.Add(new MeasurementIngestionItemResponse(
                        item.Request.ClientMeasurementId,
                        existing.Measurement.Id,
                        MeasurementIngestionItemOutcome.Duplicate));
                    continue;
                }

                _measurementsByNaturalKey.Add(item.NaturalKey, new StoredMeasurement(
                    item.Measurement,
                    item.ItemFingerprint));
                accepted++;
                itemResponses.Add(new MeasurementIngestionItemResponse(
                    item.Request.ClientMeasurementId,
                    item.Measurement.Id,
                    MeasurementIngestionItemOutcome.Accepted));
            }

            var duplicates = itemResponses.Count - accepted;
            var outcome = accepted == 0
                ? MeasurementBatchOutcome.Duplicate
                : duplicates == 0
                    ? MeasurementBatchOutcome.Created
                    : MeasurementBatchOutcome.PartialDuplicate;
            var response = new MeasurementBatchIngestionResponse(
                batch.IdempotencyKey,
                batch.RequestFingerprint,
                outcome,
                batch.ReceivedAt,
                accepted,
                duplicates,
                itemResponses);

            _batchesByKey.Add(batch.IdempotencyKey, new StoredBatch(
                batch.RequestFingerprint,
                response));

            return Task.FromResult(new MeasurementIngestionStoreResult(
                MeasurementIngestionStoreDisposition.Committed,
                response));
        }
    }

    private static MeasurementIngestionStoreResult Conflict(string code, string message) =>
        new(
            MeasurementIngestionStoreDisposition.Conflict,
            Conflicts: [new MeasurementIngestionConflict(code, message)]);

    private static string ItemFingerprintForExisting(Measurement measurement)
    {
        var request = new MeasurementIngestionItemRequest(
            $"existing:{measurement.Id:D}",
            measurement.EquipmentId,
            measurement.SensorId,
            measurement.LotId,
            measurement.Timestamp,
            measurement.Value,
            measurement.Quality,
            measurement.Source);
        return MeasurementIngestionFingerprint.ForItem(request);
    }

    private sealed record StoredBatch(
        string RequestFingerprint,
        MeasurementBatchIngestionResponse Response);

    private sealed record StoredMeasurement(
        Measurement Measurement,
        string ItemFingerprint);
}
