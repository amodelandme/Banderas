using Banderas.Domain.ValueObjects;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// Strongly-typed validation messages for the flag definition description and tag rules
/// (<see cref="FlagMetadataRules"/>). Using a <c>readonly record struct</c> groups related messages
/// into a single type-safe unit with zero heap allocation.
/// </summary>
public readonly record struct FlagValidationMessage(string Message)
{
    public static FlagValidationMessage DescriptionTooLong =>
        new($"Description must not exceed {FlagDescription.MaxLength} characters.");

    public static FlagValidationMessage TagsTooMany =>
        new($"Tags may not contain more than {FlagTags.MaxCount} entries.");

    public static FlagValidationMessage TagTooLong =>
        new($"Each tag must not exceed {FlagTags.MaxLength} characters.");

    public static FlagValidationMessage TagInvalidCharacters =>
        new("Tags may only contain lowercase letters, numbers, hyphens, and underscores.");
}
