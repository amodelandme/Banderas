using Banderas.Api.Features.Flags;
using FluentValidation.Results;
using Shouldly;

namespace Banderas.Tests.Features.Flags;

/// <summary>
/// The description and tag rules (<c>FlagMetadataRules</c>) on <see cref="CreateFlagDefinitionRequest"/>
/// and <see cref="UpdateFlagDefinitionRequest"/>. Both validators share the rules, so each case runs
/// against both.
/// </summary>
[Trait("Category", "Unit")]
public sealed class FlagDefinitionMetadataValidatorTests
{
    private static readonly IReadOnlyList<VariationRequest> Menu =
    [
        new("off", "Boolean", "false"),
        new("on", "Boolean", "true"),
    ];

    public enum Operation
    {
        Create,
        Update,
    }

    private static Task<ValidationResult> ValidateAsync(
        Operation operation,
        string? description = null,
        IReadOnlyList<string>? tags = null
    ) =>
        operation == Operation.Create
            ? new CreateFlagDefinitionRequestValidator().ValidateAsync(
                new CreateFlagDefinitionRequest("flag-key", "Flag name", description, tags, Menu)
            )
            : new UpdateFlagDefinitionRequestValidator().ValidateAsync(
                new UpdateFlagDefinitionRequest("Flag name", description, tags)
            );

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Description_At500Chars_IsValidAsync(Operation operation)
    {
        ValidationResult result = await ValidateAsync(operation, description: new string('a', 500));

        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Description_Over500Chars_IsInvalidAsync(Operation operation)
    {
        ValidationResult result = await ValidateAsync(operation, description: new string('a', 501));

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "Description");
    }

    [Theory]
    [InlineData(Operation.Create, null)]
    [InlineData(Operation.Create, "")]
    [InlineData(Operation.Update, null)]
    [InlineData(Operation.Update, "")]
    public async Task Description_NullOrEmpty_IsValidAsync(Operation operation, string? description)
    {
        ValidationResult result = await ValidateAsync(operation, description: description);

        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Tags_20Entries_IsValidAsync(Operation operation)
    {
        ValidationResult result = await ValidateAsync(
            operation,
            tags: [.. Enumerable.Range(1, 20).Select(i => $"tag-{i}")]
        );

        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Tags_21Entries_IsInvalidAsync(Operation operation)
    {
        ValidationResult result = await ValidateAsync(
            operation,
            tags: [.. Enumerable.Range(1, 21).Select(i => $"tag-{i}")]
        );

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "Tags");
    }

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Tags_21EntriesThatNormalizeTo20_IsValidAsync(Operation operation)
    {
        // "tag-1" and " TAG-1 " are one tag once cleaned and lowercased.
        ValidationResult result = await ValidateAsync(
            operation,
            tags: [.. Enumerable.Range(1, 20).Select(i => $"tag-{i}"), " TAG-1 "]
        );

        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Tags_NullOrEmpty_IsValidAsync(Operation operation)
    {
        (await ValidateAsync(operation, tags: null)).IsValid.ShouldBeTrue();
        (await ValidateAsync(operation, tags: [])).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Operation.Create)]
    [InlineData(Operation.Update)]
    public async Task Tag_Over50Chars_IsInvalidAsync(Operation operation)
    {
        ValidationResult result = await ValidateAsync(operation, tags: [new string('a', 51)]);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e =>
            e.PropertyName.StartsWith("Tags", StringComparison.Ordinal)
        );
    }

    [Theory]
    [InlineData(Operation.Create, "Bad Tag!")]
    [InlineData(Operation.Create, "space inside")]
    [InlineData(Operation.Create, "tag.with.dots")]
    [InlineData(Operation.Create, "tag/slash")]
    [InlineData(Operation.Update, "Bad Tag!")]
    [InlineData(Operation.Update, "tag.with.dots")]
    public async Task Tag_OutsideTheCharacterClass_IsInvalidAsync(Operation operation, string tag)
    {
        ValidationResult result = await ValidateAsync(operation, tags: [tag]);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e =>
            e.PropertyName.StartsWith("Tags", StringComparison.Ordinal)
        );
    }

    [Theory]
    [InlineData(Operation.Create, "checkout")]
    [InlineData(Operation.Create, "Checkout")]
    [InlineData(Operation.Create, " checkout ")]
    [InlineData(Operation.Create, "CHECKOUT")]
    [InlineData(Operation.Create, "release-q2")]
    [InlineData(Operation.Create, "team_alpha")]
    [InlineData(Operation.Update, "Checkout")]
    [InlineData(Operation.Update, " checkout ")]
    public async Task Tag_ValidOnceNormalized_IsValidAsync(Operation operation, string tag)
    {
        ValidationResult result = await ValidateAsync(operation, tags: [tag]);

        result.IsValid.ShouldBeTrue();
    }
}
