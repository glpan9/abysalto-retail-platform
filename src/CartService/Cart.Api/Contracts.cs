using Cart.Domain;

namespace Cart.Api;

// Request to open a new cart. CustomerId is taken from the request body.
public sealed record CreateCartRequest(string CustomerId);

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
