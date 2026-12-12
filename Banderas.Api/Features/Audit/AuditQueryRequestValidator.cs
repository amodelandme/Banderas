using FluentValidation;

namespace Banderas.Api.Features.Audit;

/// <summary>The paging and time-range rules of <see cref="AuditQueryRequest"/>. Filters are exact matches.</summary>
public sealed class AuditQueryRequestValidator : AbstractValidator<AuditQueryRequest>
{
    public AuditQueryRequestValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, AuditQueryRequest.MaxLimit)
            .When(x => x.Limit.HasValue)
            .WithMessage($"'limit' must be between 1 and {AuditQueryRequest.MaxLimit}.");

        RuleFor(x => x.Before)
            .GreaterThanOrEqualTo(1)
            .When(x => x.Before.HasValue)
            .WithMessage("'before' must be an entry ID, 1 or more.");

        RuleFor(x => x.From)
            .LessThanOrEqualTo(x => x.To)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("'from' must be at or before 'to'.");
    }
}
