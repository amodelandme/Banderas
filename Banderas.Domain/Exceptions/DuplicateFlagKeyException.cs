using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when the Project already has a Flag with the given Flag Key, archived or not: a Key is never
/// reused. Maps to HTTP 409 Conflict.
/// </summary>
public sealed class DuplicateFlagKeyException : BanderasException
{
    public DuplicateFlagKeyException(string projectKey, string flagKey)
        : base(
            $"Project '{projectKey}' already has a Flag with key '{flagKey}'. Keys of archived Flags are never reused.",
            StatusCodes.Status409Conflict
        ) { }
}
