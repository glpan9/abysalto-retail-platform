using System.Net;
using System.Net.Http.Json;

namespace CartService.Tests.Integration;

// Group E: the Idempotency-Key header on the add endpoint.
[Collection(CartApiCollection.Name)]
public sealed class IdempotencyTests
{
    private readonly CartApiFixture _fixture;

    public IdempotencyTests(CartApiFixture fixture) => _fixture = fixture;

    private HttpClient Client => _fixture.Client;

    // E1: same key, same body, applied once; the second response is the cached first.
    [Fact]
    public async Task E1_same_key_same_body_applied_once()
    {
        var cartId = await Client.CreateCartAsync();
        var key = Guid.NewGuid().ToString();

        var first = await AddWithKey(cartId, "P1", 2, 500, key);
        var second = await AddWithKey(cartId, "P1", 2, 500, key);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var firstCart = await first.Content.ReadFromJsonAsync<CartDto>();
        var secondCart = await second.Content.ReadFromJsonAsync<CartDto>();
        Assert.Equal(firstCart!.Version, secondCart!.Version);

        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1, cart.Version);
    }

    // E2: same key, different body, rejected with 409; cart unchanged.
    [Fact]
    public async Task E2_same_key_different_body_conflicts()
    {
        var cartId = await Client.CreateCartAsync();
        var key = Guid.NewGuid().ToString();
        await AddWithKey(cartId, "P1", 2, 500, key);

        var conflict = await AddWithKey(cartId, "P1", 3, 500, key);

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1, cart.Version);
    }

    // E3: different keys apply independently; the key, not the payload, is the boundary.
    [Fact]
    public async Task E3_different_keys_apply_independently()
    {
        var cartId = await Client.CreateCartAsync();

        await AddWithKey(cartId, "P1", 2, 500, Guid.NewGuid().ToString());
        await AddWithKey(cartId, "P1", 2, 500, Guid.NewGuid().ToString());

        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(4, line.Quantity);
        Assert.Equal(2, cart.Version);
    }

    // E4: a request with no key is processed normally.
    [Fact]
    public async Task E4_no_key_is_processed_normally()
    {
        var cartId = await Client.CreateCartAsync();

        var response = await AddWithKey(cartId, "P1", 2, 500, key: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1, cart.Version);
    }

    // E5: two concurrent adds with the same key and body -> the item is applied once
    // and both callers get 200 (the unique-key race is caught and replayed, not a 500).
    [Fact]
    public async Task E5_concurrent_same_key_same_body_applied_once()
    {
        var cartId = await Client.CreateCartAsync();
        var key = Guid.NewGuid().ToString();

        var first = AddWithKey(cartId, "P1", 2, 500, key);
        var second = AddWithKey(cartId, "P1", 2, 500, key);
        var responses = await Task.WhenAll(first, second);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1, cart.Version);
    }

    private async Task<HttpResponseMessage> AddWithKey(
        Guid cartId, string productId, int quantity, int unitPrice, string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/carts/{cartId}/items")
        {
            Content = JsonContent.Create(new { productId, quantity, unitPrice })
        };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await Client.SendAsync(request);
    }
}
