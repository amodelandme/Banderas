using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when the Project already has an Environment with the given key. Maps to HTTP 409 Conflict.
/// </summary>
public sealed class DuplicateEnvironmentKeyException : BanderasException
{
    public DuplicateEnvironmentKeyException(string projectKey, string environmentKey)
        : base(
            $"Project '{projectKey}' already has an Environment with key '{environmentKey}'.",
            StatusCodes.Status409Conflict
        ) { }
}
