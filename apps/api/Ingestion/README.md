# Measurement ingestion integration

This folder is intentionally isolated. Main integration owns `Program.cs`, project files, EF Core models/migrations and the existing repository.

## Endpoint

`POST /api/measurements/batch`

Required header:

```http
Idempotency-Key: <8-128 non-whitespace characters, unique per logical batch>
Content-Type: application/json
```

Example body:

```json
{
  "measurements": [
    {
      "clientMeasurementId": "etch01-20261214T100000Z-0001",
      "equipmentId": "11111111-1111-1111-1111-111111111111",
      "sensorId": "22222222-2222-2222-2222-222222222222",
      "lotId": null,
      "timestamp": "2026-12-14T10:00:00Z",
      "value": 100.4,
      "quality": "Good",
      "source": "equipment-gateway"
    }
  ]
}
```

## HTTP mapping

| Service status | HTTP | Meaning |
|---|---:|---|
| `Created` | 201 | Every item was newly accepted. |
| `Replayed` | 200 | Same key and same canonical batch; original item IDs/outcomes returned, batch outcome changed to `Replayed`. |
| `Duplicate` | 200 | New key, but every logical measurement already existed identically. |
| `PartialDuplicate` | 200 | Some items accepted and some already existed identically. |
| `ValidationFailed` | 400 | Header/body/reference validation failed; return ProblemDetails with the structured errors. |
| `Conflict` | 409 | Key reused with a different batch, or a logical measurement identity already exists with different values. No partial insert. |

Successful responses should also set `Idempotency-Key` and `X-Request-Fingerprint` response headers. A 201 may set `Location: /api/measurements?take=<acceptedCount>` until a batch resource exists.

## DI registration

```csharp
builder.Services.AddSingleton<MeasurementIngestionOptions>();
builder.Services.AddSingleton<IMeasurementReferenceValidator,
    RepositoryMeasurementReferenceValidator>();
builder.Services.AddSingleton<IMeasurementIngestionStore,
    InMemoryMeasurementIngestionStore>(); // fallback only
builder.Services.AddSingleton<IMeasurementIngestionService,
    MeasurementIngestionService>();
```

Replace the in-memory store registration with the EF/PostgreSQL store. Do not register both as the same interface unless one is explicitly keyed.

## Endpoint sketch

```csharp
app.MapPost("/api/measurements/batch", async (
    HttpRequest httpRequest,
    MeasurementBatchIngestionRequest request,
    IMeasurementIngestionService ingestion,
    CancellationToken cancellationToken) =>
{
    var key = httpRequest.Headers["Idempotency-Key"].FirstOrDefault();
    var result = await ingestion.IngestAsync(key, request, cancellationToken);
    return result.Status switch
    {
        MeasurementIngestionStatus.Created =>
            Results.Created("/api/measurements", result.Response),
        MeasurementIngestionStatus.Replayed or
        MeasurementIngestionStatus.Duplicate or
        MeasurementIngestionStatus.PartialDuplicate =>
            Results.Ok(result.Response),
        MeasurementIngestionStatus.Conflict =>
            Results.Problem(statusCode: 409, title: "Measurement ingestion conflict",
                detail: string.Join("; ", result.Conflicts!.Select(x => x.Message))),
        _ => Results.ValidationProblem(
            result.ValidationErrors!.GroupBy(x => x.Field)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Message).ToArray()))
    };
});
```

Preserve structured `code` and `clientMeasurementId` values in ProblemDetails extensions if the API error contract supports them; grouping only by field loses codes.

## PostgreSQL/EF requirements

Add persistence equivalent to:

- `measurement_ingestion_batches`
  - primary key or unique index on `idempotency_key`
  - `request_fingerprint`, `received_at`, stored response JSON/outcome/counts
- measurement columns or a side table for:
  - `natural_key` with a unique index
  - `item_fingerprint`
  - `client_measurement_id`
  - normalized `source`
- foreign keys to equipment, sensor and lot; enforce that the sensor belongs to the equipment in the transaction or with a composite foreign key.
- deterministic measurement UUIDs supplied by `PreparedMeasurementIngestionItem.Measurement.Id`; do not regenerate IDs on replay.

`IMeasurementIngestionStore.CommitAsync` must be one transaction:

1. Lock/select the batch by idempotency key, or insert with a unique constraint and handle the concurrent-insert race by reloading.
2. Same key + same fingerprint returns the stored response as replay.
3. Same key + different fingerprint returns conflict and inserts nothing.
4. Check all natural keys. Identical item fingerprints are duplicates; different fingerprints are conflicts and abort the whole batch.
5. Insert only new measurements, store the batch response, and commit atomically.

Use serializable isolation or explicit unique constraints plus retry/reload on unique violations. Do not implement check-then-insert across separate transactions.
