using Cart.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace Cart.Api;

// Turns a write that lost an optimistic-concurrency race into a 409, uniformly across
// every mutation path. A stale version makes the guarded UPDATE match zero rows
// (DbUpdateConcurrencyException); two first-time inserts of the same line race on its
// unique key (SQLSTATE 23505). Either way the loser's transaction has already rolled
// back, so the conflict is the only thing left to report.
public sealed class ConcurrencyExceptionHandler : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var isConflict = exception is DbUpdateConcurrencyException
            || (exception is DbUpdateException update && PostgresErrors.IsUniqueViolation(update));

        if (!isConflict)
        {
            return ValueTask.FromResult(false);
        }

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        return ValueTask.FromResult(true);
    }
}
