using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>Thrown when no Project has the given key. Maps to HTTP 404 Not Found.</summary>
public sealed class ProjectNotFoundException : BanderasException
{
    public ProjectNotFoundException(string projectKey)
        : base($"No Project with key '{projectKey}' was found.", StatusCodes.Status404NotFound) { }
}
