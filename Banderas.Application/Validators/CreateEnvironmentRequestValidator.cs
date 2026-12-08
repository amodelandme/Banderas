using Banderas.Application.DTOs;
using FluentValidation;

namespace Banderas.Application.Validators;

public sealed class CreateEnvironmentRequestValidator : AbstractValidator<CreateEnvironmentRequest>
{
    public CreateEnvironmentRequestValidator()
    {
        RuleFor(x => x.Key).MustBeScopeKey("Environment");
        RuleFor(x => x.Name).MustBeScopeName("Environment");
    }
}
