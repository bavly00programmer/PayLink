using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Infrastructure.Persistence;

namespace PayLink.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkHealth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", () => Results.Ok("healthy")).WithName("Health").AllowAnonymous();
        endpoints.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
        endpoints.MapHealthChecks("/health/ready").AllowAnonymous();
        return endpoints;
    }
}
