using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cart.Infrastructure;

public static class PostgresErrors
{
    // True when a save failed on a unique-constraint violation (SQLSTATE 23505),
    // e.g. two requests racing to insert the same idempotency key.
    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: "23505" };
}
