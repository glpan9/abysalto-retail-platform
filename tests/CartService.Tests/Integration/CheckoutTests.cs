using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cart.Api;
using Cart.Domain;
using Microsoft.EntityFrameworkCore;

namespace CartService.Tests.Integration;

// Group G: checkout and the transactional outbox. The checkout transition, the cart
// lock, and the CartCheckedOut row are written in one transaction, so the event and
// the state change commit together or not at all.
[Collection(CartApiCollection.Name)]
public sealed class CheckoutTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly CartApiFixture _fixture;

    public CheckoutTests(CartApiFixture fixture) => _fixture = fixture;

    private HttpClient Client => _fixture.Client;

    // G1: checkout a non-empty cart -> 200, cart locked, exactly one CartCheckedOut
    // event in the outbox with the cart, customer, lines, MessageId and CorrelationId.
    [Fact]
    public async Task G1_checkout_records_one_event_and_locks_the_cart()
    {
        var cartId = await Client.CreateCartAsync("cust-G1");
        await Client.AddItemAsync(cartId, "P1", 2, 500);
        await Client.AddItemAsync(cartId, "P2", 1, 300);

        var response = await Client.PostAsync($"/carts/{cartId}/checkout", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await _fixture.ExecuteDbContextAsync(async db =>
        {
            var cart = await db.Carts.FirstAsync(c => c.Id == cartId);
            Assert.Equal(CartStatus.CheckedOut, cart.Status);

            var message = Assert.Single(
                await db.OutboxMessages.Where(m => m.CorrelationId == cartId).ToListAsync());
            Assert.Equal(nameof(CartCheckedOut), message.Type);

            var evt = JsonSerializer.Deserialize<CartCheckedOut>(message.Payload, JsonOptions);
            Assert.NotNull(evt);
            Assert.Equal(cartId, evt!.CartId);
            Assert.Equal("cust-G1", evt.CustomerId);
            Assert.Equal(message.MessageId, evt.MessageId);
            Assert.Equal(cartId, evt.CorrelationId);
            Assert.Equal(2, evt.Lines.Count);
        });
    }

    // G2: checkout an empty cart -> 400, no event recorded.
    [Fact]
    public async Task G2_checkout_empty_cart_is_rejected_with_no_event()
    {
        var cartId = await Client.CreateCartAsync();

        var response = await Client.PostAsync($"/carts/{cartId}/checkout", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await _fixture.ExecuteDbContextAsync(async db =>
        {
            var cart = await db.Carts.FirstAsync(c => c.Id == cartId);
            Assert.Equal(CartStatus.Active, cart.Status);
            Assert.Empty(await db.OutboxMessages.Where(m => m.CorrelationId == cartId).ToListAsync());
        });
    }

    // G3: mutating a checked-out cart -> 409 (the cart is locked).
    [Fact]
    public async Task G3_mutating_after_checkout_is_rejected()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 1, 100);
        await Client.PostAsync($"/carts/{cartId}/checkout", null);

        var add = await Client.PostAsJsonAsync($"/carts/{cartId}/items", new { productId = "P2", quantity = 1, unitPrice = 50 });
        var update = await Client.PutAsJsonAsync($"/carts/{cartId}/items/P1", new { quantity = 5, version = 2 });
        var remove = await Client.DeleteAsync($"/carts/{cartId}/items/P1");
        var clear = await Client.DeleteAsync($"/carts/{cartId}/items");

        Assert.Equal(HttpStatusCode.Conflict, add.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, remove.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, clear.StatusCode);
    }

    // G4: the event and the state change commit together. After checkout the cart is
    // locked AND exactly one outbox row exists; a rejected checkout leaves neither (G2).
    [Fact]
    public async Task G4_event_and_state_change_commit_together()
    {
        var cartId = await Client.CreateCartAsync();
        await Client.AddItemAsync(cartId, "P1", 1, 100);

        await Client.PostAsync($"/carts/{cartId}/checkout", null);

        await _fixture.ExecuteDbContextAsync(async db =>
        {
            var cart = await db.Carts.FirstAsync(c => c.Id == cartId);
            var messages = await db.OutboxMessages.Where(m => m.CorrelationId == cartId).ToListAsync();

            Assert.Equal(CartStatus.CheckedOut, cart.Status);
            Assert.Single(messages);
        });
    }
}
