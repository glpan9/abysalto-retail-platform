namespace Cart.Domain;

// Lifecycle state of a cart. Active carts accept mutations; a checked-out cart
// is locked.
public enum CartStatus
{
    Active = 0,
    CheckedOut = 1
}
