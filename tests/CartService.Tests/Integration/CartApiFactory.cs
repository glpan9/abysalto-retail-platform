using Cart.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CartService.Tests.Integration;

// Boots the real API host for end-to-end tests, with the cart database pointed
// at a throwaway Postgres the test owns. The DbContext registration is swapped
// directly rather than through configuration, so it reliably wins over the
// app's own connection string; everything else runs as in production, including
// the migrate-on-startup step.
public sealed class CartApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly Action<IServiceCollection>? _configureServices;

    public CartApiFactory(string connectionString, Action<IServiceCollection>? configureServices = null)
    {
        _connectionString = connectionString;
        _configureServices = configureServices;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<CartDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.AddDbContext<CartDbContext>(options => options.UseNpgsql(_connectionString));
            _configureServices?.Invoke(services);
        });
    }
}
