# PostgreSQL integration tests

These tests are a scaffold for the EF Core/Npgsql persistence milestone. They
are **not** part of the default test build yet, and no passing result is claimed
for them.

## Why the code is conditionally compiled

The API test project does not yet reference Testcontainers or Npgsql, and this
infrastructure task was not allowed to edit the `.csproj`. Both `.cs` files are
therefore wrapped in:

```csharp
#if PROCESSLENS_INTEGRATION_TESTS
```

That keeps the existing unit/API suite compiling while preserving the intended
Testcontainers shape.

## Enablement checklist

When persistence is implemented, update `tests/api/ProcessLens.Api.Tests.csproj`
to add compatible package references, for example:

- `Testcontainers.PostgreSql`
- `Npgsql` (or the EF Core Npgsql provider, which brings it transitively)
- `Microsoft.EntityFrameworkCore` if the migration test constructs the context directly

Then define `PROCESSLENS_INTEGRATION_TESTS` for the integration run. One
possible command, after the package references exist, is:

```bash
dotnet test tests/api/ProcessLens.Api.Tests.csproj \
  -p:DefineConstants=PROCESSLENS_INTEGRATION_TESTS \
  --filter "Category=Integration"
```

The exact MSBuild property may need adjustment so existing constants are not
overwritten; setting the constant in the project file for a dedicated
integration configuration is cleaner.

## Docker requirement

Testcontainers needs a reachable Docker daemon. On a machine without Docker,
skip this category explicitly:

```bash
dotnet test tests/api/ProcessLens.Api.Tests.csproj \
  --filter "Category!=Integration"
```

The container uses only synthetic test data and a test-only password. The
migration test remains skipped until the real `DbContext`, migrations and
repository exist; replace its placeholder with schema and round-trip assertions
at that point.
