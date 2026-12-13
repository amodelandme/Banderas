using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when an Environment already has <see cref="SdkKey.MaxActivePerKind"/> active keys of a kind. Maps to
/// HTTP 409 Conflict.
/// </summary>
public sealed class SdkKeyLimitException : BanderasException
{
    public SdkKeyLimitException(string projectKey, string environmentKey, SdkKeyKind kind)
        : base(
            $"Environment '{environmentKey}' of Project '{projectKey}' already has {SdkKey.MaxActivePerKind} "
                + $"active {kind} Keys: revoke one first.",
            StatusCodes.Status409Conflict
        ) { }
}
