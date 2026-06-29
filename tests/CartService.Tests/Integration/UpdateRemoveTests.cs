using System.Net;
using System.Net.Http.Json;

namespace CartService.Tests.Integration;

// Groups C and D: updating, removing, and clearing cart items.
[Collection(CartApiCollection.Name)]
public sealed class UpdateRemoveTests
{
    private readonly CartApiFixture _fixture;

    public UpdateRemoveTests(CartApiFixture fixture) => _fixture = fixture;

    private HttpClient Client => _fixture.Client;

    // C1: update an existing line with the current base version -> 200, new quantity, version + 1.
    [Fact]
    public async Task C1_update_existing_line()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 2, 500);

        var response = await Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 4, version = 1 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        var line = Assert.Single(cart!.Items);
        Assert.Equal(4, line.Quantity);
        Assert.Equal(2, cart.Version);
    }

    // C2: update to zero -> 400; removal is the remove endpoint's job. Cart unchanged.
    [Fact]
    public async Task C2_update_to_zero_is_rejected()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 2, 500);

        var response = await Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 0, version = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1, cart.Version);
    }

    // C3: update a line that is not in the cart -> 404.
    [Fact]
    public async Task C3_update_missing_line()
    {
        var cartId = await Client.CreateCartAsync();

        var response = await Client.PutAsJsonAsync($"/carts/{cartId}/items/P9", new { quantity = 4, version = 0 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // C4: a stale base version is rejected -> 409, cart unchanged.
    [Fact]
    public async Task C4_stale_version_is_rejected()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 2, 500);
        await Client.AddItemAsync(cartId, "P1", 1, 500);

        var response = await Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 9, version = 1 });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(2, cart.Version);
    }

    // D1: remove an existing line -> 200, line gone, version increments.
    [Fact]
    public async Task D1_remove_existing_line()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 2, 500);
        await Client.AddItemAsync(cartId, "P2", 1, 300);

        var response = await Client.DeleteAsync($"/carts/{cartId}/items/P1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        var line = Assert.Single(cart!.Items);
        Assert.Equal("P2", line.ProductId);
        Assert.Equal(3, cart.Version);
    }

    // D2: remove a line that is not in the cart -> 404.
    [Fact]
    public async Task D2_remove_missing_line()
    {
        var cartId = await Client.CreateCartAsync();

        var response = await Client.DeleteAsync($"/carts/{cartId}/items/P9");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // D3: clear a non-empty cart -> 200, empty, version increments.
    [Fact]
    public async Task D3_clear_cart()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 2, 500);
        await Client.AddItemAsync(cartId, "P2", 1, 300);

        var response = await Client.DeleteAsync($"/carts/{cartId}/items");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        Assert.Empty(cart!.Items);
        Assert.Equal(3, cart.Version);
    }
}
