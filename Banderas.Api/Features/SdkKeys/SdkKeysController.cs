using Banderas.Api.Infrastructure.Auth;
using Banderas.Api.Infrastructure.Http;
using Banderas.Api.Shared;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Features.SdkKeys;

/// <summary>An Environment's SDK Keys, which applications send to the evaluate route (Phase 3, #126). Admin only.</summary>
[ApiController]
[Authorize(Policy = AuthPolicies.Admin)]
[Route("api/v1/projects/{project}/environments/{environment}/keys")]
public sealed class SdkKeysController : ControllerBase
{
    private readonly SdkKeyService _service;
    private readonly IValidator<CreateSdkKeyRequest> _validator;

    public SdkKeysController(SdkKeyService service, IValidator<CreateSdkKeyRequest> validator)
    {
        _service = service;
        _validator = validator;
    }

    /// <summary>Creates an SDK Key for the Environment.</summary>
    /// <remarks>
    /// The response holds the key itself, once: store it now. An Environment has at most two active keys of
    /// each kind; to rotate one, create a new key, deploy it, then revoke the old one.
    /// </remarks>
    /// <param name="project">The Project key.</param>
    /// <param name="environment">The Environment key.</param>
    /// <param name="request">The key's kind and optional label.</param>
    /// <param name="caller">The signed-in person, from their JWT (ADR-0012).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="201">The key was created. The body is the only place the key appears.</response>
    /// <response code="400">Validation failed, or a route value is malformed.</response>
    /// <response code="404">No Project or Environment has this key.</response>
    /// <response code="409">The Environment already has two active keys of this kind: revoke one first.</response>
    [HttpPost]
    [ProducesResponseType<CreatedSdkKeyResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status409Conflict,
        "application/problem+json"
    )]
    public async Task<IActionResult> CreateSdkKeyAsync(
        string project,
        string environment,
        [FromBody] CreateSdkKeyRequest request,
        Caller caller,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);
        RouteParameterGuard.ValidateEnvironmentKey(environment);

        ValidationResult validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        CreatedSdkKeyResponse created = await _service.CreateAsync(
            project,
            environment,
            request,
            caller,
            ct
        );

        // The body holds a secret: no cache along the way may keep it.
        Response.Headers.CacheControl = "no-store";
        return CreatedAtRoute(nameof(GetSdkKeysAsync), new { project, environment }, created);
    }

    /// <summary>Lists the Environment's SDK Keys, revoked ones included, oldest first.</summary>
    /// <remarks>Each key's hint, kind, label and times; never the key or its hash.</remarks>
    /// <param name="project">The Project key.</param>
    /// <param name="environment">The Environment key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The keys.</response>
    /// <response code="400">A route value is malformed.</response>
    /// <response code="404">No Project or Environment has this key.</response>
    [HttpGet(Name = nameof(GetSdkKeysAsync))]
    [ProducesResponseType<IReadOnlyList<SdkKeyResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    public async Task<IActionResult> GetSdkKeysAsync(
        string project,
        string environment,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);
        RouteParameterGuard.ValidateEnvironmentKey(environment);
        return Ok(await _service.GetAllAsync(project, environment, ct));
    }

    /// <summary>Revokes an SDK Key.</summary>
    /// <remarks>
    /// The key is refused (401) from the next request on. Revoking a revoked key changes nothing and is still a
    /// 204.
    /// </remarks>
    /// <param name="project">The Project key.</param>
    /// <param name="environment">The Environment key.</param>
    /// <param name="id">The key's ID, from the create response or the list.</param>
    /// <param name="caller">The signed-in person, from their JWT (ADR-0012).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="204">The key is revoked.</response>
    /// <response code="400">A route value is malformed.</response>
    /// <response code="404">No Project or Environment has this key, or the Environment has no SDK Key with this ID.</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    public async Task<IActionResult> RevokeSdkKeyAsync(
        string project,
        string environment,
        Guid id,
        Caller caller,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);
        RouteParameterGuard.ValidateEnvironmentKey(environment);

        await _service.RevokeAsync(project, environment, id, caller, ct);
        return NoContent();
    }
}
