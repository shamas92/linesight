using ProcessLens.Api.Data;
using ProcessLens.Api.Domain;

namespace ProcessLens.Api.Ingestion;

public interface IMeasurementReferenceValidator
{
    IReadOnlyList<MeasurementIngestionValidationError> Validate(
        IReadOnlyList<MeasurementIngestionItemRequest> measurements);
}

/// <summary>
/// Reference checks backed by the current read repository. The EF/PostgreSQL
/// implementation should perform equivalent checks inside the ingestion
/// transaction, or rely on foreign keys plus a sensor/equipment constraint,
/// to avoid a time-of-check/time-of-use gap.
/// </summary>
public sealed class RepositoryMeasurementReferenceValidator(
    IProcessLensRepository repository) : IMeasurementReferenceValidator
{
    public IReadOnlyList<MeasurementIngestionValidationError> Validate(
        IReadOnlyList<MeasurementIngestionItemRequest> measurements)
    {
        var errors = new List<MeasurementIngestionValidationError>();
        var equipmentIds = repository.GetEquipment().Select(item => item.Id).ToHashSet();
        var sensors = repository.GetSensors().ToDictionary(item => item.Id);
        var lotIds = repository.GetLots().Select(item => item.Id).ToHashSet();

        for (var index = 0; index < measurements.Count; index++)
        {
            var item = measurements[index];
            var prefix = $"measurements[{index}]";

            if (!equipmentIds.Contains(item.EquipmentId))
            {
                errors.Add(Error(prefix + ".equipmentId", "equipment_not_found",
                    "Equipment does not exist.", item));
            }

            if (!sensors.TryGetValue(item.SensorId, out var sensor))
            {
                errors.Add(Error(prefix + ".sensorId", "sensor_not_found",
                    "Sensor does not exist.", item));
            }
            else if (sensor.EquipmentId != item.EquipmentId)
            {
                errors.Add(Error(prefix + ".sensorId", "sensor_equipment_mismatch",
                    "Sensor does not belong to the supplied equipment.", item));
            }

            if (item.LotId.HasValue && !lotIds.Contains(item.LotId.Value))
            {
                errors.Add(Error(prefix + ".lotId", "lot_not_found",
                    "Lot does not exist.", item));
            }
        }

        return errors;
    }

    private static MeasurementIngestionValidationError Error(
        string field,
        string code,
        string message,
        MeasurementIngestionItemRequest item) =>
        new(field, code, message, item.ClientMeasurementId);
}

public interface IMeasurementIngestionService
{
    Task<MeasurementIngestionResult> IngestAsync(
        string? idempotencyKey,
        MeasurementBatchIngestionRequest? request,
        CancellationToken cancellationToken = default);
}

public sealed class MeasurementIngestionService : IMeasurementIngestionService
{
    private readonly IMeasurementIngestionStore _store;
    private readonly IMeasurementReferenceValidator _referenceValidator;
    private readonly MeasurementIngestionOptions _options;
    private readonly TimeProvider _timeProvider;

