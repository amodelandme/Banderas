using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// Answers the client errors MVC raises itself before an action runs, such as the 415 for a body that isn't
/// JSON, with <see cref="ProblemResponses"/>. It replaces the framework's factory, whose body has an RFC link as
/// <c>type</c>, a <c>traceId</c>, and no <c>detail</c> or <c>instance</c> (KI-011).
/// </summary>
internal sealed class ProblemClientErrorFactory : IClientErrorFactory
{
    public IActionResult GetClientError(
        ActionContext actionContext,
        IClientErrorActionResult clientError
    ) =>
        ProblemResponses.ToResult(
            ProblemResponses.ForFrameworkError(
                actionContext.HttpContext,
                clientError.StatusCode ?? StatusCodes.Status400BadRequest
            )
        );
}
