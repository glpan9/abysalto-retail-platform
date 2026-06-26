using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// "self" is tagged "live" so it counts toward liveness; dependency checks added later
// stay untagged, so they affect readiness (/health) only.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);

var app = builder.Build();

app.MapGet("/", () => "Cart service");

// /health = readiness (all checks); /alive = liveness (live-tagged only), so a
// dependency outage stops traffic without forcing pod restarts.
app.MapHealthChecks("/health");
app.MapHealthChecks("/alive", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live")
});

app.Run();

// Exposed for WebApplicationFactory integration tests.
public partial class Program { }
