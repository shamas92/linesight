using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using ProcessLens.Api.Contracts;
using Xunit;

namespace ProcessLens.Api.Tests;

public sealed class OperatorWorkflowEndpointTests
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Guid SeededAlertId =
        Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public OperatorWorkflowEndpointTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AcknowledgeAlert_IsIdempotentAndWritesOneAuditEvent()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/alerts/{SeededAlertId}/acknowledge",
            new AcknowledgeAlertRequest("  Operator One  ", "  Checked synthetic trend.  "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var alert = await response.Content.ReadFromJsonAsync<AlertResponse>(JsonOptions);
        Assert.NotNull(alert);
        Assert.NotNull(alert.AcknowledgedAt);
        Assert.Equal("Operator One", alert.AcknowledgedBy);
        Assert.Equal("Checked synthetic trend.", alert.AcknowledgementComment);

        var second = await _client.PostAsJsonAsync(
            $"/api/alerts/{SeededAlertId}/acknowledge",
            new AcknowledgeAlertRequest("Operator Two", "Overwrite attempt"));
        var secondAlert = await second.Content.ReadFromJsonAsync<AlertResponse>(JsonOptions);
        Assert.NotNull(secondAlert);
        Assert.Equal(alert.AcknowledgedAt, secondAlert.AcknowledgedAt);
        Assert.Equal("Operator One", secondAlert.AcknowledgedBy);
        Assert.Equal("Checked synthetic trend.", secondAlert.AcknowledgementComment);

        var audit = await _client.GetFromJsonAsync<List<AuditEventResponse>>(
            $"/api/audit-events?entityId={SeededAlertId}&take=10", JsonOptions);
        Assert.NotNull(audit);
        Assert.Single(audit, item => item.Action == "AlertAcknowledged");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AcknowledgeAlert_MissingActor_ReturnsValidationProblem(string actor)
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/alerts/{SeededAlertId}/acknowledge",
            new AcknowledgeAlertRequest(actor, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AcknowledgeAlert_LongComment_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/alerts/{SeededAlertId}/acknowledge",
            new AcknowledgeAlertRequest("Operator", new string('x', 501)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AcknowledgeAlert_UnknownAlert_ReturnsNotFound()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/alerts/{Guid.NewGuid()}/acknowledge",
            new AcknowledgeAlertRequest("Operator", null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task LotsAndLotDetail_ReturnCountsAndRecentItems()
    {
        var lots = await _client.GetFromJsonAsync<List<LotResponse>>(
            "/api/lots", JsonOptions);
        Assert.NotNull(lots);
        Assert.NotEmpty(lots);
        var lot = lots.First(item => item.MeasurementCount > 0);
        Assert.NotEmpty(lot.EquipmentCodes);
        Assert.NotNull(lot.LatestMeasurementAt);

        var detail = await _client.GetFromJsonAsync<LotDetailResponse>(
            $"/api/lots/{lot.Id}", JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(lot.Code, detail.Code);
        Assert.NotEmpty(detail.RecentMeasurements);
        Assert.True(detail.RecentMeasurements.Count <= 20);
        Assert.True(detail.RecentAlerts.Count <= 20);

        var missing = await _client.GetAsync($"/api/lots/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task EquipmentDetail_ReturnsLotsRecentItemsAndAuditEvents()
    {
        var equipment = await _client.GetFromJsonAsync<List<EquipmentResponse>>(
            "/api/equipment", JsonOptions);
        Assert.NotNull(equipment);
        var etch = equipment.First(item => item.Code == "ETCH-01");

        var detail = await _client.GetFromJsonAsync<EquipmentDetailResponse>(
            $"/api/equipment/{etch.Id}/detail", JsonOptions);

        Assert.NotNull(detail);
        Assert.Equal("ETCH-01", detail.Equipment.Code);
        Assert.NotEmpty(detail.LotCodes);
        Assert.NotEmpty(detail.RecentMeasurements);
        Assert.True(detail.RecentMeasurements.Count <= 20);
        Assert.True(detail.RecentAlerts.Count <= 20);
        Assert.True(detail.RecentAuditEvents.Count <= 20);
    }

    [Fact]
    public async Task AuditEvents_InvalidTake_ReturnsValidationProblem()
    {
        var response = await _client.GetAsync("/api/audit-events?take=501");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("knime")]
    public async Task ExportMeasurements_CsvFormats_ReturnAttachmentWithHeader(string format)
    {
        var response = await _client.GetAsync(
            $"/api/exports/measurements?format={format}&take=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            "attachment",
            response.Content.Headers.ContentDisposition?.DispositionType);
        var body = await response.Content.ReadAsStringAsync();
        var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            "timestamp_utc,equipment_code,sensor_code,lot_code,value,unit,quality,source,synthetic",
            lines[0].TrimEnd('\r'));
        Assert.Equal(6, lines.Length);
        Assert.Contains(",true", lines[1]);
    }

    [Fact]
    public async Task ExportMeasurements_Json_ReturnsSyntheticEnvelope()
    {
        var response = await _client.GetAsync(
            "/api/exports/measurements?format=json&take=3");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "attachment",
            response.Content.Headers.ContentDisposition?.DispositionType);
        var export = await response.Content
            .ReadFromJsonAsync<MeasurementExportResponse>(JsonOptions);
        Assert.NotNull(export);
        Assert.True(export.Synthetic);
        Assert.Equal(3, export.Count);
        Assert.All(export.Measurements, item => Assert.True(item.Synthetic));
    }

    [Fact]
    public async Task ExportMeasurements_InvalidFormatOrTake_ReturnsValidationProblem()
    {
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _client.GetAsync("/api/exports/measurements?format=xlsx")).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _client.GetAsync("/api/exports/measurements?take=0")).StatusCode);
    }

    [Fact]
    public async Task Dashboard_RecipeAndShiftFiltersAndOperatorCollections()
    {
        var dashboard = await _client.GetFromJsonAsync<DashboardResponse>(
            "/api/dashboard?equipmentId=all&lotId=all&scenario=normal", JsonOptions);
        Assert.NotNull(dashboard);
        Assert.NotEmpty(dashboard.Lots);
        Assert.NotEmpty(dashboard.AuditEvents);
        Assert.All(dashboard.Equipment, item =>
            Assert.Contains(item.Shift, new[] { "early", "late", "night" }));
        Assert.All(
            dashboard.Alerts.Where(item => !item.Id.StartsWith("SIM-")),
            item => Assert.True(Guid.TryParse(item.Id, out _)));

        var first = dashboard.Equipment[0];
        var byRecipe = await _client.GetFromJsonAsync<DashboardResponse>(
            $"/api/dashboard?recipe={Uri.EscapeDataString(first.Recipe)}", JsonOptions);
        Assert.NotNull(byRecipe);
        Assert.Single(byRecipe.Equipment);
        Assert.Equal(first.Id, byRecipe.Equipment[0].Id);

        var byShift = await _client.GetFromJsonAsync<DashboardResponse>(
            $"/api/dashboard?shift={first.Shift}", JsonOptions);
        Assert.NotNull(byShift);
        Assert.Contains(byShift.Equipment, item => item.Id == first.Id);
        Assert.All(byShift.Equipment, item => Assert.Equal(first.Shift, item.Shift));

        var invalid = await _client.GetAsync("/api/dashboard?shift=swing");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}
