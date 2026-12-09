using System.Text.RegularExpressions;
using Banderas.Api.Shared;
using Banderas.Domain.ValueObjects;
using FluentValidation;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// The Name, description and tag rules for <c>/api/v1</c> flag definitions, checked on the value
/// <see cref="InputSanitizer.Clean"/> produces, which is what the service stores. Shared by the create and
/// update validators.
/// </summary>
internal static partial class FlagMetadataRules
{
    public const int MaxDescriptionLength = 500;
    public const int MaxTagCount = 20;
    public const int MaxTagLength = 50;

    [GeneratedRegex(@"^[a-z0-9\-_]+$")]
    private static partial Regex TagPattern();

    /// <summary>A valid Flag Name (<see cref="FlagName"/>) after cleaning.</summary>
    public static IRuleBuilderOptions<T, string> ValidFlagName<T>(
        this IRuleBuilder<T, string> rule
    ) =>
        rule.Must(name => FlagName.IsValid(InputSanitizer.Clean(name)))
            .WithMessage($"Flag Name must be 1–{FlagName.MaxLength} characters and not blank.");

    /// <summary>At most <see cref="MaxDescriptionLength"/> characters after cleaning. Null passes.</summary>
    public static IRuleBuilderOptions<T, string?> ValidDescription<T>(
        this IRuleBuilder<T, string?> rule
    ) =>
        rule.Must(description =>
                (InputSanitizer.Clean(description)?.Length ?? 0) <= MaxDescriptionLength
            )
            .WithMessage(FlagValidationMessage.DescriptionTooLong.Message);

    /// <summary>At most <see cref="MaxTagCount"/> tags. Null passes.</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<string>?> ValidTagCount<T>(
        this IRuleBuilder<T, IReadOnlyList<string>?> rule
    ) =>
        rule.Must(tags => tags is null || tags.Count <= MaxTagCount)
            .WithMessage(FlagValidationMessage.TagsTooMany.Message);

    /// <summary>
    /// Each tag at most <see cref="MaxTagLength"/> characters after cleaning, and matching the tag pattern once
    /// cleaned and lowercased.
    /// </summary>
    public static IRuleBuilderOptions<T, string> ValidTag<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(tag => (InputSanitizer.Clean(tag)?.Length ?? 0) <= MaxTagLength)
            .WithMessage(FlagValidationMessage.TagTooLong.Message)
            .Must(tag =>
                TagPattern().IsMatch((InputSanitizer.Clean(tag) ?? string.Empty).ToLowerInvariant())
            )
            .WithMessage(FlagValidationMessage.TagInvalidCharacters.Message);
}
