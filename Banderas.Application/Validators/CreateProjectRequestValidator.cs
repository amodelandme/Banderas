using Banderas.Application.DTOs;
using FluentValidation;

namespace Banderas.Application.Validators;

public sealed class CreateProjectRequestValidator : AbstractValidator<CreateProjectRequest>
{
    public CreateProjectRequestValidator()
    {
        RuleFor(x => x.Key).MustBeScopeKey("Project");
        RuleFor(x => x.Name).MustBeScopeName("Project");
    }
}
