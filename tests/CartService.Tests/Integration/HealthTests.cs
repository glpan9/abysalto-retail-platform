using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CartService.Tests.Integration;

// Group H: liveness vs readiness. /alive reflects only live-tagged checks; /health
// reflects all of them, so a failing dependency degrades readiness without failing
// liveness.
[Collection(CartApiCollection.Name)]
public sealed class HealthTests
{
    private readonly CartApiFixture _fixture;

    public HealthTests(CartApiFixture fixture) => _fixture = fixture;

    // H1: liveness is 200 while the process runs.
    [Fact]
    public async Task H1_alive_returns_200()
    {
        var response = await _fixture.Client.GetAsync("/alive");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // H2: readiness is 200 when the database is reachable.
    [Fact]
    public async Task H2_health_returns_200_when_database_reachable()
    {
        var response = await _fixture.Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // H3: a failing dependency makes readiness 503 but leaves liveness 200.
    [Fact]
    public async Task H3_health_returns_503_when_a_dependency_is_unhealthy()
    {
        await using var factory = new CartApiFactory(_fixture.ConnectionString, services =>
        {
            services.AddHealthChecks().AddCheck("stub-dependency", () => HealthCheckResult.Unhealthy());
        });
        using var client = factory.CreateClient();

        var health = await client.GetAsync("/health");
        var alive = await client.GetAsync("/alive");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
    }
}
