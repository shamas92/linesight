using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using ProcessLens.Api.Contracts;
using Xunit;

namespace ProcessLens.Api.Tests;

public sealed class EndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public EndpointTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetHealth_ReturnsHealthySyntheticService()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var health = await response.Content.ReadFromJsonAsync<HealthResponse>(JsonOptions);
        Assert.NotNull(health);
        Assert.Equal("Healthy", health.Status);
        Assert.Equal("Synthetic", health.DataMode);
    }

    [Fact]
    public async Task GetEquipment_ReturnsSeededEquipmentWithSensors()
    {
        var equipment = await _client.GetFromJsonAsync<List<EquipmentResponse>>(
            "/api/equipment", JsonOptions);

        Assert.NotNull(equipment);
        Assert.Equal(3, equipment.Count);
        Assert.All(equipment, item => Assert.NotEmpty(item.Sensors));
    }

    [Fact]
    public async Task GetEquipmentById_UnknownId_ReturnsProblemDetails()
    {
        var response = await _client.GetAsync($"/api/equipment/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetMeasurements_InvalidTake_ReturnsValidationProblem()
    {
        var response = await _client.GetAsync("/api/measurements?take=0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PostSimulation_ValidRequest_ReturnsCreatedRun()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/simulations/run",
            new SimulationRunRequest(
                Scenario: "Normal",
                Points: 12,
                Seed: 99,
                StartTime: DateTimeOffset.UtcNow.AddMinutes(-30)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var run = await response.Content.ReadFromJsonAsync<SimulationRunResponse>(JsonOptions);
        Assert.NotNull(run);
        Assert.Equal(12, run.GeneratedMeasurements);
    }

    [Fact]
    public async Task PostSimulation_InvalidRequest_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/simulations/run",
            new SimulationRunRequest(Scenario: "Nope", Points: 0));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetDashboard_ReturnsSyntheticDashboardContract()
    {
        var dashboard = await _client.GetFromJsonAsync<DashboardResponse>(
            "/api/dashboard?equipmentId=all&lotId=all&scenario=spike", JsonOptions);

        Assert.NotNull(dashboard);
        Assert.True(dashboard.Synthetic);
        Assert.NotEmpty(dashboard.Equipment);
        Assert.NotEmpty(dashboard.Measurements);
        Assert.Contains(dashboard.Alerts, alert => alert.Id == "SIM-SPIKE");
        Assert.True(dashboard.ControlLimits.UpperControlLimit >
                    dashboard.ControlLimits.LowerControlLimit);
    }
}
