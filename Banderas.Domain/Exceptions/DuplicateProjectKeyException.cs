using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>Thrown when a Project with the given key already exists. Maps to HTTP 409 Conflict.</summary>
public sealed class DuplicateProjectKeyException : BanderasException
{
    public DuplicateProjectKeyException(string projectKey)
        : base($"A Project with key '{projectKey}' already exists.", StatusCodes.Status409Conflict)
    { }
}
