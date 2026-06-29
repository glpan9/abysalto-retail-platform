using System.Security.Cryptography;
using System.Text;

namespace Cart.Api;

internal static class IdempotencyHash
{
    // A stable fingerprint of an add request, so the same key replayed with the same
    // body is recognised and the same key with a different body is rejected.
    public static string Compute(Guid cartId, AddItemRequest request)
    {
        var canonical = $"{cartId}:{request.ProductId}:{request.Quantity}:{request.UnitPrice}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash);
    }
}
