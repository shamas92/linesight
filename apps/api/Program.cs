using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ProcessLens.Api.Contracts;
using ProcessLens.Api.Data;
using Microsoft.EntityFrameworkCore;
using ProcessLens.Api.Data.Persistence;
using ProcessLens.Api.Domain;
using ProcessLens.Api.Ingestion;
using ProcessLens.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "ProcessLens API",
        Version = "v1",
        Description = "Synthetic equipment-data and statistical process control API. " +
                      "All seeded and simulated data is synthetic."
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

var processLensConnectionString =
    builder.Configuration.GetConnectionString("ProcessLens");
var usePostgreSql = !string.IsNullOrWhiteSpace(processLensConnectionString);

if (usePostgreSql)
{
    builder.Services.AddDbContext<ProcessLensDbContext>(options =>
        options.UseNpgsql(processLensConnectionString));
    builder.Services.AddScoped<IProcessLensRepository, EfProcessLensRepository>();
    builder.Services.AddScoped<IMeasurementIngestionStore, EfMeasurementIngestionStore>();
}
else
{
    builder.Services.AddSingleton<IProcessLensRepository, InMemoryProcessLensRepository>();
    builder.Services.AddSingleton<IMeasurementIngestionStore, InMemoryMeasurementIngestionStore>();
}

builder.Services.AddScoped<SimulationService>();
builder.Services.AddSingleton<MeasurementIngestionOptions>();
builder.Services.AddScoped<IMeasurementReferenceValidator,
    RepositoryMeasurementReferenceValidator>();
builder.Services.AddScoped<IMeasurementIngestionService, MeasurementIngestionService>();

var app = builder.Build();

if (usePostgreSql)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ProcessLensDbContext>();
    // Foundation deployment uses EnsureCreated until the first EF migration
    // is generated and reviewed. Replace with Database.MigrateAsync() then.
    await db.Database.EnsureCreatedAsync();
    await ProcessLensSeedInitializer.InitializeAsync(db);
}

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "ProcessLens API v1");
    options.RoutePrefix = "swagger";
});
app.UseCors("LocalFrontend");

app.MapGet("/health", () => Results.Ok(new HealthResponse(
        "Healthy",
        "ProcessLens.Api",
        "Synthetic",
        DateTimeOffset.UtcNow)))
    .WithName("GetHealth")
    .WithTags("System")
    .Produces<HealthResponse>(StatusCodes.Status200OK);

app.MapGet("/api/equipment", (IProcessLensRepository repository) =>
    {
        var equipment = repository.GetEquipment()
            .Select(item => ToEquipmentResponse(repository, item))
            .ToArray();
        return Results.Ok(equipment);
    })
    .WithName("GetEquipment")
    .WithTags("Equipment")
    .Produces<IReadOnlyList<EquipmentResponse>>(StatusCodes.Status200OK);

app.MapGet("/api/equipment/{id:guid}", (Guid id, IProcessLensRepository repository) =>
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
        IProcessLensRepository repository) =>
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
        IProcessLensRepository repository) =>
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


app.MapGet("/api/dashboard", (
        string? equipmentId,
        string? lotId,
        string? scenario,
        IProcessLensRepository repository) =>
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

        var allEquipment = repository.GetEquipment();
        var selectedEquipment = allEquipment
            .Where(item => string.IsNullOrWhiteSpace(equipmentId) ||
                           equipmentId == "all" ||
                           string.Equals(item.Code, equipmentId, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var lots = repository.GetLots().ToDictionary(item => item.Id, item => item.Code);
        var sensors = repository.GetSensors().ToDictionary(item => item.Id);
        var equipmentById = allEquipment.ToDictionary(item => item.Id);

        string LotCode(Guid? id) => id.HasValue && lots.TryGetValue(id.Value, out var code)
            ? code
            : "LOT-UNASSIGNED";

        var dashboardEquipment = selectedEquipment.Select(item =>
        {
            var latest = repository.GetMeasurements(
                new MeasurementQuery(EquipmentId: item.Id, Take: 1)).FirstOrDefault();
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
                $"SYN-{item.Code}-01",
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
                item.Id.ToString("N")[..8].ToUpperInvariant(),
                item.Severity.ToString().ToLowerInvariant(),
                equipmentById[item.EquipmentId].Code,
                LotCode(item.LotId),
                item.Rule,
                item.Message,
                item.CreatedAt.ToString("HH:mm 'UTC'"),
                item.AcknowledgedAt.HasValue))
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
                false));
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

        return Results.Ok(new DashboardResponse(
            DateTimeOffset.UtcNow,
            true,
            dashboardEquipment,
            dashboardMeasurements,
            dashboardAlerts,
            controlLimits));
    })
    .WithName("GetDashboard")
    .WithTags("Dashboard")
    .Produces<DashboardResponse>(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest);


app.MapPost("/api/measurements/batch", async (
        HttpRequest httpRequest,
        MeasurementBatchIngestionRequest request,
        IMeasurementIngestionService ingestion,
        IProcessLensRepository repository,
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
    IProcessLensRepository repository,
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

static IResult ValidationProblem(string field, string message)
{
    return Results.ValidationProblem(
        new Dictionary<string, string[]> { [field] = [message] },
        title: "Request is invalid",
        detail: "Correct the highlighted fields and try again.");
}

public partial class Program
{
}
