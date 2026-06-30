using Cart.Domain;
using Microsoft.EntityFrameworkCore;

namespace Cart.Infrastructure;

public sealed class CartDbContext : DbContext
{
    public CartDbContext(DbContextOptions<CartDbContext> options) : base(options)
    {
    }

    public DbSet<ShoppingCart> Carts => Set<ShoppingCart>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShoppingCart>(cart =>
        {
            cart.ToTable("carts");
            cart.HasKey(c => c.Id);

            cart.Property(c => c.CustomerId).IsRequired();

            // Version is the optimistic-concurrency token: EF includes it in the
            // update predicate, so a write against a stale version is rejected.
            cart.Property(c => c.Version).IsConcurrencyToken();

            cart.Property(c => c.Status).HasConversion<string>().IsRequired();

            // Computed, not persisted.
            cart.Ignore(c => c.Subtotal);

            // Items are owned: no identity outside the cart, loaded and saved
            // with it in one unit of work. The composite key (CartId, ProductId)
            // enforces one line per product at the database level.
            cart.OwnsMany(c => c.Items, item =>
            {
                item.ToTable("cart_items");
                item.WithOwner().HasForeignKey("CartId");
                item.HasKey("CartId", "ProductId");

                item.Property(i => i.ProductId).IsRequired();
                item.Property(i => i.Quantity);
                item.Property(i => i.UnitPrice);

                item.Ignore(i => i.LineTotal);
            });
        });

        modelBuilder.Entity<IdempotencyRecord>(record =>
        {
            record.ToTable("idempotency_keys");
            record.HasKey(r => r.Key);
            record.Property(r => r.Key).HasMaxLength(255);
            record.Property(r => r.RequestHash).IsRequired();
            record.Property(r => r.ResponseBody).IsRequired();
        });

        modelBuilder.Entity<OutboxMessage>(message =>
        {
            message.ToTable("outbox_messages");
            message.HasKey(m => m.MessageId);
            message.Property(m => m.Type).IsRequired();
            message.Property(m => m.Payload).IsRequired();
            // The relay scans for unprocessed rows.
            message.HasIndex(m => m.ProcessedAt);
        });
    }
}
