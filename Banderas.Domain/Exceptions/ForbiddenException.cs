using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when a signed-in caller may not do this to this data: a data-dependent permission rule, checked
/// by a service after it loads the data (ADR-0012), such as only an Admin changing a config in an Environment
/// marked as production, or the value of a Variation such an Environment uses. Role-only rules are authorization policies, which answer 403 themselves. Maps to
/// HTTP 403 Forbidden.
/// </summary>
public sealed class ForbiddenException : BanderasException
{
    /// <param name="message">Why the caller may not, shown to them as the ProblemDetails <c>detail</c>.</param>
    public ForbiddenException(string message)
        : base(message, StatusCodes.Status403Forbidden) { }
}
