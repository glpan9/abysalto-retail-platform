using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cart.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    // Single entry point for the persistence wiring, so the API host stays
    // unaware of the provider.
    public static IServiceCollection AddCartInfrastructure(
        this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CartDbContext>(options => options.UseNpgsql(connectionString));
        return services;
    }
}
