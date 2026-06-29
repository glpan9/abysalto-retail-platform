namespace Cart.Domain;

// A single line in a cart: a product, a positive quantity, and the unit price
// captured when the line was added. UnitPrice is a display snapshot in minor
// units (e.g. cents); the authoritative price is re-validated at checkout.
// A line has no identity outside its cart and is only created through it.
public sealed class CartItem
{
    public string ProductId { get; private set; }
    public int Quantity { get; private set; }
    public int UnitPrice { get; private set; }

    // Computed, never stored. Kept as long so a large quantity * price cannot
    // overflow a 32-bit int.
    public long LineTotal => (long)Quantity * UnitPrice;

    // EF materialisation only.
    private CartItem()
    {
        ProductId = string.Empty;
    }

    internal CartItem(string productId, int quantity, int unitPrice)
    {
        if (string.IsNullOrWhiteSpace(productId))
            throw new ArgumentException("productId is required.", nameof(productId));
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "quantity must be a positive integer.");
        if (unitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "unitPrice must not be negative.");

        ProductId = productId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    // Merge helper for the add path: a line's quantity only grows here. Lowering a
    // quantity is a separate operation (updating the line) and taking the line out
    // entirely goes through the remove path.
    internal void IncreaseQuantity(int by)
    {
        if (by <= 0)
            throw new ArgumentOutOfRangeException(nameof(by), "increase must be positive.");

        Quantity += by;
    }

    internal void UpdateUnitPrice(int unitPrice)
    {
        if (unitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "unitPrice must not be negative.");

        UnitPrice = unitPrice;
    }

    internal void SetQuantity(int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "quantity must be a positive integer.");

        Quantity = quantity;
    }
}
