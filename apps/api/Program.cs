using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using LineSight.Api.Contracts;
using LineSight.Api.Data;
using Microsoft.EntityFrameworkCore;
using LineSight.Api.Data.Persistence;
using LineSight.Api.Domain;
using LineSight.Api.Ingestion;
using LineSight.Api.Services;
using LineSight.Api.Auth;
using LineSight.Api.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "LineSight API",
        Version = "v1",
        Description = "Synthetic equipment-data and statistical process control API. " +
                      "All seeded and simulated data is synthetic."
    });
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT from POST /api/auth/login (required when Auth:Enabled is true)."
    });
});
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddCors(options =>
{
    options.AddPolicy("LocalFrontend", policy =>
    {
        policy
            .WithOrigins(
                "http://localhost:3000",
                "http://127.0.0.1:3000",
                "http://localhost:5173",
                "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var lineSightConnectionString =
    NormalizeConnectionString(builder.Configuration.GetConnectionString("LineSight"));
var usePostgreSql = !string.IsNullOrWhiteSpace(lineSightConnectionString);

if (usePostgreSql)
{
    builder.Services.AddDbContext<LineSightDbContext>(options =>
        options.UseNpgsql(lineSightConnectionString));
    builder.Services.AddScoped<ILineSightRepository, EfLineSightRepository>();
    builder.Services.AddScoped<IMeasurementIngestionStore, EfMeasurementIngestionStore>();
}
else
{
    builder.Services.AddSingleton<ILineSightRepository, InMemoryLineSightRepository>();
    builder.Services.AddSingleton<IMeasurementIngestionStore, InMemoryMeasurementIngestionStore>();
}

builder.Services.AddScoped<SimulationService>();
builder.Services.AddSingleton<MeasurementIngestionOptions>();
builder.Services.AddScoped<IMeasurementReferenceValidator,
    RepositoryMeasurementReferenceValidator>();
builder.Services.AddScoped<IMeasurementIngestionService, MeasurementIngestionService>();

var authOptions = builder.Configuration.GetSection("Auth").Get<AuthOptions>()
    ?? new AuthOptions();
authOptions.Validate();
const string DummyPasswordHash =
    "pbkdf2-sha256$210000$AAAAAAAAAAAAAAAAAAAAAA==$" +
    "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
builder.Services.AddSingleton(authOptions);
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<LineSightMetrics>();

var app = builder.Build();

if (usePostgreSql)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<LineSightDbContext>();
    await db.Database.MigrateAsync();
    await LineSightSeedInitializer.InitializeAsync(db);
}

app.UseExceptionHandler();
app.UseMiddleware<ObservabilityMiddleware>();
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "LineSight API v1");
    options.RoutePrefix = "swagger";
});
app.UseCors("LocalFrontend");
app.UseMiddleware<AuthMiddleware>();

app.MapGet("/health", () => Results.Ok(new HealthResponse(
        "Healthy",
        "LineSight.Api",
        "Synthetic",
        DateTimeOffset.UtcNow)))
    .WithName("GetHealth")
    .WithTags("System")
    .Produces<HealthResponse>(StatusCodes.Status200OK);

app.MapGet("/health/live", () => Results.Ok(new HealthResponse(
        "Alive",
        "LineSight.Api",
        "Synthetic",
        DateTimeOffset.UtcNow)))
    .WithName("GetHealthLive")
    .WithTags("System")
    .Produces<HealthResponse>(StatusCodes.Status200OK);

app.MapGet("/health/ready", async (
        ILineSightRepository repository,
        IServiceProvider services,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var equipmentCount = repository.GetEquipment().Count;
            var database = "not-configured";
            if (usePostgreSql)
            {
                var db = services.GetRequiredService<LineSightDbContext>();
                if (!await db.Database.CanConnectAsync(cancellationToken))
                {
                    return Results.Problem(
                        title: "Not ready",
                        detail: "PostgreSQL is configured but not reachable.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }
                database = "connected";
            }
            return Results.Ok(new ReadinessResponse(
                "Ready", equipmentCount, database, DateTimeOffset.UtcNow));
        }
        catch (Exception)
        {
            return Results.Problem(
                title: "Not ready",
                detail: "The repository is not reachable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    })
    .WithName("GetHealthReady")
    .WithTags("System")
    .Produces<ReadinessResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

app.MapGet("/metrics", (
        LineSightMetrics metrics, ILineSightRepository repository) =>
    {
        var openAlerts = repository.GetAlerts(
            new AlertQuery(Acknowledged: false, Take: 500)).Count;
        var measurements = repository.GetMeasurements(
            new MeasurementQuery(Take: 500)).Count;
        return Results.Text(
            metrics.Render(openAlerts, measurements),
            "text/plain; version=0.0.4; charset=utf-8");
    })
    .WithName("GetMetrics")
    .WithTags("System")
    .Produces(StatusCodes.Status200OK);

app.MapPost("/api/auth/login", (
        LoginRequest request, AuthOptions auth, JwtTokenService tokens) =>
    {
        if (!auth.Enabled)
        {
            // Uniform UI flow while auth is disabled: issue a demo token.
            // Authorization is bypassed in this mode, so it is not a
            // security boundary. Enable Auth and configure real users and a
            // signing key for any shared deployment.
            var demo = new AuthenticatedUser("demo-operator", LineSightRole.Operator);
            var (demoToken, demoExpiry) = tokens.Issue(demo);
            return Results.Ok(new LoginResponse(
                demoToken, "Bearer", demoExpiry, demo.Username, demo.Role.ToString()));
        }

        var username = request.Username?.Trim() ?? string.Empty;
        var user = auth.Users.FirstOrDefault(item =>
            string.Equals(item.Username, username, StringComparison.OrdinalIgnoreCase));
        var password = request.Password ?? string.Empty;
        // Verify against a dummy hash for unknown users to avoid an obvious
        // timing difference between "no such user" and "wrong password".
        var verified = user is not null
            ? PasswordHasher.Verify(password, user.PasswordHash)
            : PasswordHasher.Verify(password, DummyPasswordHash);
        if (user is null || !verified)
        {
            return Results.Problem(
                title: "Invalid credentials",
                detail: "Username or password is incorrect.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var authenticated = new AuthenticatedUser(user.Username, user.ParsedRole);
        var (token, expiresAt) = tokens.Issue(authenticated);
        return Results.Ok(new LoginResponse(
            token, "Bearer", expiresAt, authenticated.Username,
            authenticated.Role.ToString()));
    })
    .WithName("Login")
    .WithTags("Auth")
    .Accepts<LoginRequest>("application/json")
    .Produces<LoginResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status401Unauthorized);

app.MapGet("/api/auth/me", (HttpContext context, AuthOptions auth) =>
    {
        if (!auth.Enabled)
        {
            return Results.Ok(new AuthMeResponse(
                false, "demo-operator", nameof(LineSightRole.Operator)));
        }
        var user = AuthMiddleware.CurrentUser(context);
        return user is null
            ? Results.Problem(
                title: "Authentication required",
                detail: "A valid Bearer token is required.",
                statusCode: StatusCodes.Status401Unauthorized)
            : Results.Ok(new AuthMeResponse(true, user.Username, user.Role.ToString()));
    })
    .WithName("GetCurrentUser")
    .WithTags("Auth")
    .Produces<AuthMeResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status401Unauthorized);

app.MapGet("/api/equipment", (ILineSightRepository repository) =>
    {
        var equipment = repository.GetEquipment()
            .Select(item => ToEquipmentResponse(repository, item))
            .ToArray();
        return Results.Ok(equipment);
    })
    .WithName("GetEquipment")
    .WithTags("Equipment")
    .Produces<IReadOnlyList<EquipmentResponse>>(StatusCodes.Status200OK);

app.MapGet("/api/equipment/{id:guid}", (Guid id, ILineSightRepository repository) =>
    {
        var equipment = repository.GetEquipmentById(id);
        return equipment is null
            ? Results.Problem(
                title: "Equipment not found",
                detail: $"No synthetic equipment exists with id '{id}'.",
                statusCode: StatusCodes.Status404NotFound)
            : Results.Ok(ToEquipmentResponse(repository, equipment));
    })
    .WithName("GetEquipmentById")
    .WithTags("Equipment")
    .Produces<EquipmentResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status404NotFound);

app.MapGet("/api/measurements", (
        Guid? equipmentId,
        Guid? sensorId,
        Guid? lotId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int? take,
        ILineSightRepository repository) =>
    {
        var requestedTake = take ?? 100;
        if (requestedTake is < 1 or > 500)
        {
            return ValidationProblem(
                nameof(take),
                "Take must be between 1 and 500.");
        }

        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            return ValidationProblem(
                nameof(from),
                "From must be earlier than or equal to To.");
        }

        var measurements = repository.GetMeasurements(new MeasurementQuery(
                equipmentId,
                sensorId,
                lotId,
                from,
                to,
                requestedTake))
            .Select(MeasurementResponse.FromDomain)
            .ToArray();

        return Results.Ok(measurements);
    })
    .WithName("GetMeasurements")
    .WithTags("Measurements")
    .Produces<IReadOnlyList<MeasurementResponse>>(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);

app.MapGet("/api/alerts", (
        Guid? equipmentId,
        string? severity,
        bool? acknowledged,
        int? take,
        ILineSightRepository repository) =>
    {
        var requestedTake = take ?? 100;
        if (requestedTake is < 1 or > 500)
        {
            return ValidationProblem(
                nameof(take),
                "Take must be between 1 and 500.");
        }

        AlertSeverity? parsedSeverity = null;
        if (!string.IsNullOrWhiteSpace(severity))
        {
            if (!Enum.TryParse<AlertSeverity>(severity, ignoreCase: true, out var value) ||
                !Enum.IsDefined(value))
            {
                return ValidationProblem(
                    nameof(severity),
                    "Severity must be Info, Warning, or Critical.");
            }

            parsedSeverity = value;
        }

        var alerts = repository.GetAlerts(new AlertQuery(
                equipmentId,
                parsedSeverity,
                acknowledged,
                requestedTake))
            .Select(AlertResponse.FromDomain)
            .ToArray();

        return Results.Ok(alerts);
    })
    .WithName("GetAlerts")
    .WithTags("Alerts")
    .Produces<IReadOnlyList<AlertResponse>>(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);

app.MapGet("/api/lots", (ILineSightRepository repository) =>
        Results.Ok(repository.GetLots()
            .Select(lot => ToLotResponse(repository, lot))
            .ToArray()))
    .WithName("GetLots")
    .WithTags("Lots")
    .Produces<IReadOnlyList<LotResponse>>(StatusCodes.Status200OK);

app.MapGet("/api/lots/{id:guid}", (Guid id, ILineSightRepository repository) =>
    {
        var lot = repository.GetLotById(id);
        return lot is null
            ? Results.Problem(
                title: "Lot not found",
                detail: $"No synthetic lot exists with id '{id}'.",
                statusCode: StatusCodes.Status404NotFound)
            : Results.Ok(ToLotDetailResponse(repository, lot));
    })
    .WithName("GetLotById")
    .WithTags("Lots")
    .Produces<LotDetailResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status404NotFound);

app.MapGet("/api/equipment/{id:guid}/detail", (Guid id, ILineSightRepository repository) =>
    {
        var equipment = repository.GetEquipmentById(id);
        if (equipment is null)
        {
            return Results.Problem(
                title: "Equipment not found",
                detail: $"No synthetic equipment exists with id '{id}'.",
                statusCode: StatusCodes.Status404NotFound);
        }

        var measurements = repository.GetMeasurements(
            new MeasurementQuery(EquipmentId: id, Take: 500));
        var alerts = repository.GetAlerts(new AlertQuery(EquipmentId: id, Take: 500));
        var lotCodesById = repository.GetLots().ToDictionary(lot => lot.Id, lot => lot.Code);
        var lotCodes = measurements
            .Where(item => item.LotId.HasValue)
            .Select(item => lotCodesById.TryGetValue(item.LotId!.Value, out var code)
                ? code
                : item.LotId.Value.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var auditEntityIds = alerts.Select(alert => alert.Id).Append(id).ToHashSet();
        var auditEvents = repository.GetAuditEvents(500)
            .Where(item => auditEntityIds.Contains(item.EntityId))
            .Take(20)
            .Select(AuditEventResponse.FromDomain)
            .ToArray();

        return Results.Ok(new EquipmentDetailResponse(
            ToEquipmentResponse(repository, equipment),
            lotCodes,
            measurements.Take(20).Select(MeasurementResponse.FromDomain).ToArray(),
            alerts.Take(20).Select(AlertResponse.FromDomain).ToArray(),
            auditEvents));
    })
    .WithName("GetEquipmentDetail")
    .WithTags("Equipment")
    .Produces<EquipmentDetailResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status404NotFound);

app.MapGet("/api/audit-events", (
        Guid? entityId,
        int? take,
        ILineSightRepository repository) =>
    {
        var requestedTake = take ?? 100;
        if (requestedTake is < 1 or > 500)
        {
            return ValidationProblem(nameof(take), "Take must be between 1 and 500.");
        }

        var events = repository.GetAuditEvents(500)
            .Where(item => entityId is null || item.EntityId == entityId.Value)
            .Take(requestedTake)
            .Select(AuditEventResponse.FromDomain)
            .ToArray();
        return Results.Ok(events);
    })
    .WithName("GetAuditEvents")
    .WithTags("Audit")
    .Produces<IReadOnlyList<AuditEventResponse>>(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);

app.MapPost("/api/alerts/{id:guid}/acknowledge", (
        Guid id,
        AcknowledgeAlertRequest request,
        HttpContext context,
        AuthOptions auth,
        ILineSightRepository repository) =>
    {
        // With auth enabled the actor is the token username; any body actor
        // is ignored so acknowledgements cannot be attributed to someone else.
        var actor = auth.Enabled
            ? AuthMiddleware.CurrentUser(context)?.Username
            : request.Actor?.Trim();
        var comment = string.IsNullOrWhiteSpace(request.Comment)
            ? null
            : request.Comment.Trim();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 80)
        {
            errors[nameof(request.Actor)] =
                ["Actor is required and must be 1 to 80 characters."];
        }
        if (comment is { Length: > 500 })
        {
            errors[nameof(request.Comment)] =
                ["Comment must be at most 500 characters."];
        }
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(
                errors,
                title: "Acknowledgement request is invalid",
                detail: "Correct the highlighted fields and try again.");
        }

        var alert = repository.AcknowledgeAlert(
            id, actor!, comment, DateTimeOffset.UtcNow);
        return alert is null
            ? Results.Problem(
                title: "Alert not found",
                detail: $"No synthetic alert exists with id '{id}'.",
                statusCode: StatusCodes.Status404NotFound)
            : Results.Ok(AlertResponse.FromDomain(alert));
    })
    .WithName("AcknowledgeAlert")
    .WithTags("Alerts")
    .Accepts<AcknowledgeAlertRequest>("application/json")
    .Produces<AlertResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status404NotFound)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);

