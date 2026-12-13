using System.Text.Json.Serialization;

namespace Banderas.Api.Features.SdkKeys;

/// <summary>Creates an SDK Key for one Environment.</summary>
/// <param name="Kind">
/// <c>"Server"</c> (a secret key for backend applications) or <c>"Client"</c> (a key assumed public, for browser
/// and mobile apps). Case-insensitive.
/// </param>
/// <param name="Label">Optional: where the key is used, at most 100 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateSdkKeyRequest(string Kind, string? Label = null);

/// <summary>An SDK Key as listed: never the key itself or its hash.</summary>
/// <param name="Id">The key's ID, for revoking it.</param>
/// <param name="Kind"><c>"Server"</c> or <c>"Client"</c>.</param>
/// <param name="Label">Where the key is used, or <c>null</c>.</param>
/// <param name="Hint">The key's last four characters, to tell keys apart.</param>
/// <param name="CreatedAt">UTC time the key was created.</param>
/// <param name="LastUsedAt">UTC time the key was last accepted on a request for its Environment, to the minute; <c>null</c> if never.</param>
/// <param name="RevokedAt">UTC time the key was revoked; <c>null</c> while it is active.</param>
public sealed record SdkKeyResponse(
    Guid Id,
    string Kind,
    string? Label,
    string Hint,
    DateTime CreatedAt,
    DateTime? LastUsedAt,
    DateTime? RevokedAt
);

/// <summary>A new SDK Key, the only response that ever holds the key itself.</summary>
/// <param name="Id">The key's ID, for revoking it.</param>
/// <param name="Kind"><c>"Server"</c> or <c>"Client"</c>.</param>
/// <param name="Label">Where the key is used, or <c>null</c>.</param>
/// <param name="Hint">The key's last four characters, as the list shows them.</param>
/// <param name="Key">The key: send it as <c>Authorization: Bearer &lt;key&gt;</c>. Store it now; it is never shown again.</param>
/// <param name="CreatedAt">UTC time the key was created.</param>
public sealed record CreatedSdkKeyResponse(
    Guid Id,
    string Kind,
    string? Label,
    string Hint,
    string Key,
    DateTime CreatedAt
);
