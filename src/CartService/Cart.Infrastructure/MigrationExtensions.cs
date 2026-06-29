using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Cart.Infrastructure;

public static class MigrationExtensions
{
    // Applies pending migrations on startup, retrying only transient connection
    // failures while the database is still coming up. A fresh container or a
    // `docker compose up` can refuse the first connections for a second or two;
    // a non-transient error (a real migration failure) surfaces immediately.
    public static void ApplyCartMigrations(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CartDbContext>();

        const int maxAttempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                db.Database.Migrate();
                return;
            }
            catch (NpgsqlException ex) when (ex.IsTransient && attempt < maxAttempts)
            {
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }
        }
    }
}
