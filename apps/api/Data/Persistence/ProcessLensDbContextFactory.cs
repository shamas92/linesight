using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ProcessLens.Api.Data.Persistence;

/// <summary>
/// Design-time factory so EF Core migrations can be generated and scripted
/// without running the API. The placeholder connection string is never used
/// to connect; set ConnectionStrings__ProcessLens to override it.
/// </summary>
public sealed class ProcessLensDbContextFactory
    : IDesignTimeDbContextFactory<ProcessLensDbContext>
{
    public ProcessLensDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__ProcessLens")
            ?? "Host=localhost;Port=5432;Database=processlens;Username=processlens;Password=processlens";

        var options = new DbContextOptionsBuilder<ProcessLensDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new ProcessLensDbContext(options);
    }
}
