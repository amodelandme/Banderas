using Banderas.Api.Shared;
using Banderas.Domain.ValueObjects;
using FluentValidation;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// The Name, description and tag rules for <c>/api/v1</c> flag definitions: the Domain rules
/// (<see cref="FlagName"/>, <see cref="FlagDescription"/>, <see cref="FlagTags"/>) applied to the value
/// <see cref="InputSanitizer.Clean"/> produces, which is what the service stores. Shared by the create and
/// update validators.
/// </summary>
internal static class FlagMetadataRules
{
    /// <summary>A valid Flag Name (<see cref="FlagName"/>) after cleaning.</summary>
    public static IRuleBuilderOptions<T, string> ValidFlagName<T>(
        this IRuleBuilder<T, string> rule
    ) =>
        rule.Must(name => FlagName.IsValid(InputSanitizer.Clean(name)))
            .WithMessage($"Flag Name must be 1–{FlagName.MaxLength} characters and not blank.");

    /// <summary>
    /// At most <see cref="FlagDescription.MaxLength"/> characters after cleaning. Null passes.
    /// </summary>
    public static IRuleBuilderOptions<T, string?> ValidDescription<T>(
        this IRuleBuilder<T, string?> rule
    ) =>
        rule.Must(description =>
                FlagDescription.IsValid(
                    FlagDescription.Normalize(InputSanitizer.Clean(description))
                )
            )
            .WithMessage(FlagValidationMessage.DescriptionTooLong.Message);

    /// <summary>
    /// At most <see cref="FlagTags.MaxCount"/> tags once cleaned and normalized, so duplicates count once.
    /// Null passes.
    /// </summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<string>?> ValidTagCount<T>(
        this IRuleBuilder<T, IReadOnlyList<string>?> rule
    ) =>
        rule.Must(tags =>
                tags is null
                || FlagTags.Normalize(InputSanitizer.CleanCollection(tags)).Count
                    <= FlagTags.MaxCount
            )
            .WithMessage(FlagValidationMessage.TagsTooMany.Message);

    /// <summary>
    /// Each tag at most <see cref="FlagTags.MaxLength"/> characters after cleaning, and matching
    /// <see cref="FlagTags.Pattern"/> once cleaned and normalized.
    /// </summary>
    public static IRuleBuilderOptions<T, string> ValidTag<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(tag => (InputSanitizer.Clean(tag)?.Length ?? 0) <= FlagTags.MaxLength)
            .WithMessage(FlagValidationMessage.TagTooLong.Message)
            .Must(tag =>
                FlagTags.HasValidCharacters(
                    FlagTags.NormalizeTag(InputSanitizer.Clean(tag) ?? string.Empty)
                )
            )
            .WithMessage(FlagValidationMessage.TagInvalidCharacters.Message);
}
