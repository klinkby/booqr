using System.Security.Cryptography;
using System.Text;

namespace Klinkby.Booqr.Api.Admin;

/// <summary>
///     Builds PostgreSQL <c>SCRAM-SHA-256</c> password verifiers so <c>CREATE/ALTER ROLE … PASSWORD</c>
///     never carries a plaintext password (which would leak into the server log and
///     <c>pg_stat_statements</c>). PostgreSQL stores a pre-hashed verifier as-is. Public because the
///     Api project only exposes internals to its own test project.
/// </summary>
public static class ScramVerifier
{
    private const int SaltSize = 16;
    private const int Iterations = 4096;

    /// <summary>Creates a verifier with a fresh random salt.</summary>
    public static string Create(string password) =>
        Create(password, RandomNumberGenerator.GetBytes(SaltSize));

    /// <summary>Creates a verifier with the given salt (deterministic; for tests).</summary>
    public static string Create(string password, ReadOnlySpan<byte> salt)
    {
        // Passwords are base64url HMAC output (ASCII), so RFC 4013 SASLprep is a no-op.
        var saltedPassword = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, SHA256.HashSizeInBytes);
        var clientKey = HMACSHA256.HashData(saltedPassword, "Client Key"u8);
        var storedKey = SHA256.HashData(clientKey);
        var serverKey = HMACSHA256.HashData(saltedPassword, "Server Key"u8);
        return $"SCRAM-SHA-256${Iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(storedKey)}:{Convert.ToBase64String(serverKey)}";
    }
}
