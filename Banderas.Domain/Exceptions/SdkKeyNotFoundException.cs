using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>Thrown when an Environment has no SDK Key with the given ID. Maps to HTTP 404 Not Found.</summary>
public sealed class SdkKeyNotFoundException : BanderasException
{
    public SdkKeyNotFoundException(string projectKey, string environmentKey, Guid id)
        : base(
            $"Environment '{environmentKey}' of Project '{projectKey}' has no SDK Key with ID '{id}'.",
            StatusCodes.Status404NotFound
        ) { }
}
