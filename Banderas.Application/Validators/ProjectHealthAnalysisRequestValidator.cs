using Banderas.Application.AI;
using Banderas.Application.DTOs;
using FluentValidation;

namespace Banderas.Application.Validators;

public sealed class ProjectHealthAnalysisRequestValidator
    : AbstractValidator<ProjectHealthAnalysisRequest>
{
    public ProjectHealthAnalysisRequestValidator()
    {
        When(
            x => x.StalenessThresholdDays.HasValue,
            () =>
                RuleFor(x => x.StalenessThresholdDays!.Value)
                    .InclusiveBetween(
                        FlagHealthConstants.MinStalenessThresholdDays,
                        FlagHealthConstants.MaxStalenessThresholdDays
                    )
                    .OverridePropertyName(
                        nameof(ProjectHealthAnalysisRequest.StalenessThresholdDays)
                    )
                    .WithMessage(
                        $"Staleness threshold must be between "
                            + $"{FlagHealthConstants.MinStalenessThresholdDays} and "
                            + $"{FlagHealthConstants.MaxStalenessThresholdDays} days."
                    )
        );
    }
}
