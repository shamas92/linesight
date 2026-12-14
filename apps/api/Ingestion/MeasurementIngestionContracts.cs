using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Ingestion;

/// <summary>
/// Wire contract for one client-supplied measurement. ClientMeasurementId is
/// stable for the logical reading and is unique within a batch.
/// </summary>
public sealed record MeasurementIngestionItemRequest(
    string ClientMeasurementId,
    Guid EquipmentId,
    Guid SensorId,
    Guid? LotId,
    DateTimeOffset Timestamp,
    double? Value,
    MeasurementQuality Quality,
    string Source);

/// <summary>Batch request body for POST /api/measurements/batch.</summary>
public sealed record MeasurementBatchIngestionRequest(
    IReadOnlyList<MeasurementIngestionItemRequest>? Measurements);

public enum MeasurementIngestionItemOutcome
{
    Accepted,
    Duplicate
}

public enum MeasurementBatchOutcome
{
    Created,
    Replayed,
    Duplicate,
    PartialDuplicate
}

public sealed record MeasurementIngestionItemResponse(
    string ClientMeasurementId,
    Guid MeasurementId,
    MeasurementIngestionItemOutcome Outcome);

public sealed record MeasurementBatchIngestionResponse(
    string IdempotencyKey,
    string RequestFingerprint,
    MeasurementBatchOutcome Outcome,
    DateTimeOffset ReceivedAt,
    int AcceptedCount,
    int DuplicateCount,
    IReadOnlyList<MeasurementIngestionItemResponse> Items);

public sealed record MeasurementIngestionConflict(
    string Code,
    string Message,
    string? ClientMeasurementId = null,
    Guid? ExistingMeasurementId = null);

public sealed record MeasurementIngestionValidationError(
    string Field,
    string Code,
    string Message,
    string? ClientMeasurementId = null);

public enum MeasurementIngestionStatus
{
    Created,
    Replayed,
    Duplicate,
    PartialDuplicate,
    Conflict,
    ValidationFailed
}

/// <summary>
/// Transport-neutral service result. Program.cs maps Status to HTTP:
/// Created=201, Replayed/Duplicate/PartialDuplicate=200,
/// Conflict=409, ValidationFailed=400.
/// </summary>
public sealed record MeasurementIngestionResult(
    MeasurementIngestionStatus Status,
    MeasurementBatchIngestionResponse? Response = null,
    IReadOnlyList<MeasurementIngestionValidationError>? ValidationErrors = null,
    IReadOnlyList<MeasurementIngestionConflict>? Conflicts = null)
{
    public bool IsSuccess => Status is
        MeasurementIngestionStatus.Created or
        MeasurementIngestionStatus.Replayed or
        MeasurementIngestionStatus.Duplicate or
        MeasurementIngestionStatus.PartialDuplicate;
}

public sealed class MeasurementIngestionOptions
{
    public int MaxBatchSize { get; init; } = 500;
    public int MinIdempotencyKeyLength { get; init; } = 8;
    public int MaxIdempotencyKeyLength { get; init; } = 128;
    public int MaxClientMeasurementIdLength { get; init; } = 128;
    public int MaxSourceLength { get; init; } = 64;
    public TimeSpan MaxFutureSkew { get; init; } = TimeSpan.FromMinutes(5);
    public DateTimeOffset EarliestTimestamp { get; init; } =
        new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
}
