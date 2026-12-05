using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Platform.Host;

internal sealed record Session(string Account, bool IsOperator, DateTimeOffset Expires);

internal sealed class Tokens(byte[] operatorDigest, TimeProvider time)
{
    public const string ApiKeyConfig = "Platform:ApiKey";
    public const string CookieName = "plat_session";
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

    readonly ConcurrentDictionary<string, Session> sessions = new(StringComparer.Ordinal);

    public bool IsOperatorKey(string? candidate) =>
        !string.IsNullOrEmpty(candidate) && CryptographicOperations.FixedTimeEquals(Digest(candidate), operatorDigest);

    public string Start(string account, bool isOperator)
    {
        var token = NewToken();
        var now = time.GetUtcNow();
        sessions[DigestHex(token)] = new Session(account, isOperator, now + SessionLifetime);
        Sweep(now);
        return token;
    }

    public Session? Find(string token) =>
        sessions.TryGetValue(DigestHex(token), out var session) && session.Expires > time.GetUtcNow() ? session : null;

    public void End(string? token)
    {
        if (!string.IsNullOrEmpty(token))
        {
            sessions.TryRemove(DigestHex(token), out _);
        }
    }

    void Sweep(DateTimeOffset now)
    {
        foreach (var (digest, session) in sessions.Where(s => s.Value.Expires <= now))
        {
            sessions.TryRemove(digest, out _);
        }
    }

    public static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    public static string DigestHex(string value) => Convert.ToHexStringLower(Digest(value));

    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
