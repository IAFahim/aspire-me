using System.Security.Cryptography;
using System.Text;
using Directory.Core;

namespace Directory.Postgres;

public sealed class Pbkdf2Passwords : IPasswords
{
    public const int Iterations = 600_000;
    public const int SaltBytes = 16;
    public const int HashBytes = 32;
    public const int Parallel = 2;

    readonly SemaphoreSlim gate = new(Parallel, Parallel);
    readonly PasswordHash dummy = new(Iterations, [.. RandomNumberGenerator.GetBytes(SaltBytes)], [.. new byte[HashBytes]]);

    public async Task<PasswordHash> Hash(string password, CancellationToken ct)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return new PasswordHash(Iterations, [.. salt], [.. await Derive(password, salt, Iterations, ct)]);
    }

    public async Task<bool> Verify(string password, PasswordHash? stored, CancellationToken ct)
    {
        var target = stored ?? dummy;
        var actual = await Derive(password, [.. target.Salt], target.Iterations, ct);
        return CryptographicOperations.FixedTimeEquals(actual, target.Hash.AsSpan()) && stored is not null;
    }

    async Task<byte[]> Derive(string password, byte[] salt, int iterations, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashBytes);
        }
        finally
        {
            gate.Release();
        }
    }
}

public sealed class Secrets : ISecrets
{
    public string NewSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public string Digest(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public bool Matches(string secret, string digest) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Digest(secret)), Encoding.ASCII.GetBytes(digest));
}
