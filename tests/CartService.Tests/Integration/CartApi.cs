using System.Net.Http.Json;

namespace CartService.Tests.Integration;

// Small typed helpers over the cart endpoints, for arranging state in tests that
// exercise a later step. Tests that need malformed bodies post raw objects directly.
internal static class CartApi
{
    public static async Task<Guid> CreateCartAsync(this HttpClient client, string customerId = "cust")
    {
        var response = await client.PostAsJsonAsync("/carts", new { customerId });
        response.EnsureSuccessStatusCode();
        var cart = await response.Content.ReadFromJsonAsync<CartDto>();
        return cart!.Id;
    }

    public static async Task<HttpResponseMessage> AddItemAsync(
        this HttpClient client, Guid cartId, string productId, int quantity, int unitPrice)
    {
        var response = await client.PostAsJsonAsync($"/carts/{cartId}/items", new { productId, quantity, unitPrice });
        response.EnsureSuccessStatusCode();
        return response;
    }

    public static Task<CartDto?> GetCartAsync(this HttpClient client, Guid cartId) =>
        client.GetFromJsonAsync<CartDto>($"/carts/{cartId}");
}
