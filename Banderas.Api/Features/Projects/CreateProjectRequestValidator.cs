using FluentValidation;

namespace Banderas.Api.Features.Projects;

public sealed class CreateProjectRequestValidator : AbstractValidator<CreateProjectRequest>
{
    public CreateProjectRequestValidator()
    {
        RuleFor(x => x.Key).MustBeScopeKey("Project");
        RuleFor(x => x.Name).MustBeScopeName("Project");
    }
}
