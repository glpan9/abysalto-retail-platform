using Cart.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace CartService.Tests.Integration;

// Shared once per test collection: starts a real Postgres in a container, boots
// the API against it (which applies the migrations on startup), and hands tests
// an HttpClient plus a way to arrange state directly through the DbContext.
public sealed class CartApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .Build();

    private CartApiFactory _factory = default!;

    public HttpClient Client { get; private set; } = default!;

    public string ConnectionString => _postgres.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new CartApiFactory(_postgres.GetConnectionString());
        Client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _postgres.DisposeAsync();
    }

    // Arrange-only helper: run work against the same database the API uses, for
    // seeding rows a test needs before it exercises an endpoint.
    public async Task ExecuteDbContextAsync(Func<CartDbContext, Task> action)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CartDbContext>();
        await action(db);
    }
}

[CollectionDefinition(Name)]
public sealed class CartApiCollection : ICollectionFixture<CartApiFixture>
{
    public const string Name = "cart-api";
}
