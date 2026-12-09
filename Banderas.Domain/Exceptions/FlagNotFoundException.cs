using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when a Project has no non-archived Flag with the requested Flag Key.
/// Maps to HTTP 404 Not Found.
/// </summary>
public sealed class FlagNotFoundException : BanderasException
{
    /// <summary>No non-archived Flag in <paramref name="projectKey"/> has <paramref name="flagKey"/>.</summary>
    public FlagNotFoundException(string projectKey, string flagKey)
        : base(
            $"Project '{projectKey}' has no Flag with key '{flagKey}'.",
            StatusCodes.Status404NotFound
        ) { }
}
