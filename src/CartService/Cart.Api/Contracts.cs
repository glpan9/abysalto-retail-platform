using Cart.Domain;

namespace Cart.Api;

// Request to open a new cart. CustomerId is taken from the request body.
public sealed record CreateCartRequest(string CustomerId);

// Request to add a product to a cart. Quantity is in whole units; UnitPrice is in
// minor units (e.g. cents).
public sealed record AddItemRequest(string ProductId, int Quantity, int UnitPrice);

// Request to set a line's quantity. Version is the client's last-known cart version,
// used for optimistic concurrency.
public sealed record UpdateItemRequest(int Quantity, int Version);

public sealed record CartItemResponse(string ProductId, int Quantity, int UnitPrice, long LineTotal);

public sealed record CartResponse(
    Guid Id,
    string CustomerId,
    int Version,
    long Subtotal,
    IReadOnlyList<CartItemResponse> Items)
{
    public static CartResponse From(ShoppingCart cart) => new(
        cart.Id,
        cart.CustomerId,
        cart.Version,
        cart.Subtotal,
        cart.Items
            .Select(item => new CartItemResponse(item.ProductId, item.Quantity, item.UnitPrice, item.LineTotal))
            .ToList());
}
