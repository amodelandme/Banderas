using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>Thrown when a Project has no Environment with the given key. Maps to HTTP 404 Not Found.</summary>
public sealed class EnvironmentNotFoundException : BanderasException
{
    public EnvironmentNotFoundException(string projectKey, string environmentKey)
        : base(
            $"Project '{projectKey}' has no Environment with key '{environmentKey}'.",
            StatusCodes.Status404NotFound
        ) { }
}
