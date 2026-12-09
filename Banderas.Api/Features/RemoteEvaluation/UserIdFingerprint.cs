using System.Security.Cryptography;
using System.Text;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>
/// A short deterministic SHA-256 fingerprint of a user ID, for logs: it correlates one user's entries
/// without recording the raw value.
/// </summary>
internal static class UserIdFingerprint
{
    /// <summary>The first 8 lowercase hex characters of SHA-256 over the UTF-8 bytes, or <c>"none"</c>.</summary>
    internal static string Of(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return "none";
        }

        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(userId));
        return Convert.ToHexString(bytes)[..8].ToLowerInvariant();
    }
}
