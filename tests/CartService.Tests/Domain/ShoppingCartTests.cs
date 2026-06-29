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

    [Fact]
    public void AddItem_merges_same_product_sums_quantity_refreshes_price_and_bumps_version()
    {
        var cart = ShoppingCart.Create("cust-1");

        cart.AddItem("P1", 2, 200);
        cart.AddItem("P1", 3, 250);

        var line = Assert.Single(cart.Items);
        Assert.Equal("P1", line.ProductId);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(250, line.UnitPrice);
        Assert.Equal(1250, cart.Subtotal);
        Assert.Equal(2, cart.Version);
    }

    [Fact]
    public void AddItem_keeps_distinct_products_on_separate_lines()
    {
        var cart = ShoppingCart.Create("cust-1");

        cart.AddItem("P1", 1, 100);
        cart.AddItem("P2", 2, 50);

        Assert.Equal(2, cart.Items.Count);
        Assert.Equal(200, cart.Subtotal);
        Assert.Equal(2, cart.Version);
    }
}
