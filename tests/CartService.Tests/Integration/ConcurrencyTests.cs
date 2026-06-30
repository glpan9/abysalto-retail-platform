using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace CartService.Tests.Integration;

// Group F: the concurrency guarantees of the cart. The mechanism (the version
// token plus the 409 on a stale base version) is exercised here under real
// contention, not just a single stale request.
[Collection(CartApiCollection.Name)]
public sealed class ConcurrencyTests
{
    private readonly CartApiFixture _fixture;

    public ConcurrencyTests(CartApiFixture fixture) => _fixture = fixture;

    private HttpClient Client => _fixture.Client;

    // F1: two clients both holding the same base version update the same line at
    // once. Exactly one wins (200); the other is rejected (409). The cart advances
    // exactly once.
    [Fact]
    public async Task F1_concurrent_update_one_wins_one_conflicts()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 1, 100); // version 1

        var first = Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 5, version = 1 });
        var second = Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 9, version = 1 });
        var responses = await Task.WhenAll(first, second);

        var statuses = responses.Select(r => r.StatusCode).ToArray();
        Assert.Single(statuses, HttpStatusCode.OK);
        Assert.Single(statuses, HttpStatusCode.Conflict);

        var cart = await Client.GetCartAsync(cartId);
        Assert.Equal(2, cart!.Version);
        var line = Assert.Single(cart.Items);
        Assert.Contains(line.Quantity, new[] { 5, 9 });
    }

    // F2: across a sequence of successful mutations the version increases by exactly
    // one each time and never repeats.
    [Fact]
    public async Task F2_version_strictly_increases_by_one_per_mutation()
    {
        var cartId = await Client.CreateCartAsync();
        var versions = new List<int>
        {
            await VersionAfter(Client.AddItemAsync(cartId, "P1", 1, 100)),
            await VersionAfter(Client.AddItemAsync(cartId, "P2", 2, 50)),
            await VersionAfter(Client.AddItemAsync(cartId, "P1", 1, 100))
        };
        versions.Add(await VersionAfter(
            Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 5, version = versions[^1] })));
        versions.Add(await VersionAfter(Client.DeleteAsync($"/carts/{cartId}/items/P2")));
        // P1 is still in the cart, so the clear is a real change and bumps the version
        // (Clear is a no-op, with no bump, on an already-empty cart).
        versions.Add(await VersionAfter(Client.DeleteAsync($"/carts/{cartId}/items")));

        for (var i = 0; i < versions.Count; i++)
        {
            Assert.Equal(i + 1, versions[i]);
        }
    }

    // F3: two concurrent checkouts of the same cart -> exactly one 200 and one 409
    // (not a 500), and exactly one CartCheckedOut event is recorded.
    [Fact]
    public async Task F3_concurrent_checkout_one_wins_one_conflicts()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 1, 100);

        var first = Client.PostAsync($"/carts/{cartId}/checkout", null);
        var second = Client.PostAsync($"/carts/{cartId}/checkout", null);
        var responses = await Task.WhenAll(first, second);

        var statuses = responses.Select(r => r.StatusCode).ToArray();
        Assert.Single(statuses, HttpStatusCode.OK);
        Assert.Single(statuses, HttpStatusCode.Conflict);

        await _fixture.ExecuteDbContextAsync(async db =>
        {
            var events = await db.OutboxMessages.Where(m => m.CorrelationId == cartId).ToListAsync();
            Assert.Single(events);
        });
    }

    // F4: two concurrent keyless adds of the same product never surface a 500. Depending
    // on interleaving they either both merge or one loses with a 409; either way the cart
    // stays consistent, with the version and quantity matching the adds that applied.
    [Fact]
    public async Task F4_concurrent_keyless_add_never_500s_and_stays_consistent()
    {
        var cartId = await Client.CreateCartAsync();

        var first = Client.PostAsJsonAsync($"/carts/{cartId}/items", new { productId = "P1", quantity = 2, unitPrice = 100 });
        var second = Client.PostAsJsonAsync($"/carts/{cartId}/items", new { productId = "P1", quantity = 2, unitPrice = 100 });
        var responses = await Task.WhenAll(first, second);

        Assert.All(responses, r => Assert.True((int)r.StatusCode < 500, $"unexpected status {(int)r.StatusCode}"));
        var applied = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.InRange(applied, 1, 2);

        var cart = await Client.GetCartAsync(cartId);
        var line = Assert.Single(cart!.Items);
        Assert.Equal(applied, cart.Version);
        Assert.Equal(2 * applied, line.Quantity);
    }

    private static async Task<int> VersionAfter(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.EnsureSuccessStatusCode();
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        return cart!.Version;
    }
}
