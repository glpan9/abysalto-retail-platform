namespace Cart.Domain;

// The cart aggregate root: it owns its line items and is the only place cart
// state changes, so the invariants live in one place. Version is the
// optimistic-concurrency token, starting at 0 and incrementing by one on every
// successful state change.
public sealed class ShoppingCart
{
    private readonly List<CartItem> _items = new();

    public Guid Id { get; private set; }
    public string CustomerId { get; private set; }
    public int Version { get; private set; }
    public CartStatus Status { get; private set; }

    public IReadOnlyList<CartItem> Items => _items;

    // Sum of the line totals, in minor units. Computed, never stored.
    public long Subtotal => _items.Sum(item => item.LineTotal);

    // EF materialisation only.
    private ShoppingCart()
    {
        CustomerId = string.Empty;
    }

    public static ShoppingCart Create(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
            throw new ArgumentException("customerId is required.", nameof(customerId));

        return new ShoppingCart
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            Version = 0,
            Status = CartStatus.Active
        };
    }

    // Adds a product to the cart. If the product is already present its quantity is
    // merged into the existing line, which takes the latest unit price (the price
    // the caller just saw), so the line never shows a stale price after a re-add.
    // Otherwise a new line is created. Either way the version advances.
    public void AddItem(string productId, int quantity, int unitPrice)
    {
        var existing = _items.FirstOrDefault(item => item.ProductId == productId);
        if (existing is not null)
        {
            existing.IncreaseQuantity(quantity);
            existing.UpdateUnitPrice(unitPrice);
        }
        else
        {
            _items.Add(new CartItem(productId, quantity, unitPrice));
        }

        Version++;
    }
}
