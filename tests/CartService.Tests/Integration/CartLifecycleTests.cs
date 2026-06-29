using System.Net;
using System.Net.Http.Json;
using Cart.Domain;

namespace CartService.Tests.Integration;

// Cart lifecycle: create a cart and read it back.
[Collection(CartApiCollection.Name)]
public sealed class CartLifecycleTests
{
    private readonly CartApiFixture _fixture;

    public CartLifecycleTests(CartApiFixture fixture) => _fixture = fixture;

    // A1: create a cart -> 201, new id, empty items, version 0.
    [Fact]
    public async Task A1_create_cart_returns_201_with_empty_cart_at_version_zero()
    {
        var response = await _fixture.Client.PostAsJsonAsync("/carts", new { customerId = "cust-A1" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(cart);
        Assert.NotEqual(Guid.Empty, cart!.Id);
        Assert.Equal("cust-A1", cart.CustomerId);
        Assert.Empty(cart.Items);
        Assert.Equal(0, cart.Version);
        Assert.Equal(0, cart.Subtotal);
        Assert.Equal($"/carts/{cart.Id}", response.Headers.Location?.OriginalString);
    }

    // Create then read back through the endpoints: both must hit the same store.
    [Fact]
    public async Task Create_then_get_returns_the_same_cart()
    {
        var created = await _fixture.Client.PostAsJsonAsync("/carts", new { customerId = "cust-rt" });
        created.EnsureSuccessStatusCode();
        var createdCart = await created.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(createdCart);

        var fetched = await _fixture.Client.GetAsync($"/carts/{createdCart!.Id}");

        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        var fetchedCart = await fetched.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(fetchedCart);
        Assert.Equal(createdCart.Id, fetchedCart!.Id);
        Assert.Equal("cust-rt", fetchedCart.CustomerId);
        Assert.Empty(fetchedCart.Items);
        Assert.Equal(0, fetchedCart.Version);
    }

    // A2: get a cart id that does not exist -> 404.
    [Fact]
    public async Task A2_get_missing_cart_returns_404()
    {
        var response = await _fixture.Client.GetAsync($"/carts/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // A3: get a cart with two lines -> 200, both lines, current version, subtotal.
    [Fact]
    public async Task A3_get_existing_cart_returns_200_with_lines_and_subtotal()
    {
        var cartId = Guid.Empty;
        await _fixture.ExecuteDbContextAsync(async db =>
        {
            var cart = ShoppingCart.Create("cust-A3");
            cart.AddItem("P1", 2, 500);
            cart.AddItem("P2", 1, 300);
            db.Carts.Add(cart);
            await db.SaveChangesAsync();
            cartId = cart.Id;
        });

        var response = await _fixture.Client.GetAsync($"/carts/{cartId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(cart);
        Assert.Equal(2, cart!.Items.Count);
        Assert.Equal(2, cart.Version);
        Assert.Equal((2 * 500) + (1 * 300), cart.Subtotal);
        Assert.Contains(cart.Items, i => i.ProductId == "P1" && i.Quantity == 2 && i.UnitPrice == 500);
        Assert.Contains(cart.Items, i => i.ProductId == "P2" && i.Quantity == 1 && i.UnitPrice == 300);
    }

    private sealed record CartDto(Guid Id, string CustomerId, int Version, long Subtotal, List<CartItemDto> Items);

    private sealed record CartItemDto(string ProductId, int Quantity, int UnitPrice, long LineTotal);
}
