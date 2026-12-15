using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The one place the API's error ProblemDetails get their shape (type, title, status, detail, instance), so
/// the exception handlers (<see cref="ExceptionHandling"/>, the domain ones and the features' own) and
/// controllers that answer an error themselves cannot drift apart.
/// </summary>
public static class ProblemResponses
{
    public const string ContentType = "application/problem+json";

    /// <summary>The <c>type</c> of every validation 400: RFC 9110's 400 Bad Request.</summary>
    public const string ValidationType = "https://tools.ietf.org/html/rfc9110#section-15.5.1";

    /// <summary>The <c>detail</c> of every validation 400; the messages are in <c>errors</c>.</summary>
    public const string ValidationDetail = "One or more validation errors occurred.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static ProblemDetails Create(
        HttpContext context,
        int statusCode,
        string detail,
        string? title = null,
        string type = "about:blank"
    ) =>
        new()
        {
            Type = type,
            Title = title ?? TitleFor(statusCode),
            Status = statusCode,
            Detail = detail,
            Instance = context.Request.Path,
        };

    /// <summary>
    /// A 400 with errors per request field: a validator's (<c>validation.ToDictionary()</c>) or a
    /// <c>BanderasValidationException</c>'s. Every validation 400 has the same members: type, title, status,
    /// detail, instance, errors (KI-013).
    /// </summary>
    public static ValidationProblemDetails Validation(
        HttpContext context,
        IDictionary<string, string[]> errors
    ) => Complete(context, new ValidationProblemDetails(errors));

    /// <summary>The JSON parser's 400 (a body it rejects, such as an unknown field), in the same shape.</summary>
    public static ValidationProblemDetails Validation(
        HttpContext context,
        ModelStateDictionary modelState
    ) => Complete(context, new ValidationProblemDetails(modelState));

    /// <summary>A controller's answer to a failed validator: <see cref="Validation(HttpContext, IDictionary{string, string[]})"/> as a result.</summary>
    public static ObjectResult ValidationResult(
        HttpContext context,
        IDictionary<string, string[]> errors
    ) => ToResult(Validation(context, errors));

    /// <summary>
    /// The answer to an error the framework raises before any action runs, which carries no message of its own:
    /// MVC's 415 and the empty 404 and 405 routing leaves (KI-011). The same members as every other error, with
    /// a detail that says what to change.
    /// </summary>
    public static ProblemDetails ForFrameworkError(HttpContext context, int statusCode) =>
        Create(
            context,
            statusCode,
            statusCode switch
            {
                StatusCodes.Status404NotFound => "No route matches this path.",
                StatusCodes.Status405MethodNotAllowed =>
                    $"This route doesn't accept {context.Request.Method}.",
                StatusCodes.Status415UnsupportedMediaType =>
                    "Send the request body as JSON, with Content-Type: application/json.",
                _ => "The request failed.",
            }
        );

    /// <summary>Wraps a ProblemDetails in a controller result with its status and content type.</summary>
    public static ObjectResult ToResult(ProblemDetails problem) =>
        new(problem) { StatusCode = problem.Status, ContentTypes = { ContentType } };

    /// <summary>Writes a ProblemDetails as the response: its status, the problem content type and the body.</summary>
    public static async Task WriteAsync(HttpContext context, ProblemDetails problem)
    {
        context.Response.StatusCode = problem.Status!.Value;
        context.Response.ContentType = ContentType;

        // Serialized as its runtime type, so a ValidationProblemDetails keeps its "errors".
        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problem, problem.GetType(), JsonOptions)
        );
    }

    private static ValidationProblemDetails Complete(
        HttpContext context,
        ValidationProblemDetails problem
    )
    {
        problem.Type = ValidationType;
        problem.Status = StatusCodes.Status400BadRequest;
        problem.Detail = ValidationDetail;
        problem.Instance = context.Request.Path;
        return problem;
    }

    private static string TitleFor(int statusCode) =>
        statusCode switch
        {
            StatusCodes.Status400BadRequest => "Bad Request",
            StatusCodes.Status401Unauthorized => "Unauthorized",
            StatusCodes.Status403Forbidden => "Forbidden",
            StatusCodes.Status404NotFound => "Not Found",
            StatusCodes.Status405MethodNotAllowed => "Method Not Allowed",
            StatusCodes.Status409Conflict => "Conflict",
            StatusCodes.Status415UnsupportedMediaType => "Unsupported Media Type",
            StatusCodes.Status429TooManyRequests => "Too Many Requests",
            _ => "An error occurred",
        };
}