app.MapGet("/api/exports/measurements", (
        string? format,
        Guid? equipmentId,
        Guid? lotId,
        int? take,
        ILineSightRepository repository) =>
    {
        var normalizedFormat = string.IsNullOrWhiteSpace(format)
            ? "csv"
            : format.Trim().ToLowerInvariant();
        if (normalizedFormat is not ("csv" or "json" or "knime"))
        {
            return ValidationProblem(
                nameof(format), "Format must be csv, json, or knime.");
        }

        var requestedTake = take ?? 500;
        if (requestedTake is < 1 or > 500)
        {
            return ValidationProblem(nameof(take), "Take must be between 1 and 500.");
        }

        var equipmentById = repository.GetEquipment().ToDictionary(item => item.Id);
        var sensorsById = repository.GetSensors().ToDictionary(item => item.Id);
        var lotsById = repository.GetLots().ToDictionary(item => item.Id);
        var rows = repository.GetMeasurements(new MeasurementQuery(
                EquipmentId: equipmentId,
                LotId: lotId,
                Take: requestedTake))
            .Select(item => new ExportMeasurementResponse(
                item.Timestamp.ToUniversalTime(),
                equipmentById.TryGetValue(item.EquipmentId, out var equipment)
                    ? equipment.Code
                    : item.EquipmentId.ToString(),
                sensorsById.TryGetValue(item.SensorId, out var sensor)
                    ? sensor.Code
                    : item.SensorId.ToString(),
                item.LotId.HasValue && lotsById.TryGetValue(item.LotId.Value, out var lot)
                    ? lot.Code
                    : string.Empty,
                item.Value,
                sensor?.Unit ?? string.Empty,
                item.Quality.ToString().ToLowerInvariant(),
                item.Source,
                true))
            .ToArray();

        if (normalizedFormat == "json")
        {
            var payload = new MeasurementExportResponse(
                DateTimeOffset.UtcNow, true, rows.Length, rows);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(
                payload,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return Results.File(
                bytes, "application/json", "linesight-measurements.json");
        }

        var csv = new StringBuilder();
        csv.AppendLine(
            "timestamp_utc,equipment_code,sensor_code,lot_code,value,unit,quality,source,synthetic");
        foreach (var row in rows)
        {
            csv.AppendJoin(',', new[]
            {
                Csv(row.TimestampUtc.ToString("O", CultureInfo.InvariantCulture)),
                Csv(row.EquipmentCode),
                Csv(row.SensorCode),
                Csv(row.LotCode),
                Csv(row.Value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty),
                Csv(row.Unit),
                Csv(row.Quality),
                Csv(row.Source),
                Csv(row.Synthetic ? "true" : "false")
            }).AppendLine();
        }

        return Results.File(
            Encoding.UTF8.GetBytes(csv.ToString()),
            "text/csv",
            normalizedFormat == "knime"
                ? "linesight-measurements-knime.csv"
                : "linesight-measurements.csv");
    })
    .WithName("ExportMeasurements")
    .WithTags("Exports")
    .Produces(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);

app.MapPost("/api/simulations/run", (
        SimulationRunRequest request,
        SimulationService simulationService) =>
    {
        var result = simulationService.Run(request);
        if (!result.IsValid)
        {
            var errors = result.Errors
                .GroupBy(error => error.Field)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.Message).ToArray());

            return Results.ValidationProblem(
                errors,
                title: "Simulation request is invalid",
                detail: "Correct the highlighted fields and try again.");
        }

        return Results.Created(
            $"/api/measurements?take={result.Response!.GeneratedMeasurements}",
            result.Response);
    })
    .WithName("RunSimulation")
    .WithTags("Simulations")
    .Accepts<SimulationRunRequest>("application/json")
    .Produces<SimulationRunResponse>(StatusCodes.Status201Created)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);


