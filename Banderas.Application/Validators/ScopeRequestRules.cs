using Banderas.Domain.ValueObjects;
using FluentValidation;

namespace Banderas.Application.Validators;

/// <summary>
/// Key and Name rules shared by the Project and Environment create validators. Both run on the value
/// <see cref="InputSanitizer.Clean"/> produces, which is what the service stores.
/// </summary>
internal static class ScopeRequestRules
{
    internal static IRuleBuilderOptions<T, string> MustBeScopeKey<T>(
        this IRuleBuilder<T, string> rule,
        string scope
    ) =>
        rule.Must(key => ScopeKey.IsValid(InputSanitizer.Clean(key)))
            .WithMessage(
                $"{scope} key must be 1–50 lowercase letters, digits or hyphens, starting with a letter or digit."
            );

    internal static IRuleBuilderOptions<T, string> MustBeScopeName<T>(
        this IRuleBuilder<T, string> rule,
        string scope
    ) =>
        rule.Must(name => ScopeName.IsValid(InputSanitizer.Clean(name)))
            .WithMessage($"{scope} Name must be 1–{ScopeName.MaxLength} characters and not blank.");
}
