using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when a request parameter fails allowlist or structural validation
/// outside the FluentValidation pipeline (e.g. route parameters, or checks that need stored data).
/// Maps to HTTP 400 Bad Request.
/// </summary>
public sealed class BanderasValidationException : BanderasException
{
    public BanderasValidationException(string message)
        : base(message, StatusCodes.Status400BadRequest) { }

    /// <summary>
    /// A failure with errors per request field, written as a <c>ValidationProblemDetails</c>, the same shape
    /// as a validator's 400.
    /// </summary>
    /// <param name="errors">Messages by request field name, as the validators name them (<c>OffVariation</c>).</param>
    public BanderasValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.", StatusCodes.Status400BadRequest)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = errors;
    }

    /// <summary>Messages by request field name. Empty when the failure isn't about request fields.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; } =
        new Dictionary<string, string[]>();
}
