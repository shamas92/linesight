using ProcessLens.Api.Domain;
using ProcessLens.Api.Ingestion;
using Xunit;

namespace ProcessLens.Api.Tests.Ingestion;

public sealed class MeasurementIngestionServiceTests
{
    private static readonly Guid EquipmentId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SensorId =
        Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid LotId =
        Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset Now =
        new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task FirstBatch_IsCreated_AndRetryWithSameKeyReplaysOriginalIds()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = CreateService(store);
        var request = Batch(Item("reading-1"), Item("reading-2", value: 101));

        var first = await service.IngestAsync("batch-key-001", request);
        var replay = await service.IngestAsync("batch-key-001", request);

        Assert.Equal(MeasurementIngestionStatus.Created, first.Status);
        Assert.Equal(2, first.Response!.AcceptedCount);
        Assert.Equal(MeasurementIngestionStatus.Replayed, replay.Status);
        Assert.Equal(MeasurementBatchOutcome.Replayed, replay.Response!.Outcome);
        Assert.Equal(
            first.Response.Items.Select(item => item.MeasurementId),
            replay.Response.Items.Select(item => item.MeasurementId));
        Assert.Equal(2, store.SnapshotMeasurements().Count);
    }

    [Fact]
    public async Task SameKeyWithDifferentBatch_IsConflictAndInsertsNothing()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = CreateService(store);

        await service.IngestAsync("batch-key-002", Batch(Item("reading-1")));
        var conflict = await service.IngestAsync(
            "batch-key-002",
            Batch(Item("reading-1", value: 999)));

        Assert.Equal(MeasurementIngestionStatus.Conflict, conflict.Status);
        Assert.Equal("idempotency_key_reused", Assert.Single(conflict.Conflicts!).Code);
        Assert.Single(store.SnapshotMeasurements());
        Assert.Equal(100, store.SnapshotMeasurements()[0].Value);
    }

    [Fact]
    public async Task SameLogicalMeasurementUnderNewKey_IsDuplicate()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = CreateService(store);
        var request = Batch(Item("reading-1"));

        var first = await service.IngestAsync("batch-key-003", request);
        var duplicate = await service.IngestAsync("batch-key-004", request);

        Assert.Equal(MeasurementIngestionStatus.Duplicate, duplicate.Status);
        Assert.Equal(0, duplicate.Response!.AcceptedCount);
        Assert.Equal(1, duplicate.Response.DuplicateCount);
        Assert.Equal(
            first.Response!.Items[0].MeasurementId,
            duplicate.Response.Items[0].MeasurementId);
        Assert.Single(store.SnapshotMeasurements());
    }

    [Fact]
    public async Task MixedNewAndExistingMeasurements_ArePartialDuplicate()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = CreateService(store);
        await service.IngestAsync("batch-key-005", Batch(Item("reading-1")));

        var result = await service.IngestAsync(
            "batch-key-006",
            Batch(Item("reading-1"), Item("reading-2", value: 102)));

        Assert.Equal(MeasurementIngestionStatus.PartialDuplicate, result.Status);
        Assert.Equal(1, result.Response!.AcceptedCount);
        Assert.Equal(1, result.Response.DuplicateCount);
        Assert.Equal(2, store.SnapshotMeasurements().Count);
    }

    [Fact]
    public async Task SameLogicalIdentityWithDifferentValue_IsConflict()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = CreateService(store);
        await service.IngestAsync("batch-key-007", Batch(Item("reading-1")));

        var result = await service.IngestAsync(
            "batch-key-008",
            Batch(Item("reading-1", value: 101), Item("reading-2")));

        Assert.Equal(MeasurementIngestionStatus.Conflict, result.Status);
        Assert.Equal(
            "measurement_identity_conflict",
            Assert.Single(result.Conflicts!).Code);
        Assert.Single(store.SnapshotMeasurements());
    }

    [Theory]
    [InlineData(null, "idempotency_key_required")]
    [InlineData("short", "idempotency_key_invalid")]
    [InlineData("has spaces in key", "idempotency_key_invalid")]
    public async Task InvalidIdempotencyKey_IsValidationFailure(
        string? key,
        string expectedCode)
    {
        var service = CreateService(new InMemoryMeasurementIngestionStore());

        var result = await service.IngestAsync(key, Batch(Item("reading-1")));

        Assert.Equal(MeasurementIngestionStatus.ValidationFailed, result.Status);
        Assert.Contains(result.ValidationErrors!, error => error.Code == expectedCode);
    }

    [Fact]
    public async Task InvalidMeasurements_ReturnStructuredValidationErrors()
    {
        var service = CreateService(
            new InMemoryMeasurementIngestionStore(),
            new MeasurementIngestionOptions { MaxBatchSize = 1 });
        var future = Item("reading-1") with
        {
            EquipmentId = Guid.Empty,
            Timestamp = Now.AddMinutes(6),
            Value = double.NaN,
            Source = "bad source!"
        };

        var result = await service.IngestAsync(
            "batch-key-009",
            Batch(future, Item("reading-1")));

        Assert.Equal(MeasurementIngestionStatus.ValidationFailed, result.Status);
        var codes = result.ValidationErrors!.Select(error => error.Code).ToHashSet();
        Assert.Contains("batch_too_large", codes);
        Assert.Contains("client_measurement_id_duplicate", codes);
        Assert.Contains("equipment_id_required", codes);
        Assert.Contains("timestamp_in_future", codes);
        Assert.Contains("value_not_finite", codes);
        Assert.Contains("source_invalid", codes);
    }

    [Fact]
    public async Task MissingQualityRequiresNull_AndOtherQualitiesRequireValue()
    {
        var service = CreateService(new InMemoryMeasurementIngestionStore());
        var missingWithValue = Item("missing-1") with
        {
            Quality = MeasurementQuality.Missing,
            Value = 100
        };
        var goodWithoutValue = Item("good-1") with { Value = null };

        var result = await service.IngestAsync(
            "batch-key-010",
            Batch(missingWithValue, goodWithoutValue));

        var codes = result.ValidationErrors!.Select(error => error.Code).ToHashSet();
        Assert.Contains("missing_value_must_be_null", codes);
        Assert.Contains("value_required", codes);
    }

    [Fact]
    public async Task ReferenceValidationFailure_PreventsStorage()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = new MeasurementIngestionService(
            store,
            new StubReferenceValidator(
            [
                new MeasurementIngestionValidationError(
                    "measurements[0].sensorId",
                    "sensor_equipment_mismatch",
                    "Sensor does not belong to the supplied equipment.",
                    "reading-1")
            ]),
            timeProvider: new FixedTimeProvider(Now));

        var result = await service.IngestAsync(
            "batch-key-011",
            Batch(Item("reading-1")));

        Assert.Equal(MeasurementIngestionStatus.ValidationFailed, result.Status);
        Assert.Empty(store.SnapshotMeasurements());
    }

    [Fact]
    public async Task ConcurrentRetriesWithSameKey_CreateOnlyOneBatch()
    {
        var store = new InMemoryMeasurementIngestionStore();
        var service = CreateService(store);
        var request = Batch(Item("reading-1"), Item("reading-2", value: 101));

        var results = await Task.WhenAll(
            Enumerable.Range(0, 12).Select(_ =>
                service.IngestAsync("batch-key-concurrent", request)));

        Assert.Equal(1, results.Count(result =>
            result.Status == MeasurementIngestionStatus.Created));
        Assert.Equal(11, results.Count(result =>
            result.Status == MeasurementIngestionStatus.Replayed));
        Assert.Equal(2, store.SnapshotMeasurements().Count);
        Assert.Single(results
            .Select(result => result.Response!.Items[0].MeasurementId)
            .Distinct());
    }

    [Fact]
    public void Fingerprint_IsStableAcrossOrderOffsetSourceCaseAndNegativeZero()
    {
        var first = Item("reading-1") with
        {
            Timestamp = new DateTimeOffset(2026, 12, 14, 11, 0, 0, TimeSpan.FromHours(1)),
            Value = -0d,
            Source = " Equipment-Gateway "
        };
        var second = Item("reading-2", value: 101);
        var equivalentFirst = first with
        {
            Timestamp = Now,
            Value = 0d,
            Source = "equipment-gateway"
        };

        Assert.Equal(
            MeasurementIngestionFingerprint.ForBatch(Batch(first, second)),
            MeasurementIngestionFingerprint.ForBatch(Batch(second, equivalentFirst)));
        Assert.Equal(
            MeasurementIngestionFingerprint.NaturalKey(first),
            MeasurementIngestionFingerprint.NaturalKey(equivalentFirst));
    }

    private static MeasurementIngestionService CreateService(
        InMemoryMeasurementIngestionStore store,
        MeasurementIngestionOptions? options = null) =>
        new(
            store,
            new StubReferenceValidator([]),
            options,
            new FixedTimeProvider(Now));

    private static MeasurementBatchIngestionRequest Batch(
        params MeasurementIngestionItemRequest[] items) => new(items);

    private static MeasurementIngestionItemRequest Item(
        string clientMeasurementId,
        double value = 100) =>
        new(
            clientMeasurementId,
            EquipmentId,
            SensorId,
            LotId,
            Now.AddMinutes(-1),
            value,
            MeasurementQuality.Good,
            "equipment-gateway");

    private sealed class StubReferenceValidator(
        IReadOnlyList<MeasurementIngestionValidationError> errors)
        : IMeasurementReferenceValidator
    {
        public IReadOnlyList<MeasurementIngestionValidationError> Validate(
            IReadOnlyList<MeasurementIngestionItemRequest> measurements) => errors;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