// Real-data mode: precomputed summary of the UCI SECOM dataset
// (real semiconductor production data, CC BY 4.0). Read-only
// reference data, served from the committed JSON the Python
// analytics service generates; identical in in-memory and
// PostgreSQL modes.
app.MapGet("/api/secom", (IWebHostEnvironment env) =>
    {
        var path = Path.Combine(
            env.ContentRootPath, "Data", "Secom", "secom-summary.json");
        if (!File.Exists(path))
        {
            return Results.NotFound(new { error = "SECOM summary not found." });
        }
        return Results.Content(
            File.ReadAllText(path), "application/json");
    })
    .WithName("GetSecomSummary")
    .WithTags("RealData");

app.MapGet("/api/dashboard", (
        string? equipmentId,
        string? lotId,
        string? scenario,
        string? recipe,
        string? shift,
        ILineSightRepository repository) =>
    {
        var normalizedScenario = string.IsNullOrWhiteSpace(scenario)
            ? "normal"
            : scenario.Trim().ToLowerInvariant();
        if (normalizedScenario is not ("normal" or "drift" or "spike" or "missing-data"))
        {
            return ValidationProblem(
                nameof(scenario),
                "Scenario must be normal, drift, spike, or missing-data.");
        }

        var normalizedShift = string.IsNullOrWhiteSpace(shift)
            ? "all"
            : shift.Trim().ToLowerInvariant();
        if (normalizedShift is not ("all" or "early" or "late" or "night"))
        {
            return ValidationProblem(
                nameof(shift), "Shift must be all, early, late, or night.");
        }

        var allEquipment = repository.GetEquipment();
        var latestByEquipment = allEquipment.ToDictionary(
            item => item.Id,
            item => repository.GetMeasurements(
                new MeasurementQuery(EquipmentId: item.Id, Take: 1)).FirstOrDefault());
        string RecipeFor(Equipment item) => $"SYN-{item.Code}-01";
        string ShiftFor(Equipment item) =>
            ShiftName(latestByEquipment[item.Id]?.Timestamp);
        var selectedEquipment = allEquipment
            .Where(item => string.IsNullOrWhiteSpace(equipmentId) ||
                           equipmentId == "all" ||
                           string.Equals(item.Code, equipmentId, StringComparison.OrdinalIgnoreCase))
            .Where(item => string.IsNullOrWhiteSpace(recipe) ||
                           recipe == "all" ||
                           string.Equals(RecipeFor(item), recipe.Trim(),
                               StringComparison.OrdinalIgnoreCase))
            .Where(item => normalizedShift == "all" ||
                           ShiftFor(item) == normalizedShift)
            .ToArray();
        var lots = repository.GetLots().ToDictionary(item => item.Id, item => item.Code);
        var sensors = repository.GetSensors().ToDictionary(item => item.Id);
        var equipmentById = allEquipment.ToDictionary(item => item.Id);

        string LotCode(Guid? id) => id.HasValue && lots.TryGetValue(id.Value, out var code)
            ? code
            : "LOT-UNASSIGNED";

        var dashboardEquipment = selectedEquipment.Select(item =>
        {
            var latest = latestByEquipment[item.Id];
            var openAlerts = repository.GetAlerts(
                new AlertQuery(EquipmentId: item.Id, Acknowledged: false, Take: 500)).Count;
            var status = item.Status switch
            {
                EquipmentStatus.Alarm => "alarm",
                EquipmentStatus.Maintenance => "idle",
                EquipmentStatus.Idle => "idle",
                _ when openAlerts > 0 => "warning",
                _ => "running"
            };
            return new DashboardEquipmentResponse(
                item.Code,
                item.Name,
                item.Area,
                status,
                RecipeFor(item),
                ShiftFor(item),
                LotCode(latest?.LotId),
                Math.Max(12, 42 - openAlerts * 4),
                Math.Round(Math.Max(90, 99.2 - openAlerts * 1.4), 1),
                latest is null ? "No data" : latest.Timestamp.ToString("HH:mm 'UTC'"));
        }).ToArray();

        var selectedIds = selectedEquipment.Select(item => item.Id).ToHashSet();
        var rawMeasurements = repository.GetMeasurements(new MeasurementQuery(Take: 500))
            .Where(item => selectedIds.Contains(item.EquipmentId))
            .Where(item => string.IsNullOrWhiteSpace(lotId) || lotId == "all" ||
                           string.Equals(LotCode(item.LotId), lotId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Timestamp)
            .TakeLast(96)
            .ToArray();

        var dashboardMeasurements = rawMeasurements.Select((item, index) =>
        {
            double? value = item.Value;
            if (value.HasValue)
            {
                value = normalizedScenario switch
                {
                    "drift" => value.Value + index * 0.08,
                    "spike" when index == rawMeasurements.Length - 2 => value.Value + 4.8,
                    "spike" when index == rawMeasurements.Length - 1 => value.Value + 3.9,
                    "missing-data" when index % 7 == 3 => null,
                    _ => value
                };
            }
            return new DashboardMeasurementResponse(
                item.Timestamp,
                value.HasValue ? Math.Round(value.Value, 2) : null,
                LotCode(item.LotId),
                equipmentById[item.EquipmentId].Code);
        }).ToArray();

        var dashboardAlerts = repository.GetAlerts(new AlertQuery(Take: 100))
            .Where(item => selectedIds.Contains(item.EquipmentId))
            .Where(item => string.IsNullOrWhiteSpace(lotId) || lotId == "all" ||
                           string.Equals(LotCode(item.LotId), lotId, StringComparison.OrdinalIgnoreCase))
            .Select(item => new DashboardAlertResponse(
                item.Id.ToString(),
                item.Severity.ToString().ToLowerInvariant(),
                equipmentById[item.EquipmentId].Code,
                LotCode(item.LotId),
                item.Rule,
                item.Message,
                item.CreatedAt.ToString("HH:mm 'UTC'"),
                item.AcknowledgedAt.HasValue,
                item.AcknowledgedBy,
                item.AcknowledgementComment))
            .ToList();

        if (normalizedScenario != "normal" && selectedEquipment.Length > 0)
        {
            var first = selectedEquipment[0];
            dashboardAlerts.Insert(0, new DashboardAlertResponse(
                $"SIM-{normalizedScenario.ToUpperInvariant()}",
                normalizedScenario == "spike" ? "critical" : "warning",
                first.Code,
                dashboardEquipment[0].LotId,
                normalizedScenario switch
                {
                    "drift" => "Nelson Rule 2",
                    "spike" => "Western Electric Rule 1",
                    _ => "Data completeness"
                },
                normalizedScenario switch
                {
                    "drift" => "Synthetic preview shows a sustained upward drift.",
                    "spike" => "Synthetic preview contains a point beyond the control limit.",
                    _ => "Synthetic preview contains missing expected measurements."
                },
                DateTimeOffset.UtcNow.ToString("HH:mm 'UTC'"),
                false,
                null,
                null));
        }

        var primarySensor = selectedEquipment
            .SelectMany(item => repository.GetSensors(item.Id))
            .FirstOrDefault() ?? sensors.Values.FirstOrDefault();
        var center = primarySensor?.Target ?? 100;
        var halfSpecRange = primarySensor is null
            ? 2
            : Math.Max(0.1, (primarySensor.UpperSpecificationLimit -
                              primarySensor.LowerSpecificationLimit) / 2);
        var controlLimits = new DashboardControlLimitsResponse(
            center,
            Math.Round(center + halfSpecRange * 0.75, 2),
            Math.Round(center - halfSpecRange * 0.75, 2),
            primarySensor?.Unit ?? "nm",
            primarySensor?.Name ?? "Critical dimension");

        var allMeasurements = repository.GetMeasurements(new MeasurementQuery(Take: 500));
        var allAlerts = repository.GetAlerts(new AlertQuery(Take: 500));
        var dashboardLots = repository.GetLots()
            .Select(lot => new DashboardLotResponse(
                lot.Code,
                lot.Product,
                lot.Status switch
                {
                    LotStatus.InProcess => "in-process",
                    LotStatus.OnHold => "on-hold",
                    _ => "completed"
                },
                allMeasurements.Count(item => item.LotId == lot.Id),
                allAlerts.Count(item => item.LotId == lot.Id &&
                                        !item.AcknowledgedAt.HasValue)))
            .ToArray();
        var dashboardAuditEvents = repository.GetAuditEvents(20)
            .Select(item => new DashboardAuditEventResponse(
                item.Id.ToString(),
                item.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                item.Actor,
                item.Action,
                item.EntityType,
                item.EntityId.ToString(),
                item.Details))
            .ToArray();

        return Results.Ok(new DashboardResponse(
            DateTimeOffset.UtcNow,
            true,
            dashboardEquipment,
            dashboardMeasurements,
            dashboardAlerts,
            controlLimits,
            dashboardLots,
            dashboardAuditEvents));
    })
    .WithName("GetDashboard")
    .WithTags("Dashboard")
    .Produces<DashboardResponse>(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);


app.MapPost("/api/measurements/batch", async (
        HttpRequest httpRequest,
        MeasurementBatchIngestionRequest request,
        IMeasurementIngestionService ingestion,
        ILineSightRepository repository,
        CancellationToken cancellationToken) =>
    {
        var key = httpRequest.Headers["Idempotency-Key"].FirstOrDefault();
        var result = await ingestion.IngestAsync(key, request, cancellationToken);

        if (result.Response is not null)
        {
            httpRequest.HttpContext.Response.Headers["Idempotency-Key"] =
                result.Response.IdempotencyKey;
            httpRequest.HttpContext.Response.Headers["X-Request-Fingerprint"] =
                result.Response.RequestFingerprint;

            if (!usePostgreSql && request.Measurements is not null)
            {
                var acceptedIds = result.Response.Items
                    .Where(item => item.Outcome == MeasurementIngestionItemOutcome.Accepted)
                    .ToDictionary(item => item.ClientMeasurementId, item => item.MeasurementId);
                var accepted = request.Measurements
                    .Where(item => acceptedIds.ContainsKey(item.ClientMeasurementId.Trim()))
                    .Select(item => new Measurement(
                        acceptedIds[item.ClientMeasurementId.Trim()],
                        item.EquipmentId,
                        item.SensorId,
                        item.LotId,
                        item.Timestamp.ToUniversalTime(),
                        item.Value,
                        item.Quality,
                        MeasurementIngestionFingerprint.NormalizeSource(item.Source)))
                    .ToArray();
                repository.AddMeasurements(accepted);
            }
        }

        return result.Status switch
        {
            MeasurementIngestionStatus.Created => Results.Created(
                "/api/measurements", result.Response),
            MeasurementIngestionStatus.Replayed or
            MeasurementIngestionStatus.Duplicate or
            MeasurementIngestionStatus.PartialDuplicate =>
                Results.Ok(result.Response),
            MeasurementIngestionStatus.Conflict => Results.Problem(
                title: "Measurement ingestion conflict",
                detail: string.Join("; ",
                    (result.Conflicts ?? []).Select(item => item.Message)),
                statusCode: StatusCodes.Status409Conflict),
            _ => Results.ValidationProblem(
                (result.ValidationErrors ?? [])
                    .GroupBy(item => item.Field)
                    .ToDictionary(
                        group => group.Key,
                        group => group.Select(item => item.Message).ToArray()),
                title: "Measurement ingestion request is invalid")
        };
    })
    .WithName("IngestMeasurementBatch")
    .WithTags("Measurements")
    .Accepts<MeasurementBatchIngestionRequest>("application/json")
    .Produces<MeasurementBatchIngestionResponse>(StatusCodes.Status201Created)
    .Produces<MeasurementBatchIngestionResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status409Conflict)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);

