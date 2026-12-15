using Banderas.Api.Infrastructure.Auth;
using Banderas.Api.Infrastructure.Http;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Features.Audit;

/// <summary>The audit log of management actions (#125): Admins only.</summary>
[ApiController]
[Authorize(Policy = AuthPolicies.Admin)]
[Route("api/v1/audit")]
public sealed class AuditController : ControllerBase
{
    private readonly AuditService _service;
    private readonly IValidator<AuditQueryRequest> _validator;

    public AuditController(AuditService service, IValidator<AuditQueryRequest> validator)
    {
        _service = service;
        _validator = validator;
    }

    /// <summary>Lists audit entries, newest first, one page at a time.</summary>
    /// <remarks>
    /// Filters are exact matches and combine. To read the next (older) page, send the same filters with
    /// <c>before</c> set to this page's <c>nextBefore</c>; the last page has <c>nextBefore: null</c>. To jump
    /// to an earlier time, use <c>to</c>.
    /// </remarks>
    /// <param name="query">Filters and paging.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">A page of entries.</response>
    /// <response code="400">A paging or time-range parameter is invalid. See the errors collection.</response>
    [HttpGet]
    [ProducesResponseType<AuditPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    public async Task<IActionResult> GetEntriesAsync(
        [FromQuery] AuditQueryRequest query,
        CancellationToken ct
    )
    {
        ValidationResult validation = await _validator.ValidateAsync(query, ct);
        if (!validation.IsValid)
        {
            return ProblemResponses.ValidationResult(HttpContext, validation.ToDictionary());
        }

        return Ok(await _service.GetEntriesAsync(query, ct));
    }
}
