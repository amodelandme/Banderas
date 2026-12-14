using System.Text.Json;
using Banderas.Api.Infrastructure.Auth;
using Banderas.Api.Infrastructure.Http;
using Banderas.Evaluation;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>
/// Evaluates a Flag in one Environment with the shared engine (Phase 2, ADR-0005). Applications call it with an
/// SDK Key for that Environment, Server or Client, never a person's JWT (ADR-0007, #126). Browsers on any origin
/// may call it, without cookies: the key is the access control.
/// </summary>
[ApiController]
[Authorize(Policy = AuthPolicies.SdkKey)]
[EnableCors(CorsPolicies.AnyOrigin)]
[Route("api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate")]
public sealed class FlagEvaluationController : ControllerBase
{
    /// <summary>The ProblemDetails extension that carries the engine's error code on a 404.</summary>
    public const string ErrorCodeExtension = "errorCode";

    private readonly FlagEvaluationService _service;
    private readonly IValidator<EvaluateFlagRequest> _validator;

    public FlagEvaluationController(
        FlagEvaluationService service,
        IValidator<EvaluateFlagRequest> validator
    )
    {
        _service = service;
        _validator = validator;
    }

    /// <summary>Evaluates a Flag for one user in one Environment.</summary>
    /// <remarks>
    /// Returns the Evaluation Detail: the Variation served, its value as real JSON, the Reason and, on
    /// Reason Error, an error code. Every result is a 200 except an unknown or archived Flag Key, which is a
    /// 404 with <c>errorCode: FlagNotFound</c>. On Reason Error there is no Variation and no value: apply
    /// your own default. A user has the same Bucket in every Environment.
    ///
    /// Send an SDK Key of this Environment as <c>Authorization: Bearer bnd_…</c>. No key, an unknown or revoked
    /// key, or a person's JWT is a 401; a key for another Project or Environment is a 403.
    /// </remarks>
    /// <param name="project">The Project key.</param>
    /// <param name="environment">The Environment key.</param>
    /// <param name="key">The Flag Key.</param>
    /// <param name="request">The user ID, roles and Attributes, used exactly as sent.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The Evaluation Detail, including Reason Error.</response>
    /// <response code="400">
    /// Validation failed (for example a user ID, role or string Attribute with leading or trailing whitespace,
    /// or an Attribute that is null, an array or an object), or the Flag Key in the route is malformed.
    /// </response>
    /// <response code="404">No non-archived Flag has this Key (<c>errorCode: FlagNotFound</c>).</response>
    [HttpPost]
    [ProducesResponseType<FlagEvaluationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    public async Task<IActionResult> EvaluateAsync(
        string project,
        string environment,
        string key,
        [FromBody] EvaluateFlagRequest request,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);
        RouteParameterGuard.ValidateEnvironmentKey(environment);
        RouteParameterGuard.ValidateFlagKey(key);

        ValidationResult validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        FlagEvaluationResponse detail = await _service.EvaluateAsync(
            project,
            environment,
            key,
            ToContext(request),
            ct
        );

        // OFREP maps FlagNotFound to 404. Every other result, Reason Error included, is a 200.
        if (detail.ErrorCode == EvaluationErrorCode.FlagNotFound)
        {
            return FlagNotFound(project, key);
        }

        return Ok(detail);
    }

    /// <summary>
    /// The engine's context for a validated request: every value exactly as sent. The validator has checked
    /// that each Attribute is a string, a number that fits a decimal, or a boolean.
    /// </summary>
    private static EvaluationContext ToContext(EvaluateFlagRequest request) =>
        new(request.UserId, request.Roles)
        {
            Attributes = request.Attributes?.ToDictionary(
                attribute => attribute.Key,
                attribute => ToAttributeValue(attribute.Value),
                StringComparer.Ordinal
            ),
        };

    private static AttributeValue ToAttributeValue(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => AttributeValue.FromString(value.GetString()!),
            JsonValueKind.Number => AttributeValue.FromDecimal(value.GetDecimal()),
            JsonValueKind.True => AttributeValue.FromBoolean(true),
            JsonValueKind.False => AttributeValue.FromBoolean(false),
            _ => throw new InvalidOperationException(
                $"EvaluateFlagRequestValidator lets no {value.ValueKind} Attribute through."
            ),
        };

    private ObjectResult FlagNotFound(string project, string key)
    {
        ProblemDetails problem = ProblemResponses.Create(
            HttpContext,
            StatusCodes.Status404NotFound,
            $"Project '{project}' has no Flag with key '{key}'."
        );
        problem.Extensions[ErrorCodeExtension] = nameof(EvaluationErrorCode.FlagNotFound);

        return ProblemResponses.ToResult(problem);
    }
}
