using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProcessLens.Api.Ingestion;

namespace ProcessLens.Api.Data.Persistence;

/// <summary>
/// PostgreSQL-backed atomic ingestion store. Batch replay records and
/// measurement natural keys are protected by unique indexes; the whole
/// commit runs in one serializable transaction.
/// </summary>
public sealed class EfMeasurementIngestionStore(ProcessLensDbContext db)
    : IMeasurementIngestionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<MeasurementIngestionStoreResult> CommitAsync(
        PreparedMeasurementBatch batch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var existingBatch = await db.MeasurementIngestionBatches
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.IdempotencyKey == batch.IdempotencyKey,
                cancellationToken);
        if (existingBatch is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (!string.Equals(
                    existingBatch.RequestFingerprint,
                    batch.RequestFingerprint,
                    StringComparison.Ordinal))
            {
                return Conflict(
                    "idempotency_key_reused",
                    "The Idempotency-Key was already used with a different measurement batch.");
            }

            var replay = JsonSerializer.Deserialize<MeasurementBatchIngestionResponse>(
                existingBatch.ResponseJson, JsonOptions)! with
            {
                Outcome = MeasurementBatchOutcome.Replayed
            };
            return new MeasurementIngestionStoreResult(
                MeasurementIngestionStoreDisposition.Replayed, replay);
        }

        var naturalKeys = batch.Items.Select(item => item.NaturalKey).ToArray();
        var existingMeasurements = await db.Measurements
            .AsNoTracking()
            .Where(item => item.NaturalKey != null && naturalKeys.Contains(item.NaturalKey))
            .ToDictionaryAsync(item => item.NaturalKey!, cancellationToken);

        var conflicts = new List<MeasurementIngestionConflict>();
        foreach (var item in batch.Items)
        {
            if (existingMeasurements.TryGetValue(item.NaturalKey, out var existing) &&
                !string.Equals(existing.ItemFingerprint, item.ItemFingerprint, StringComparison.Ordinal))
            {
                conflicts.Add(new MeasurementIngestionConflict(
                    "measurement_identity_conflict",
                    "A measurement with the same equipment, sensor, source and client ID already exists with different values.",
                    item.Request.ClientMeasurementId,
                    existing.Id));
            }
        }

        if (conflicts.Count > 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new MeasurementIngestionStoreResult(
                MeasurementIngestionStoreDisposition.Conflict,
                Conflicts: conflicts);
        }

        var itemResponses = new List<MeasurementIngestionItemResponse>(batch.Items.Count);
        var accepted = 0;
        foreach (var item in batch.Items)
        {
            if (existingMeasurements.TryGetValue(item.NaturalKey, out var existing))
            {
                itemResponses.Add(new MeasurementIngestionItemResponse(
                    item.Request.ClientMeasurementId,
                    existing.Id,
                    MeasurementIngestionItemOutcome.Duplicate));
                continue;
            }

            var entity = item.Measurement.ToEntity();
            entity.NaturalKey = item.NaturalKey;
            entity.ItemFingerprint = item.ItemFingerprint;
            entity.ClientMeasurementId = item.Request.ClientMeasurementId;
            db.Measurements.Add(entity);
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

        db.MeasurementIngestionBatches.Add(new MeasurementIngestionBatchEntity
        {
            IdempotencyKey = batch.IdempotencyKey,
            RequestFingerprint = batch.RequestFingerprint,
            ReceivedAt = batch.ReceivedAt,
            ResponseJson = JsonSerializer.Serialize(response, JsonOptions)
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new MeasurementIngestionStoreResult(
            MeasurementIngestionStoreDisposition.Committed, response);
    }

    private static MeasurementIngestionStoreResult Conflict(string code, string message) =>
        new(
            MeasurementIngestionStoreDisposition.Conflict,
            Conflicts: [new MeasurementIngestionConflict(code, message)]);
}
