namespace Cart.Infrastructure;

// A completed idempotent request: the client's key, a fingerprint of the request,
// and the response to replay if the same key arrives again.
public sealed class IdempotencyRecord
{
    public string Key { get; private set; }
    public string RequestHash { get; private set; }
    public int ResponseStatusCode { get; private set; }
    public string ResponseBody { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // EF materialisation only.
    private IdempotencyRecord()
    {
        Key = string.Empty;
        RequestHash = string.Empty;
        ResponseBody = string.Empty;
    }

    public IdempotencyRecord(string key, string requestHash, int responseStatusCode, string responseBody)
    {
        Key = key;
        RequestHash = requestHash;
        ResponseStatusCode = responseStatusCode;
        ResponseBody = responseBody;
        CreatedAt = DateTimeOffset.UtcNow;
    }
}
