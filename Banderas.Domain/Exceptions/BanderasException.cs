namespace Banderas.Domain.Exceptions;

/// <summary>
/// Base class for all domain exceptions in Banderas.
/// Carries the HTTP status code that the API's exception handler will use
/// when building the ProblemDetails response.
/// </summary>
public abstract class BanderasException : Exception
{
    /// <summary>
    /// The HTTP status code this exception maps to.
    /// </summary>
    public int StatusCode { get; }

    /// <summary>
    /// Extra members for the ProblemDetails response, by JSON name. Empty unless the error carries data a
    /// client acts on.
    /// </summary>
    public virtual IReadOnlyDictionary<string, object?> ProblemExtensions { get; } =
        new Dictionary<string, object?>();

    protected BanderasException(string message, int statusCode)
        : base(message)
    {
        StatusCode = statusCode;
    }
}
