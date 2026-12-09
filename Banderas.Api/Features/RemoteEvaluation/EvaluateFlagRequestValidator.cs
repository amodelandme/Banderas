using Banderas.Api.Shared;
using FluentValidation;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>
/// Validates an evaluation request. Evaluation inputs are <b>rejected, never cleaned</b>: a user ID or
/// role that <see cref="InputSanitizer.Clean"/> would change gives 400. The engine then hashes and matches
/// exactly the bytes the caller sent, as every SDK will (input security model, ADR-0005).
/// </summary>
public sealed class EvaluateFlagRequestValidator : AbstractValidator<EvaluateFlagRequest>
{
    public const int MaxUserIdLength = 256;
    public const int MaxRoles = 50;
    public const int MaxRoleLength = 100;

    private const string NotCleanMessage =
        "must not have leading or trailing whitespace or control characters.";

    public EvaluateFlagRequestValidator()
    {
        RuleFor(x => x.UserId)
            .MaximumLength(MaxUserIdLength)
            .WithMessage($"'userId' must be at most {MaxUserIdLength} characters.")
            .Must(IsClean)
            .WithMessage($"'userId' {NotCleanMessage}")
            .When(x => x.UserId is not null);

        RuleFor(x => x.Roles)
            .Must(roles => roles!.Count <= MaxRoles)
            .WithMessage($"'roles' must have at most {MaxRoles} entries.")
            .When(x => x.Roles is not null);

        RuleForEach(x => x.Roles)
            .NotEmpty()
            .WithMessage("Each role must be a non-empty string.")
            .MaximumLength(MaxRoleLength)
            .WithMessage($"Each role must be at most {MaxRoleLength} characters.")
            .Must(IsClean)
            .WithMessage($"Each role {NotCleanMessage}")
            .When(x => x.Roles is not null);
    }

    private static bool IsClean(string? value) =>
        value is null
        || string.Equals(InputSanitizer.Clean(value), value, StringComparison.Ordinal);
}
