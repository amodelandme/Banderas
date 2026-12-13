using Banderas.Api.Shared;
using Banderas.Domain.ValueObjects;
using FluentValidation;

namespace Banderas.Api.Features.SdkKeys;

public sealed class CreateSdkKeyRequestValidator : AbstractValidator<CreateSdkKeyRequest>
{
    public CreateSdkKeyRequestValidator()
    {
        RuleFor(x => x.Kind)
            .Must(kind => SdkKeyKinds.TryParse(kind, out _))
            .WithMessage("Kind must be \"Server\" or \"Client\".");

        // Checked on the cleaned value, which is what the service stores.
        RuleFor(x => x.Label)
            .Must(label => SdkKeyLabel.IsValid(SdkKeyLabel.Normalize(InputSanitizer.Clean(label))))
            .WithMessage($"Label must be at most {SdkKeyLabel.MaxLength} characters.");
    }
}
