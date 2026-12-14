using Testcontainers.PostgreSql;
using Xunit;

namespace LineSight.Api.Tests.Integration;

public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("linesight_test")
        .WithUsername("linesight_test")
        .WithPassword("linesight-test-only")
        .WithLabel("com.linesight.data-mode", "synthetic")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync() => await _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();
}
