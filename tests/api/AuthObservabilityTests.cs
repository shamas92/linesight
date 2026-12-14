using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using ProcessLens.Api.Auth;
using ProcessLens.Api.Contracts;
using Xunit;

namespace ProcessLens.Api.Tests;

public sealed class AuthObservabilityTests
{
    private static readonly Guid SeededAlertId =
        Guid.Parse("40000000-0000-0000-0000-000000000001");
    private const string SigningKey = "test-signing-key-at-least-32-characters-long";

    private static WebApplicationFactory<Program> AuthFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // UseSetting flows into WebApplication.CreateBuilder configuration
            // for minimal-hosting apps; ConfigureAppConfiguration in-memory
            // sources are overridden by appsettings.json in this setup.
            builder.UseSetting("Auth:Enabled", "true");
            builder.UseSetting("Auth:SigningKey", SigningKey);
            builder.UseSetting("Auth:Users:0:Username", "viewer");
            builder.UseSetting("Auth:Users:0:PasswordHash", PasswordHasher.Hash("viewer-pass", 1000));
            builder.UseSetting("Auth:Users:0:Role", "Viewer");
            builder.UseSetting("Auth:Users:1:Username", "operator");
            builder.UseSetting("Auth:Users:1:PasswordHash", PasswordHasher.Hash("operator-pass", 1000));
            builder.UseSetting("Auth:Users:1:Role", "Operator");
            builder.UseSetting("Auth:Users:2:Username", "admin");
            builder.UseSetting("Auth:Users:2:PasswordHash", PasswordHasher.Hash("admin-pass", 1000));
            builder.UseSetting("Auth:Users:2:Role", "Admin");
        });

    private static async Task<string> LoginAsync(
        HttpClient client, string username, string password,
        string? expectedUsername = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(username, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.Equal("Bearer", login.TokenType);
        Assert.Equal(expectedUsername ?? username, login.Username);
        Assert.True(login.ExpiresAt > DateTimeOffset.UtcNow.AddHours(7));
        return login.AccessToken;
    }

    private static HttpRequestMessage WithToken(
        HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return request;
    }

    [Fact]
    public void PasswordHasher_RoundTripsAndRejectsWrongPassword()
    {
        var hash = PasswordHasher.Hash("correct horse", 1000);
        Assert.StartsWith("pbkdf2-sha256$1000$", hash);
        Assert.True(PasswordHasher.IsWellFormed(hash));
        Assert.True(PasswordHasher.Verify("correct horse", hash));
        Assert.False(PasswordHasher.Verify("wrong", hash));
        Assert.False(PasswordHasher.Verify("correct horse", "not-a-hash"));
    }

    [Fact]
    public async Task AuthDisabled_LoginIssuesDemoTokenAndMeReportsDemoOperator()
    {
        using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var me = await client.GetFromJsonAsync<AuthMeResponse>("/api/auth/me");
        Assert.NotNull(me);
        Assert.False(me.AuthEnabled);
        Assert.Equal("demo-operator", me.Username);
        Assert.Equal("Operator", me.Role);

        var token = await LoginAsync(client, "anyone", "anything", "demo-operator");
        Assert.Equal(3, token.Split('.').Length);
        var equipment = await client.GetAsync("/api/equipment");
        Assert.Equal(HttpStatusCode.OK, equipment.StatusCode);
    }

    [Fact]
    public async Task AuthEnabled_LoginSuccessFailureAndMe()
    {
        using var factory = AuthFactory();
        var client = factory.CreateClient();

        var bad = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest("operator", "wrong"));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Equal(
            "application/problem+json", bad.Content.Headers.ContentType?.MediaType);

        var unknown = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest("nobody", "operator-pass"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);

        var noToken = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);

        var token = await LoginAsync(client, "operator", "operator-pass");
        var meResponse = await client.SendAsync(
            WithToken(HttpMethod.Get, "/api/auth/me", token));
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<AuthMeResponse>();
        Assert.NotNull(me);
        Assert.True(me.AuthEnabled);
        Assert.Equal("operator", me.Username);
        Assert.Equal("Operator", me.Role);
    }

    [Fact]
    public async Task AuthEnabled_RolesGateReadsAcknowledgementAndSimulation()
    {
        using var factory = AuthFactory();
        var client = factory.CreateClient();

        var anonymous = await client.GetAsync("/api/equipment");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(
            "application/problem+json",
            anonymous.Content.Headers.ContentType?.MediaType);

        var viewer = await LoginAsync(client, "viewer", "viewer-pass");
        var read = await client.SendAsync(
            WithToken(HttpMethod.Get, "/api/equipment", viewer));
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var viewerAck = await client.SendAsync(WithToken(
            HttpMethod.Post, $"/api/alerts/{SeededAlertId}/acknowledge", viewer,
            new AcknowledgeAlertRequest("viewer", "trying")));
        Assert.Equal(HttpStatusCode.Forbidden, viewerAck.StatusCode);
        Assert.Equal(
            "application/problem+json",
            viewerAck.Content.Headers.ContentType?.MediaType);

        var operatorToken = await LoginAsync(client, "operator", "operator-pass");
        var ack = await client.SendAsync(WithToken(
            HttpMethod.Post, $"/api/alerts/{SeededAlertId}/acknowledge", operatorToken,
            new AcknowledgeAlertRequest("Someone Else", "Checked from token test.")));
        Assert.Equal(HttpStatusCode.OK, ack.StatusCode);
        var alert = await ack.Content.ReadFromJsonAsync<AlertResponse>(
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            });
        Assert.NotNull(alert);
        Assert.Equal("operator", alert.AcknowledgedBy);
        Assert.Equal("Checked from token test.", alert.AcknowledgementComment);

        var operatorSimulation = await client.SendAsync(WithToken(
            HttpMethod.Post, "/api/simulations/run", operatorToken,
            new SimulationRunRequest(Scenario: "Normal", Points: 5, Seed: 7)));
        Assert.Equal(HttpStatusCode.Forbidden, operatorSimulation.StatusCode);

        var admin = await LoginAsync(client, "admin", "admin-pass");
        var adminSimulation = await client.SendAsync(WithToken(
            HttpMethod.Post, "/api/simulations/run", admin,
            new SimulationRunRequest(Scenario: "Normal", Points: 5, Seed: 7)));
        Assert.Equal(HttpStatusCode.Created, adminSimulation.StatusCode);
    }

    [Fact]
    public async Task AuthEnabled_ExpiredAndTamperedTokensReturn401()
    {
        using var factory = AuthFactory();
        var client = factory.CreateClient();
        var options = new AuthOptions { Enabled = true, SigningKey = SigningKey };
        var tokens = new JwtTokenService(options);
        var user = new AuthenticatedUser("operator", ProcessLensRole.Operator);

        var (expired, _) = tokens.Issue(
            user, DateTimeOffset.UtcNow.AddHours(-9), TimeSpan.FromHours(8));
        var expiredResponse = await client.SendAsync(
            WithToken(HttpMethod.Get, "/api/equipment", expired));
        Assert.Equal(HttpStatusCode.Unauthorized, expiredResponse.StatusCode);

        var (valid, _) = tokens.Issue(user);
        var tampered = valid[..^2] + (valid[^2] == 'A' ? "B" : "A") + valid[^1];
        var tamperedResponse = await client.SendAsync(
            WithToken(HttpMethod.Get, "/api/equipment", tampered));
        Assert.Equal(HttpStatusCode.Unauthorized, tamperedResponse.StatusCode);
    }

    [Fact]
    public void AuthEnabled_ShortSigningKeyFailsValidation()
    {
        var options = new AuthOptions { Enabled = true, SigningKey = "short" };
        var error = Assert.Throws<InvalidOperationException>(options.Validate);
        Assert.Contains("Auth:SigningKey", error.Message);
    }

    [Fact]
    public async Task HealthLiveReadyMetricsAndCorrelationHeader()
    {
        using var factory = AuthFactory();
        var client = factory.CreateClient();

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);

        var ready = await client.GetFromJsonAsync<ReadinessResponse>("/health/ready");
        Assert.NotNull(ready);
        Assert.Equal("Ready", ready.Status);
        Assert.True(ready.EquipmentCount > 0);
        Assert.Equal("not-configured", ready.Database);

        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Correlation-ID", "test-correlation_1.2");
        var health = await client.SendAsync(request);
        Assert.Equal(
            "test-correlation_1.2",
            health.Headers.GetValues("X-Correlation-ID").Single());

        var generated = await client.GetAsync("/health");
        var generatedId = generated.Headers.GetValues("X-Correlation-ID").Single();
        Assert.True(Guid.TryParse(generatedId, out _));

        var unsafeRequest = new HttpRequestMessage(HttpMethod.Get, "/health");
        unsafeRequest.Headers.Add("X-Correlation-ID", "bad value with spaces!");
        var unsafeResponse = await client.SendAsync(unsafeRequest);
        Assert.NotEqual(
            "bad value with spaces!",
            unsafeResponse.Headers.GetValues("X-Correlation-ID").Single());

        var metrics = await client.GetStringAsync("/metrics");
        Assert.Contains("processlens_http_requests_total", metrics);
        Assert.Contains("processlens_http_request_duration_seconds_bucket", metrics);
        Assert.Contains("processlens_http_request_duration_seconds_sum", metrics);
        Assert.Contains("processlens_http_request_duration_seconds_count", metrics);
        Assert.Contains("processlens_alerts_open", metrics);
        Assert.Contains("processlens_measurements_total", metrics);
        Assert.Contains("processlens_uptime_seconds", metrics);
    }
}
