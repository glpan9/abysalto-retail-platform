namespace Cart.Api;

// The integration event published when a cart is checked out. MessageId is the
// dedup key the consumer keys on; CorrelationId ties the event back to the cart.
public sealed record CartCheckedOut(
    Guid MessageId,
    Guid CorrelationId,
    Guid CartId,
    string CustomerId,
    IReadOnlyList<CheckedOutLine> Lines);

public sealed record CheckedOutLine(string ProductId, int Quantity, int UnitPrice);
