using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace Banderas.Evaluation;

/// <summary>
/// Who a Flag is evaluated for. The engine uses every value exactly as given: it never trims,
/// cleans or changes case, so the server and every SDK hash identical bytes.
/// </summary>
/// <param name="UserId">The user ID (the OpenFeature targeting key). A Split needs a non-empty one.</param>
/// <param name="Roles">The user's roles. A <c>roles</c> Condition matches them ASCII case-insensitively.</param>
public sealed record EvaluationContext(string? UserId, IReadOnlyList<string>? Roles = null)
{
    private static readonly IReadOnlyDictionary<string, AttributeValue> NoAttributes =
        FrozenDictionary<string, AttributeValue>.Empty;

    /// <summary>The roles, never <see langword="null"/>.</summary>
    public IReadOnlyList<string> Roles { get; init; } = Roles ?? [];

    /// <summary>
    /// The user's other Attributes, by name: a string, a number or a boolean each. Never
    /// <see langword="null"/>. Names are matched ordinally and case-sensitively, whatever comparer the given
    /// dictionary uses, and the map is an immutable copy. A name that is absent, or whose value is <see langword="null"/>, is a missing Attribute.
    /// <c>userId</c> and <c>roles</c> here are ignored: Conditions on them read <see cref="UserId"/> and
    /// <see cref="Roles"/>.
    /// </summary>
    [AllowNull]
    public IReadOnlyDictionary<string, AttributeValue> Attributes
    {
        get;
        init =>
            field =
                value is null || value.Count == 0
                    ? NoAttributes
                    : value.ToFrozenDictionary(StringComparer.Ordinal);
    } = NoAttributes;
}
