using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Cart.Infrastructure;

// Design-time only: `dotnet ef` uses this to build the model when generating
// migrations, so the tooling does not need to boot the API host. The connection
// string is not used by `migrations add`; it only has to be well formed.
public sealed class CartDbContextFactory : IDesignTimeDbContextFactory<CartDbContext>
{
    public CartDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CartDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=cartdb;Username=cart;Password=cart")
            .Options;

        return new CartDbContext(options);
    }
}
