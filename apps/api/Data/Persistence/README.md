# ProcessLens PostgreSQL persistence

This folder contains the EF Core persistence layer. It is not wired into
`Program.cs` yet; the main integration step owns package references, DI,
configuration and migrations.

## Files

- `PersistenceEntities.cs` — EF entities, domain mapping and persistence-only
  idempotency keys.
- `ProcessLensDbContext.cs` — PostgreSQL model, relationships, constraints
  and indexes.
- `EfProcessLensRepository.cs` — synchronous implementation of the existing
  `IProcessLensRepository` contract.
- `ProcessLensSeedInitializer.cs` — deterministic synthetic seed inserted
  only when every ProcessLens table is empty.

## Packages to add to the API project

Use versions aligned with .NET 8:

```xml
<PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="8.0.*" />
<PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="8.0.*" />
```

`Microsoft.EntityFrameworkCore.Design` is needed for migrations. The Npgsql
provider brings in EF Core relational dependencies.

## Integration sketch

Add a connection string such as:

```json
{
  "ConnectionStrings": {
    "ProcessLens": "Host=localhost;Port=5432;Database=processlens;Username=processlens;Password=processlens-local-only"
  }
}
```

Register the context and repository as scoped:

```csharp
builder.Services.AddDbContext<ProcessLensDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("ProcessLens")));
builder.Services.AddScoped<IProcessLensRepository, EfProcessLensRepository>();
```

Important: `SimulationService` must also become scoped or transient. Leaving
it as a singleton while it depends on a scoped repository/DbContext creates a
captive dependency.

After building the app, apply migrations and seed during startup or in a
separate initialization command:

```csharp
using var scope = app.Services.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<ProcessLensDbContext>();
await db.Database.MigrateAsync();
await ProcessLensSeedInitializer.InitializeAsync(db);
```

## Migrations

From the repository root, after adding the packages:

```bash
dotnet tool install --global dotnet-ef --version 8.0.*
dotnet ef migrations add InitialProcessLens \
  --project apps/api/ProcessLens.Api.csproj \
  --startup-project apps/api/ProcessLens.Api.csproj \
  --output-dir Data/Persistence/Migrations
dotnet ef database update \
  --project apps/api/ProcessLens.Api.csproj \
  --startup-project apps/api/ProcessLens.Api.csproj
```

## Idempotency behaviour

- Measurements have a unique persistence-only `idempotency_key` derived from
  source, sensor, timestamp and lot. Re-ingesting the same natural reading is
  skipped; alerts are remapped to the already persisted measurement.
- Alerts have a unique natural-key hash and duplicates are skipped.
- Simulation runs have a unique hash of scenario, seed, start time, requested
  points and sensor IDs. An exact rerun does not create another run row,
  although its audit event is retained.
- `AddSimulationResult` wraps the batch in one database transaction.

## Assumptions and risks

- Domain IDs are application-generated GUIDs (`ValueGeneratedNever`).
- Enum values are stored as readable strings, which makes database inspection
  and check constraints straightforward.
- The repository contract is synchronous, so EF calls are synchronous. A
  later async repository contract would be preferable for production load.
- Seed timestamps use the current UTC minute by default. Tests can pass a
  fixed `seedTime` for fully deterministic rows.
- The initializer intentionally does not repair or top up a partially
  populated database.
