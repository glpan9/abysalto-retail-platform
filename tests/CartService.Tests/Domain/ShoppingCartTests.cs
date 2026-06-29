using Cart.Domain;

namespace CartService.Tests.Domain;

// Pure domain checks: no database, no HTTP. These pin the invariants the
// aggregate must hold before any persistence is involved.
public sealed class ShoppingCartTests
{
    [Fact]
    public void New_cart_is_empty_active_and_at_version_zero()
    {
        var cart = ShoppingCart.Create("cust-1");

        Assert.NotEqual(Guid.Empty, cart.Id);
        Assert.Equal("cust-1", cart.CustomerId);
        Assert.Equal(0, cart.Version);
        Assert.Equal(CartStatus.Active, cart.Status);
        Assert.Empty(cart.Items);
        Assert.Equal(0, cart.Subtotal);
    }

    [Fact]
    public void Create_requires_a_customer()
    {
        Assert.Throws<ArgumentException>(() => ShoppingCart.Create("  "));
    }
}
