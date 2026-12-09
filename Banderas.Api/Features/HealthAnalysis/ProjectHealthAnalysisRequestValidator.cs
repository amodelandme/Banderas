using FluentValidation;

namespace Banderas.Api.Features.HealthAnalysis;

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