app.Run();

static EquipmentResponse ToEquipmentResponse(
    ILineSightRepository repository,
    Equipment equipment)
{
    var sensors = repository.GetSensors(equipment.Id);
    var measurements = repository.GetMeasurements(
        new MeasurementQuery(EquipmentId: equipment.Id, Take: 1));
    var openAlerts = repository.GetAlerts(
        new AlertQuery(EquipmentId: equipment.Id, Acknowledged: false, Take: 500));

    return new EquipmentResponse(
        equipment.Id,
        equipment.Code,
        equipment.Name,
        equipment.Area,
        equipment.Status,
        equipment.InstalledAt,
        sensors.Count,
        openAlerts.Count,
        measurements.FirstOrDefault()?.Timestamp,
        sensors.Select(SensorResponse.FromDomain).ToArray());
}


static LotResponse ToLotResponse(ILineSightRepository repository, Lot lot)
{
    var measurements = repository.GetMeasurements(
        new MeasurementQuery(LotId: lot.Id, Take: 500));
    var alerts = repository.GetAlerts(new AlertQuery(Take: 500))
        .Where(item => item.LotId == lot.Id)
        .ToArray();
    var equipmentById = repository.GetEquipment().ToDictionary(item => item.Id);
    var equipmentCodes = measurements
        .Select(item => equipmentById.TryGetValue(item.EquipmentId, out var equipment)
            ? equipment.Code
            : item.EquipmentId.ToString())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    return new LotResponse(
        lot.Id,
        lot.Code,
        lot.Product,
        lot.StartedAt,
        lot.CompletedAt,
        lot.Status,
        measurements.Count,
        measurements.Count(item => item.Quality == MeasurementQuality.Missing ||
                                   !item.Value.HasValue),
        alerts.Length,
        alerts.Count(item => !item.AcknowledgedAt.HasValue),
        equipmentCodes,
        measurements.FirstOrDefault()?.Timestamp);
}