    public MeasurementIngestionService(
        IMeasurementIngestionStore store,
        IMeasurementReferenceValidator referenceValidator,
        MeasurementIngestionOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _referenceValidator = referenceValidator ??
            throw new ArgumentNullException(nameof(referenceValidator));
        _options = options ?? new MeasurementIngestionOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<MeasurementIngestionResult> IngestAsync(
        string? idempotencyKey,
        MeasurementBatchIngestionRequest? request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = _timeProvider.GetUtcNow();
        var errors = Validate(idempotencyKey, request, now);
        if (errors.Count > 0)
        {
            return new MeasurementIngestionResult(
                MeasurementIngestionStatus.ValidationFailed,
                ValidationErrors: errors);
        }

        var measurements = request!.Measurements!;
        var referenceErrors = _referenceValidator.Validate(measurements);
        if (referenceErrors.Count > 0)
        {
            return new MeasurementIngestionResult(
                MeasurementIngestionStatus.ValidationFailed,
                ValidationErrors: referenceErrors);
        }

        var normalizedKey = idempotencyKey!.Trim();
        var preparedItems = measurements.Select(item =>
        {
            var normalized = item with
            {
                ClientMeasurementId = item.ClientMeasurementId.Trim(),
                Timestamp = item.Timestamp.ToUniversalTime(),
                Source = MeasurementIngestionFingerprint.NormalizeSource(item.Source)
            };
            var naturalKey = MeasurementIngestionFingerprint.NaturalKey(normalized);
            var measurement = new Measurement(
                MeasurementIngestionFingerprint.DeterministicMeasurementId(naturalKey),
                normalized.EquipmentId,
                normalized.SensorId,
                normalized.LotId,
                normalized.Timestamp,
                normalized.Value,
                normalized.Quality,
                normalized.Source);
            return new PreparedMeasurementIngestionItem(
                normalized,
                measurement,
                naturalKey,
                MeasurementIngestionFingerprint.ForItem(normalized));
        }).ToArray();

        var preparedBatch = new PreparedMeasurementBatch(
            normalizedKey,
            MeasurementIngestionFingerprint.ForBatch(request),
            now,
            preparedItems);
        var stored = await _store.CommitAsync(preparedBatch, cancellationToken);

        return stored.Disposition switch
        {
            MeasurementIngestionStoreDisposition.Replayed =>
                new MeasurementIngestionResult(
                    MeasurementIngestionStatus.Replayed,
                    stored.Response),
            MeasurementIngestionStoreDisposition.Conflict =>
                new MeasurementIngestionResult(
                    MeasurementIngestionStatus.Conflict,
                    Conflicts: stored.Conflicts ?? []),
            MeasurementIngestionStoreDisposition.Committed =>
                new MeasurementIngestionResult(
                    stored.Response!.Outcome switch
                    {
                        MeasurementBatchOutcome.Created =>
                            MeasurementIngestionStatus.Created,
                        MeasurementBatchOutcome.Duplicate =>
                            MeasurementIngestionStatus.Duplicate,
                        MeasurementBatchOutcome.PartialDuplicate =>
                            MeasurementIngestionStatus.PartialDuplicate,
                        _ => MeasurementIngestionStatus.Replayed
                    },
                    stored.Response),
            _ => throw new InvalidOperationException(
                $"Unknown ingestion store disposition '{stored.Disposition}'.")
        };
    }

    private List<MeasurementIngestionValidationError> Validate(
        string? idempotencyKey,
        MeasurementBatchIngestionRequest? request,
        DateTimeOffset now)
    {
        var errors = new List<MeasurementIngestionValidationError>();

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            errors.Add(new("Idempotency-Key", "idempotency_key_required",
                "Idempotency-Key header is required."));
        }
        else
        {
            var key = idempotencyKey.Trim();
            if (key.Length < _options.MinIdempotencyKeyLength ||
                key.Length > _options.MaxIdempotencyKeyLength ||
                key.Any(char.IsWhiteSpace) ||
                key.Any(char.IsControl))
            {
                errors.Add(new("Idempotency-Key", "idempotency_key_invalid",
                    $"Idempotency-Key must be {_options.MinIdempotencyKeyLength}-{_options.MaxIdempotencyKeyLength} non-whitespace characters."));
            }
        }

        if (request?.Measurements is null)
        {
            errors.Add(new("measurements", "measurements_required",
                "A measurements array is required."));
            return errors;
        }

        if (request.Measurements.Count == 0)
        {
            errors.Add(new("measurements", "measurements_empty",
                "At least one measurement is required."));
            return errors;
        }

        if (request.Measurements.Count > _options.MaxBatchSize)
        {
            errors.Add(new("measurements", "batch_too_large",
                $"A batch may contain at most {_options.MaxBatchSize} measurements."));
        }

        var seenClientIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < request.Measurements.Count; index++)
        {
            var item = request.Measurements[index];
            var prefix = $"measurements[{index}]";
            if (item is null)
            {
                errors.Add(new(prefix, "measurement_required",
                    "Measurement entries cannot be null."));
                continue;
            }

            var clientId = item.ClientMeasurementId?.Trim() ?? string.Empty;
            if (clientId.Length == 0 ||
                clientId.Length > _options.MaxClientMeasurementIdLength ||
                clientId.Any(char.IsControl))
            {
                errors.Add(new(prefix + ".clientMeasurementId",
                    "client_measurement_id_invalid",
                    $"Client measurement ID must be 1-{_options.MaxClientMeasurementIdLength} characters.",
                    clientId));
            }
            else if (!seenClientIds.Add(clientId))
            {
                errors.Add(new(prefix + ".clientMeasurementId",
                    "client_measurement_id_duplicate",
                    "Client measurement IDs must be unique within a batch.",
                    clientId));
            }

            if (item.EquipmentId == Guid.Empty)
            {
                errors.Add(Error(prefix + ".equipmentId", "equipment_id_required",
                    "Equipment ID is required.", item));
            }
            if (item.SensorId == Guid.Empty)
            {
                errors.Add(Error(prefix + ".sensorId", "sensor_id_required",
                    "Sensor ID is required.", item));
            }
            if (item.LotId == Guid.Empty)
            {
                errors.Add(Error(prefix + ".lotId", "lot_id_invalid",
                    "Lot ID cannot be the empty GUID.", item));
            }

            if (item.Timestamp < _options.EarliestTimestamp)
            {
                errors.Add(Error(prefix + ".timestamp", "timestamp_too_early",
                    "Timestamp is earlier than the supported range.", item));
            }
            if (item.Timestamp > now + _options.MaxFutureSkew)
            {
                errors.Add(Error(prefix + ".timestamp", "timestamp_in_future",
                    $"Timestamp cannot be more than {_options.MaxFutureSkew.TotalMinutes:0} minutes in the future.",
                    item));
            }

            if (!Enum.IsDefined(item.Quality))
            {
                errors.Add(Error(prefix + ".quality", "quality_invalid",
                    "Quality must be Good, Suspect, Missing, or Late.", item));
            }
            if (item.Quality == MeasurementQuality.Missing && item.Value.HasValue)
            {
                errors.Add(Error(prefix + ".value", "missing_value_must_be_null",
                    "Missing measurements must have a null value.", item));
            }
            if (item.Quality != MeasurementQuality.Missing && !item.Value.HasValue)
            {
                errors.Add(Error(prefix + ".value", "value_required",
                    "A value is required unless quality is Missing.", item));
            }
            if (item.Value.HasValue && !double.IsFinite(item.Value.Value))
            {
                errors.Add(Error(prefix + ".value", "value_not_finite",
                    "Value must be a finite number.", item));
            }

            var source = item.Source?.Trim() ?? string.Empty;
            if (source.Length == 0 ||
                source.Length > _options.MaxSourceLength ||
                source.Any(character =>
                    !(char.IsLetterOrDigit(character) ||
                      character is '.' or '_' or '-' or ':')))
            {
                errors.Add(Error(prefix + ".source", "source_invalid",
                    $"Source must be 1-{_options.MaxSourceLength} characters using letters, digits, '.', '_', '-' or ':'.",
                    item));
            }
        }

        return errors;
    }

    private static MeasurementIngestionValidationError Error(
        string field,
        string code,
        string message,
        MeasurementIngestionItemRequest item) =>
        new(field, code, message, item.ClientMeasurementId);
}
