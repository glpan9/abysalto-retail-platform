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

    // Sets the quantity of an existing line. Returns false if the product is not
    // in the cart, so the caller can answer 404. Quantity stays positive; taking a
    // line out entirely is the remove path's job.
    public bool UpdateItemQuantity(string productId, int quantity)
    {
        var line = _items.FirstOrDefault(item => item.ProductId == productId);
        if (line is null)
        {
            return false;
        }

        line.SetQuantity(quantity);
        Version++;
        return true;
    }

    // Removes a line. Returns false if the product is not in the cart.
    public bool RemoveItem(string productId)
    {
        var line = _items.FirstOrDefault(item => item.ProductId == productId);
        if (line is null)
        {
            return false;
        }

        _items.Remove(line);
        Version++;
        return true;
    }

    // Empties the cart. A no-op on an already-empty cart, so the version only moves
    // on a real change.
    public void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        _items.Clear();
        Version++;
    }

    // Marks the cart checked out and locks it against further changes. The endpoint
    // turns an empty cart and a re-checkout into 400/409 before reaching here; these
    // guards keep the invariant intact if the aggregate is used directly.
    public void Checkout()
    {
        if (Status == CartStatus.CheckedOut)
            throw new InvalidOperationException("cart is already checked out.");
        if (_items.Count == 0)
            throw new InvalidOperationException("cannot check out an empty cart.");

        Status = CartStatus.CheckedOut;
        Version++;
    }
}
