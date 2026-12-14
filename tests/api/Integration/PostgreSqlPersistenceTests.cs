using Microsoft.EntityFrameworkCore;
using ProcessLens.Api.Data.Persistence;
using ProcessLens.Api.Domain;
using ProcessLens.Api.Ingestion;
using Xunit;

namespace ProcessLens.Api.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class PostgreSqlPersistenceTests
    : IClassFixture<PostgreSqlContainerFixture>
{
    private readonly PostgreSqlContainerFixture _fixture;

    public PostgreSqlPersistenceTests(PostgreSqlContainerFixture fixture)
    {
        _fixture = fixture;
    }

    private ProcessLensDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ProcessLensDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;
        return new ProcessLensDbContext(options);
    }

    [Fact]
    public async Task SeedAndRepository_RoundTripSyntheticData()
    {
        await using var db = CreateDbContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await ProcessLensSeedInitializer.InitializeAsync(
            db, new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));

        var repository = new EfProcessLensRepository(db);
        Assert.Equal(3, repository.GetEquipment().Count);
        Assert.Equal(4, repository.GetSensors().Count);
        Assert.NotEmpty(repository.GetMeasurements(new Data.MeasurementQuery(Take: 10)));
        Assert.NotEmpty(repository.GetAlerts(new Data.AlertQuery(Take: 10)));

        var alert = repository.GetAlerts(new Data.AlertQuery(Take: 10)).First();
        var acknowledgedAt = new DateTimeOffset(2026, 12, 14, 11, 0, 0, TimeSpan.Zero);
        var acknowledged = repository.AcknowledgeAlert(
            alert.Id, "Operator One", "Checked synthetic trend.", acknowledgedAt);
        var replay = repository.AcknowledgeAlert(
            alert.Id, "Operator Two", "Overwrite attempt", acknowledgedAt.AddMinutes(5));

        Assert.NotNull(acknowledged);
        Assert.NotNull(replay);
        Assert.Equal("Operator One", replay.AcknowledgedBy);
        Assert.Equal("Checked synthetic trend.", replay.AcknowledgementComment);
        Assert.Equal(acknowledgedAt, replay.AcknowledgedAt);
        Assert.Equal(1, await db.AuditEvents.CountAsync(item =>
            item.EntityId == alert.Id && item.Action == "AlertAcknowledged"));
        var persisted = await db.Alerts.AsNoTracking()
            .SingleAsync(item => item.Id == alert.Id);
        Assert.Equal("Operator One", persisted.AcknowledgedBy);
        Assert.Equal("Checked synthetic trend.", persisted.AcknowledgementComment);
    }

    [Fact]
    public async Task IngestionStore_ReplaysSameBatchWithoutDuplicates()
    {
        await using var db = CreateDbContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await ProcessLensSeedInitializer.InitializeAsync(
            db, new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));

        var repository = new EfProcessLensRepository(db);
        var sensor = repository.GetSensors().First();
        var service = new MeasurementIngestionService(
            new EfMeasurementIngestionStore(db),
            new RepositoryMeasurementReferenceValidator(repository));
        var request = new MeasurementBatchIngestionRequest(
        [
            new MeasurementIngestionItemRequest(
                "integration-reading-0001",
                sensor.EquipmentId,
                sensor.Id,
                repository.GetLots().First().Id,
                DateTimeOffset.UtcNow.AddMinutes(-1),
                sensor.Target,
                MeasurementQuality.Good,
                "integration-test")
        ]);

        var first = await service.IngestAsync("integration-batch-0001", request);
        var replay = await service.IngestAsync("integration-batch-0001", request);

        Assert.Equal(MeasurementIngestionStatus.Created, first.Status);
        Assert.Equal(MeasurementIngestionStatus.Replayed, replay.Status);
        Assert.Equal(1, await db.Measurements.CountAsync(
            item => item.ClientMeasurementId == "integration-reading-0001"));
    }
}
