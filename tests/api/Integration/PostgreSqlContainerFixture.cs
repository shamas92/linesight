using Testcontainers.PostgreSql;
using Xunit;

namespace ProcessLens.Api.Tests.Integration;

public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("processlens_test")
        .WithUsername("processlens_test")
        .WithPassword("processlens-test-only")
        .WithLabel("com.processlens.data-mode", "synthetic")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync() => await _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();
}
