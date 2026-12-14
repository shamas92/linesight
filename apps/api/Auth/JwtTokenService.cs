using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProcessLens.Api.Auth;

/// <summary>
/// Minimal HS256 JWT issuer/validator implemented on the BCL so no extra
/// NuGet package is required. Tokens carry sub, name, role, iss, aud, iat, exp.
/// </summary>
public sealed class JwtTokenService
{
    public const string Issuer = "processlens";
    public const string Audience = "processlens-web";
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(8);

    // Demo-only key used solely to mint the uniform demo token while auth is
    // disabled. It must never be used to protect a real deployment.
    private const string DemoSigningKey =
        "processlens-demo-signing-key-not-for-production";

    private readonly byte[] _key;

    public JwtTokenService(AuthOptions options)
    {
        var key = options.Enabled ? options.SigningKey : DemoSigningKey;
        _key = Encoding.UTF8.GetBytes(key ?? DemoSigningKey);
    }

    public (string Token, DateTimeOffset ExpiresAt) Issue(
        AuthenticatedUser user, DateTimeOffset? now = null, TimeSpan? lifetime = null)
    {
        var issuedAt = now ?? DateTimeOffset.UtcNow;
        var expiresAt = issuedAt.Add(lifetime ?? TokenLifetime);
        var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            alg = "HS256",
            typ = "JWT"
        }));
        var payload = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = user.Username,
            name = user.Username,
            role = user.Role.ToString(),
            iss = Issuer,
            aud = Audience,
            iat = issuedAt.ToUnixTimeSeconds(),
            exp = expiresAt.ToUnixTimeSeconds()
        }));
        var signingInput = $"{header}.{payload}";
        var signature = Base64UrlEncode(Sign(signingInput));
        return ($"{signingInput}.{signature}", expiresAt);
    }

    public AuthenticatedUser? Validate(string? token, DateTimeOffset? now = null)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var parts = token.Trim().Split('.');
        if (parts.Length != 3)
        {
            return null;
        }

        byte[] signature;
        try
        {
            signature = Base64UrlDecode(parts[2]);
        }
        catch (FormatException)
        {
            return null;
        }

        var expected = Sign($"{parts[0]}.{parts[1]}");
        if (signature.Length != expected.Length ||
            !CryptographicOperations.FixedTimeEquals(signature, expected))
        {
            return null;
        }

        try
        {
            using var header = JsonDocument.Parse(Base64UrlDecode(parts[0]));
            if (!header.RootElement.TryGetProperty("alg", out var alg) ||
                alg.GetString() != "HS256")
            {
                return null;
            }

            using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            var root = payload.RootElement;
            if (root.GetProperty("iss").GetString() != Issuer ||
                root.GetProperty("aud").GetString() != Audience)
            {
                return null;
            }

            var expires = DateTimeOffset.FromUnixTimeSeconds(
                root.GetProperty("exp").GetInt64());
            if (expires <= (now ?? DateTimeOffset.UtcNow))
            {
                return null;
            }

            var username = root.GetProperty("name").GetString();
            var roleText = root.GetProperty("role").GetString();
            if (string.IsNullOrWhiteSpace(username) ||
                !Enum.TryParse<ProcessLensRole>(roleText, ignoreCase: true, out var role) ||
                !Enum.IsDefined(role))
            {
                return null;
            }

            return new AuthenticatedUser(username, role);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or
                                   KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private byte[] Sign(string signingInput)
    {
        using var hmac = new HMACSHA256(_key);
        return hmac.ComputeHash(Encoding.ASCII.GetBytes(signingInput));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        return Convert.FromBase64String(base64);
    }
}