static LotDetailResponse ToLotDetailResponse(
    ILineSightRepository repository,
    Lot lot)
{
    var summary = ToLotResponse(repository, lot);
    var measurements = repository.GetMeasurements(
        new MeasurementQuery(LotId: lot.Id, Take: 20));
    var alerts = repository.GetAlerts(new AlertQuery(Take: 500))
        .Where(item => item.LotId == lot.Id)
        .Take(20)
        .ToArray();

    return new LotDetailResponse(
        summary.Id,
        summary.Code,
        summary.Product,
        summary.StartedAt,
        summary.CompletedAt,
        summary.Status,
        summary.MeasurementCount,
        summary.MissingCount,
        summary.AlertCount,
        summary.OpenAlertCount,
        summary.EquipmentCodes,
        summary.LatestMeasurementAt,
        measurements.Select(MeasurementResponse.FromDomain).ToArray(),
        alerts.Select(AlertResponse.FromDomain).ToArray());
}

static string ShiftName(DateTimeOffset? timestamp)
{
    if (timestamp is null)
    {
        return "early";
    }

    return timestamp.Value.ToUniversalTime().Hour switch
    {
        >= 6 and <= 13 => "early",
        >= 14 and <= 21 => "late",
        _ => "night"
    };
}

static string Csv(string value) =>
    value.Contains('"') || value.Contains(',') ||
    value.Contains('\n') || value.Contains('\r')
        ? $"\"{value.Replace("\"", "\"\"")}\""
        : value;

static IResult ValidationProblem(string field, string message)
{
    return Results.ValidationProblem(
        new Dictionary<string, string[]> { [field] = [message] },
        title: "Request is invalid",
        detail: "Correct the highlighted fields and try again.");
}

// Render (and similar hosts) provide PostgreSQL as a postgres:// URI, which
// Npgsql cannot parse directly. Convert it to key=value form; pass through
// anything that is already a key=value connection string.
static string? NormalizeConnectionString(string? value)
{
    if (string.IsNullOrWhiteSpace(value) ||
        !(value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
          value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)))
    {
        return value;
    }

    var uri = new Uri(value);
    var userInfo = uri.UserInfo.Split(':', 2);
    var username = Uri.UnescapeDataString(userInfo[0]);
    var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "";
    var database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
    var port = uri.Port > 0 ? uri.Port : 5432;
    return $"Host={uri.Host};Port={port};Database={database};" +
           $"Username={username};Password={password};SSL Mode=Require;Trust Server Certificate=true";
}

public partial class Program
{
}
