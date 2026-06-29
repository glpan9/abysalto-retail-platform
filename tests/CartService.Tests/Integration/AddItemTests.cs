using System.Net;
using System.Net.Http.Json;

namespace CartService.Tests.Integration;

// Group B: adding items to a cart.
[Collection(CartApiCollection.Name)]
public sealed class AddItemTests
{
    private readonly CartApiFixture _fixture;

    public AddItemTests(CartApiFixture fixture) => _fixture = fixture;

    // B1: add to an empty cart -> 200, one line, version 1.
    [Fact]
    public async Task B1_add_to_empty_cart()
    {
        var cartId = await CreateCartAsync();

        var response = await AddItemAsync(cartId, new { productId = "P1", quantity = 2, unitPrice = 500 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(cart);
        var line = Assert.Single(cart!.Items);
        Assert.Equal("P1", line.ProductId);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1, cart.Version);
        Assert.Equal(1000, cart.Subtotal);
    }

    // B2: add an existing product -> quantities merge into a single line.
    [Fact]
    public async Task B2_add_existing_product_merges()
    {
        var cartId = await CreateCartAsync();
        await AddItemAsync(cartId, new { productId = "P1", quantity = 2, unitPrice = 500 });

        var response = await AddItemAsync(cartId, new { productId = "P1", quantity = 3, unitPrice = 500 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        var line = Assert.Single(cart!.Items);
        Assert.Equal("P1", line.ProductId);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(2, cart.Version);
    }

    // B2 (price refresh): re-adding a product adopts the latest unit price, so the
    // line never shows a price the catalog has moved past.
    [Fact]
    public async Task B2_merge_adopts_latest_unit_price()
    {
        var cartId = await CreateCartAsync();
        await AddItemAsync(cartId, new { productId = "P1", quantity = 2, unitPrice = 200 });

        var response = await AddItemAsync(cartId, new { productId = "P1", quantity = 1, unitPrice = 300 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        var line = Assert.Single(cart!.Items);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(300, line.UnitPrice);
        Assert.Equal(900, cart.Subtotal);
    }

    // B3: non-positive quantity -> 400, cart unchanged.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task B3_reject_non_positive_quantity(int quantity)
    {
        var cartId = await CreateCartAsync();

        var response = await AddItemAsync(cartId, new { productId = "P1", quantity, unitPrice = 500 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertCartUnchanged(cartId);
    }

    // B4: malformed item (missing productId) -> 400, cart unchanged.
    [Fact]
    public async Task B4_reject_missing_product_id()
    {
        var cartId = await CreateCartAsync();

        var response = await AddItemAsync(cartId, new { quantity = 2, unitPrice = 500 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertCartUnchanged(cartId);
    }

    // B4: malformed item (missing quantity) -> 400, cart unchanged.
    [Fact]
    public async Task B4_reject_missing_quantity()
    {
        var cartId = await CreateCartAsync();

        var response = await AddItemAsync(cartId, new { productId = "P1", unitPrice = 500 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertCartUnchanged(cartId);
    }

    private async Task<Guid> CreateCartAsync(string customerId = "cust-B")
    {
        var response = await _fixture.Client.PostAsJsonAsync("/carts", new { customerId });
        response.EnsureSuccessStatusCode();
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        return cart!.Id;
    }

    private Task<HttpResponseMessage> AddItemAsync(Guid cartId, object body) =>
        _fixture.Client.PostAsJsonAsync($"/carts/{cartId}/items", body);

    private async Task AssertCartUnchanged(Guid cartId)
    {
        var cart = await _fixture.Client.GetFromJsonAsync<CartDto>($"/carts/{cartId}");
        Assert.NotNull(cart);
        Assert.Empty(cart!.Items);
        Assert.Equal(0, cart.Version);
    }
}
