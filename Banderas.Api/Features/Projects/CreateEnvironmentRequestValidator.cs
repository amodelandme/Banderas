using FluentValidation;

namespace Banderas.Api.Features.Projects;

public sealed class CreateEnvironmentRequestValidator : AbstractValidator<CreateEnvironmentRequest>
{
    public CreateEnvironmentRequestValidator()
    {
        RuleFor(x => x.Key).MustBeScopeKey("Environment");
        RuleFor(x => x.Name).MustBeScopeName("Environment");
    }
}
