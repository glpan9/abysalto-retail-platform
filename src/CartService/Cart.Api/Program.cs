using Cart.Api;
using Cart.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("CartDb")
    ?? throw new InvalidOperationException("Connection string 'CartDb' is not configured.");

builder.Services.AddCartInfrastructure(connectionString);
builder.Services.AddValidatorsFromAssemblyContaining<AddItemRequestValidator>();

// Messaging is wired only when a broker is configured (docker compose sets this).
// Without it, checkout still records the outbox row; only the relay stays idle.
var rabbitHost = builder.Configuration["RabbitMq:Host"];
if (!string.IsNullOrWhiteSpace(rabbitHost))
{
    builder.Services.AddCartMessaging(rabbitHost);
}

// "self" is tagged "live" so it counts toward liveness; untagged checks affect
// readiness (/health) only.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);

var app = builder.Build();

// Apply migrations on startup so a fresh `docker compose up` and the integration
// tests' throwaway Postgres both come up with the schema already in place.
app.Services.ApplyCartMigrations();

// /health = readiness (all checks); /alive = liveness (live-tagged only), so a
// dependency outage stops traffic without forcing pod restarts.
app.MapHealthChecks("/health");
app.MapHealthChecks("/alive", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live")
});

app.MapCartEndpoints();

app.Run();

// Exposed for WebApplicationFactory integration tests.
public partial class Program { }
