using System.Text.Json;
using Cart.Domain;
using Cart.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Cart.Api;

public static class CartEndpoints
{
    // Web defaults (camelCase) so a cached idempotent response matches the live one.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
        // does not exist; 400 if the body is invalid (rejected by the filter before
        // the cart is loaded). An optional Idempotency-Key makes a retry safe: the
        // same key with the same body replays the first response, and the same key
        // with a different body is a 409.
        carts.MapPost("/{id:guid}/items", async (
            Guid id,
            AddItemRequest request,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            CartDbContext db) =>
        {
            var hasKey = !string.IsNullOrWhiteSpace(idempotencyKey);
            if (hasKey && idempotencyKey!.Length > 255)
            {
                return Results.BadRequest("Idempotency-Key exceeds the maximum length of 255 characters.");
            }

            var requestHash = hasKey ? IdempotencyHash.Compute(id, request) : null;

            // Replay or reject a repeated key before touching the cart.
            if (hasKey)
            {
                var prior = await db.IdempotencyRecords.FindAsync(idempotencyKey);
                if (prior is not null)
                {
                    return prior.RequestHash == requestHash
                        ? Results.Text(prior.ResponseBody, "application/json", null, prior.ResponseStatusCode)
                        : Results.Conflict();
                }
            }

            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);
            if (cart is null)
            {
                return Results.NotFound();
            }

            if (cart.Status == CartStatus.CheckedOut)
            {
                return Results.Conflict();
            }

            cart.AddItem(request.ProductId, request.Quantity, request.UnitPrice);

            if (hasKey)
            {
                // Persist the key and the response to replay in the same transaction
                // as the cart change, so a retry can never apply the change twice.
                var body = JsonSerializer.Serialize(CartResponse.From(cart), JsonOptions);
                db.IdempotencyRecords.Add(
                    new IdempotencyRecord(idempotencyKey!, requestHash!, StatusCodes.Status200OK, body));
            }

            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (hasKey && PostgresErrors.IsUniqueViolation(ex))
            {
                // A concurrent request with the same key committed first; replay it.
                db.ChangeTracker.Clear();
                var prior = await db.IdempotencyRecords.FindAsync(idempotencyKey);
                return prior is not null && prior.RequestHash == requestHash
                    ? Results.Text(prior.ResponseBody, "application/json", null, prior.ResponseStatusCode)
                    : Results.Conflict();
            }

            return Results.Ok(CartResponse.From(cart));
        })
        .AddEndpointFilter<ValidationFilter<AddItemRequest>>();

        // Update a line's quantity. 404 if the cart or the line is missing; 400 if
        // the body is invalid; 409 if the client's base version is stale.
        carts.MapPut("/{id:guid}/items/{productId}", async (Guid id, string productId, UpdateItemRequest request, CartDbContext db) =>
        {
            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);
            if (cart is null)
            {
                return Results.NotFound();
            }

            if (cart.Status == CartStatus.CheckedOut)
            {
                return Results.Conflict();
            }

            if (!cart.UpdateItemQuantity(productId, request.Quantity))
            {
                return Results.NotFound();
            }

            // Enforce optimistic concurrency against the version the client last saw.
            // The guarded carts UPDATE and the cart_items change share one implicit
            // transaction, so a conflict rolls both back and the cart is left unchanged.
            db.Entry(cart).Property(c => c.Version).OriginalValue = request.Version;

            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict();
            }

            return Results.Ok(CartResponse.From(cart));
        })
        .AddEndpointFilter<ValidationFilter<UpdateItemRequest>>();

        // Remove a single line. 404 if the cart or the line is missing.
        carts.MapDelete("/{id:guid}/items/{productId}", async (Guid id, string productId, CartDbContext db) =>
        {
            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);
            if (cart is null)
            {
                return Results.NotFound();
            }

            if (cart.Status == CartStatus.CheckedOut)
            {
                return Results.Conflict();
            }

            if (!cart.RemoveItem(productId))
            {
                return Results.NotFound();
            }

            await db.SaveChangesAsync();
            return Results.Ok(CartResponse.From(cart));
        });

        // Clear all lines. 404 if the cart is missing.
        carts.MapDelete("/{id:guid}/items", async (Guid id, CartDbContext db) =>
        {
            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);
            if (cart is null)
            {
                return Results.NotFound();
            }

            if (cart.Status == CartStatus.CheckedOut)
            {
                return Results.Conflict();
            }

            cart.Clear();
            await db.SaveChangesAsync();
            return Results.Ok(CartResponse.From(cart));
        });

        // Check out a cart: lock it and record a CartCheckedOut event in the outbox,
        // in the same transaction as the state change. 404 if the cart is missing,
        // 409 if it is already checked out, 400 if it is empty.
        carts.MapPost("/{id:guid}/checkout", async (Guid id, CartDbContext db) =>
        {
            var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == id);
            if (cart is null)
            {
                return Results.NotFound();
            }

            if (cart.Status == CartStatus.CheckedOut)
            {
                return Results.Conflict();
            }

            if (cart.Items.Count == 0)
            {
                return Results.BadRequest("Cannot check out an empty cart.");
            }

            cart.Checkout();

            var checkedOut = new CartCheckedOut(
                MessageId: Guid.NewGuid(),
                CorrelationId: cart.Id,
                CartId: cart.Id,
                CustomerId: cart.CustomerId,
                Lines: cart.Items.Select(i => new CheckedOutLine(i.ProductId, i.Quantity, i.UnitPrice)).ToList());

            var payload = JsonSerializer.Serialize(checkedOut, JsonOptions);
            db.OutboxMessages.Add(new OutboxMessage(
                checkedOut.MessageId, checkedOut.CorrelationId, nameof(CartCheckedOut), payload));

            await db.SaveChangesAsync();

            return Results.Ok(CartResponse.From(cart));
        });

        return app;
    }
}
