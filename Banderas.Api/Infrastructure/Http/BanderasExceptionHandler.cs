using Banderas.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// Answers a <see cref="BanderasException"/> with a ProblemDetails of its declared status code (400 / 403 /
/// 404 / 409), with its <see cref="BanderasException.ProblemExtensions"/> (such as <c>variationsInUse</c>) copied
/// into the body. Domain errors are expected outcomes, so nothing is logged.
/// </summary>
internal sealed class BanderasExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        if (exception is not BanderasException banderasException)
        {
            return false;
        }

        ProblemDetails problem = ProblemResponses.Create(
            httpContext,
            banderasException.StatusCode,
            banderasException.Message
        );
        foreach ((string name, object? value) in banderasException.ProblemExtensions)
        {
            problem.Extensions[name] = value;
        }

        await ProblemResponses.WriteAsync(httpContext, problem);
        return true;
    }
}
