using Cart.Domain;
using Cart.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Cart.Api;

public static class CartEndpoints
{
    public static IEndpointRouteBuilder MapCartEndpoints(this IEndpointRouteBuilder app)
    {
        var carts = app.MapGroup("/carts");

        // Create a cart. Returns 201 with the new cart's location and body.
        carts.MapPost("/", async (CreateCartRequest request, CartDbContext db) =>
        {
            var cart = ShoppingCart.Create(request.CustomerId);

            db.Carts.Add(cart);
            await db.SaveChangesAsync();

            return Results.Created($"/carts/{cart.Id}", CartResponse.From(cart));
        });

        // Read a cart back. 404 when it does not exist. Owned items load with the
        // cart, so no explicit include is needed.
        carts.MapGet("/{id:guid}", async (Guid id, CartDbContext db) =>
        {
            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);

            return cart is null
                ? Results.NotFound()
                : Results.Ok(CartResponse.From(cart));
        });

        // Add a product to a cart, merging on an existing product. 404 if the cart
        // does not exist; 400 if the body is invalid (rejected by the filter
        // before the cart is loaded).
        carts.MapPost("/{id:guid}/items", async (Guid id, AddItemRequest request, CartDbContext db) =>
        {
            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);
            if (cart is null)
            {
                return Results.NotFound();
            }

            cart.AddItem(request.ProductId, request.Quantity, request.UnitPrice);
            await db.SaveChangesAsync();

            return Results.Ok(CartResponse.From(cart));
        })
        .AddEndpointFilter<ValidationFilter<AddItemRequest>>();

        return app;
    }
}
