using FluentValidation;

namespace Cart.Api;

public sealed class AddItemRequestValidator : AbstractValidator<AddItemRequest>
{
    public AddItemRequestValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0);

        // Zero is allowed (free items, promos); negative is not. Discounts are a
        // cart/pricing-level concern, not negative-priced product lines, so relax
        // this only if discount lines are ever modelled in the cart.
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
    }
}

public sealed class UpdateItemRequestValidator : AbstractValidator<UpdateItemRequest>
{
    public UpdateItemRequestValidator()
    {
        // Quantity zero is a remove, not an update, so it is rejected here.
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.Version).GreaterThanOrEqualTo(0);
    }
}

// Runs the registered validator for the endpoint's body argument and turns a
// failure into a 400 with the standard validation-problem payload, before the
// handler (and the database) are touched.
public sealed class ValidationFilter<T> : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var validator = context.HttpContext.RequestServices.GetService<IValidator<T>>();
        var argument = context.Arguments.OfType<T>().FirstOrDefault();

        if (validator is not null && argument is not null)
        {
            var result = await validator.ValidateAsync(argument);
            if (!result.IsValid)
            {
                return Results.ValidationProblem(result.ToDictionary());
            }
        }

        return await next(context);
    }
}
