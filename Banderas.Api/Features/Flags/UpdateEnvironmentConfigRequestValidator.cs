using Banderas.Api.Shared;
using FluentValidation;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// Validates a config update's shape: every field present, and the rollout a JSON object. Every other rule
/// (the rollout's length, the engine's validation including unknown fields, the menu) needs the rollout parsed or the
/// stored Flag, so the one configure operation, <see cref="EnvironmentConfigRules.TryConfigure"/>, checks
/// them, parsing the rollout once.
/// </summary>
public sealed class UpdateEnvironmentConfigRequestValidator
    : AbstractValidator<UpdateEnvironmentConfigRequest>
{
    public UpdateEnvironmentConfigRequestValidator()
    {
        RuleFor(x => x.IsOn).NotNull().WithMessage("'isOn' is required.");

        RuleFor(x => x.OffVariation)
            .NotEmpty()
            .WithMessage("'offVariation' is required: the key of a Variation in the Flag's menu.");

        RuleFor(x => x.Rollout)
            .Custom(
                (rollout, context) =>
                {
                    if (EnvironmentConfigRules.CheckShape(rollout) is { } error)
                    {
                        context.AddFailure(error);
                    }
                }
            );
    }
}
