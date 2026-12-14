using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LineSight.Api.Data.Persistence;

/// <summary>
/// Design-time factory so EF Core migrations can be generated and scripted
/// without running the API. The placeholder connection string is never used
/// to connect; set ConnectionStrings__LineSight to override it.
/// </summary>
public sealed class LineSightDbContextFactory
    : IDesignTimeDbContextFactory<LineSightDbContext>
{
    public LineSightDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__LineSight")
            ?? "Host=localhost;Port=5432;Database=linesight;Username=linesight;Password=linesight";

        var options = new DbContextOptionsBuilder<LineSightDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new LineSightDbContext(options);
    }
}
