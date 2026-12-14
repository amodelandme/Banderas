using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Banderas.Evaluation;

/// <summary>
/// How a Flag that is on picks a Variation in one Environment: a self-describing JSON document with a
/// <c>type</c> discriminator. The field names are part of the contract that the server and the SDK share.
/// </summary>
/// <remarks>
/// Parse rollouts with <see cref="Parse(string?)"/>, which also validates them. Deserializing them any other way
/// skips the validation.
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(EveryoneRollout), "everyone")]
[JsonDerivedType(typeof(PercentageRollout), "percentage")]
[JsonDerivedType(typeof(RolesRollout), "roles")]
public abstract record Rollout
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        // Set so KnownFieldsByType can read the contract's field names from the same metadata.
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        // Postgres jsonb reorders keys, so "type" may not come first.
        AllowOutOfOrderMetadataProperties = true,
        // A missing field is an error, not a silent 0 or null.
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        // A field the type doesn't define is an error, not skipped (ADR-0013): a reader that skipped a newer
        // field that changes the outcome would serve the wrong Variation without an error.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private protected Rollout() { }

    /// <summary>
    /// Every field that names a Variation this rollout can serve, with its path, in document order. Each key
    /// must be in the Flag's menu.
    /// </summary>
    [JsonIgnore]
    public abstract IReadOnlyList<VariationReference> VariationReferences { get; }

    /// <summary>Every Variation key this rollout can serve, once each: the keys of <see cref="VariationReferences"/>.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> VariationKeys =>
        [
            .. VariationReferences
                .Select(reference => reference.Key)
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>
    /// Parses and validates a rollout document: structure, known <c>type</c>, required fields, no field the
    /// type doesn't define (ADR-0013), ranges, non-empty roles, and a percentage from 0 to 100 with at most two
    /// decimal places. Field names are case-sensitive. Never throws.
    /// </summary>
    /// <param name="json">The rollout document as JSON text.</param>
    public static RolloutParseResult Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return RolloutParseResult.Invalid("The rollout is missing.");
        }

        Rollout? rollout;
        try
        {
            rollout = JsonSerializer.Deserialize<Rollout>(json, SerializerOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // NotSupportedException: no "type", so System.Text.Json tries to create the abstract base type.
            // The parser's own message names .NET types, so the document is described in contract terms.
            return RolloutParseResult.Invalid(DescribeMalformed(json, (ex as JsonException)?.Path));
        }

        if (rollout is null)
        {
            return RolloutParseResult.Invalid("The rollout is null.");
        }

        List<string> errors = [.. rollout.Validate()];
        return errors.Count == 0
            ? RolloutParseResult.Valid(rollout)
            : RolloutParseResult.Invalid(errors);
    }

    /// <summary>
    /// Parses and validates a rollout document (see <see cref="Parse(string?)"/>), then checks that every
    /// Variation it serves is in <paramref name="variationKeys"/>, the Flag's menu.
    /// </summary>
    public static RolloutParseResult Parse(string? json, IEnumerable<string> variationKeys)
    {
        ArgumentNullException.ThrowIfNull(variationKeys);

        RolloutParseResult result = Parse(json);
        if (result.Rollout is null)
        {
            return result;
        }

        IReadOnlyList<string> errors = result.Rollout.CheckMenu(variationKeys);
        return errors.Count == 0 ? result : RolloutParseResult.Invalid(errors);
    }

    /// <summary>
    /// Why this rollout can't be stored for a Flag whose menu is <paramref name="variationKeys"/>: one reason
    /// for each Variation it serves that isn't in the menu (exact, case-sensitive). Empty when every one is.
    /// </summary>
    public IReadOnlyList<string> CheckMenu(IEnumerable<string> variationKeys)
    {
        ArgumentNullException.ThrowIfNull(variationKeys);

        HashSet<string> menu = new(variationKeys, StringComparer.Ordinal);
        return
        [
            .. VariationKeys
                .Where(key => !menu.Contains(key))
                .Select(key =>
                    $"The rollout serves Variation '{key}', which isn't in the Flag's menu."
                ),
        ];
    }

    /// <summary>Serializes this rollout as a JSON document with its <c>type</c> discriminator.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

    private protected abstract IEnumerable<string> Validate();

    /// <summary>The fields each rollout type needs, as the contract names them.</summary>
    private static readonly Dictionary<string, string> FieldsByType = new(StringComparer.Ordinal)
    {
        ["everyone"] = "'variation' (a string)",
        ["percentage"] =
            "'percentage' (a number from 0 to 100), 'variation' and 'otherwise' (strings)",
        ["roles"] = "'roles' (an array of strings), 'variation' and 'otherwise' (strings)",
    };

    /// <summary>
    /// The fields each rollout type defines, <c>type</c> included, keyed by its <c>type</c>: read from the
    /// serializer's own metadata, so they can't drift from the records. Must stay declared after
    /// <see cref="SerializerOptions"/>, because static fields are initialized in source order.
    /// </summary>
    private static readonly Dictionary<string, HashSet<string>> KnownFieldsByType =
        SerializerOptions
            .GetTypeInfo(typeof(Rollout))
            .PolymorphismOptions!.DerivedTypes.ToDictionary(
                derived => (string)derived.TypeDiscriminator!,
                derived => new HashSet<string>(
                    SerializerOptions
                        .GetTypeInfo(derived.DerivedType)
                        .Properties.Select(property => property.Name)
                        .Append("type"),
                    StringComparer.Ordinal
                ),
                StringComparer.Ordinal
            );

    /// <summary>
    /// Why a document the parser rejected isn't a rollout, without the parser's .NET type names: each field
    /// its type doesn't define, once each in document order, or else the one structural problem.
    /// </summary>
    private static string[] DescribeMalformed(string json, string? path)
    {
        const string TypeRequired =
            "The rollout needs a 'type' of 'everyone', 'percentage' or 'roles'.";

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ["The rollout must be a JSON object."];
            }

            if (
                !root.TryGetProperty("type", out JsonElement type)
                || type.ValueKind != JsonValueKind.String
                || !KnownFieldsByType.TryGetValue(type.GetString()!, out HashSet<string>? known)
                || !FieldsByType.TryGetValue(type.GetString()!, out string? fields)
            )
            {
                return [TypeRequired];
            }

            string typeName = type.GetString()!;
            string[] unknown =
            [
                .. root.EnumerateObject()
                    .Select(property => property.Name)
                    .Where(name => !known.Contains(name))
                    .Distinct(StringComparer.Ordinal)
                    .Select(name => $"'{name}' isn't a field of a '{typeName}' rollout."),
            ];
            if (unknown.Length > 0)
            {
                return unknown;
            }

            string at = path is null or "$" ? string.Empty : $" Check {path}.";
            return [$"A '{typeName}' rollout needs {fields}, none of them null.{at}"];
        }
        catch (JsonException)
        {
            return ["The rollout isn't valid JSON."];
        }
    }

    /// <summary>Validates the <c>variation</c> and <c>otherwise</c> fields of a two-way rollout.</summary>
    private protected static IEnumerable<string> ValidateVariations(
        string? variation,
        string? otherwise
    ) =>
        ValidateVariation(variation, "variation").Concat(ValidateVariation(otherwise, "otherwise"));

    private protected static IEnumerable<string> ValidateVariation(string? key, string field)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            yield return $"'{field}' must name a Variation.";
        }
    }
}

/// <summary>Serves one Variation to everyone. Reason Default.</summary>
/// <param name="Variation">The Variation served.</param>
public sealed record EveryoneRollout([property: JsonPropertyName("variation")] string Variation)
    : Rollout
{
    /// <inheritdoc/>
    [JsonIgnore] // Not inherited from the base declaration.
    public override IReadOnlyList<VariationReference> VariationReferences =>
        [new("variation", Variation)];

    private protected override IEnumerable<string> Validate() =>
        ValidateVariation(Variation, "variation");
}

/// <summary>
/// Serves <paramref name="Variation"/> to users whose Bucket is below <c>percentage × 100</c>, and
/// <paramref name="Otherwise"/> to everyone else. Reason Split either way. Needs a user ID.
/// </summary>
/// <param name="Percentage">From 0 to 100, with at most two decimal places.</param>
/// <param name="Variation">The Variation served to users the rollout includes.</param>
/// <param name="Otherwise">The Variation served to everyone else.</param>
public sealed record PercentageRollout(
    [property: JsonPropertyName("percentage")] decimal Percentage,
    [property: JsonPropertyName("variation")] string Variation,
    [property: JsonPropertyName("otherwise")] string Otherwise
) : Rollout
{
    /// <summary>The highest percentage.</summary>
    public const decimal MaxPercentage = 100m;

    /// <inheritdoc/>
    [JsonIgnore] // Not inherited from the base declaration.
    public override IReadOnlyList<VariationReference> VariationReferences =>
        [new("variation", Variation), new("otherwise", Otherwise)];

    private protected override IEnumerable<string> Validate()
    {
        if (Percentage is < 0m or > MaxPercentage)
        {
            yield return $"'percentage' must be from 0 to 100, but it is {Percentage}.";
        }
        else if (decimal.Round(Percentage, 2) != Percentage)
        {
            yield return $"'percentage' allows at most two decimal places, but it is {Percentage}.";
        }

        foreach (string error in ValidateVariations(Variation, Otherwise))
        {
            yield return error;
        }
    }
}

/// <summary>
/// Serves <paramref name="Variation"/> to users who have any of <paramref name="Roles"/> (ASCII
/// case-insensitive: see <see cref="Matches"/>),
/// with Reason Targeting Match, and <paramref name="Otherwise"/> to everyone else, with Reason Default.
/// </summary>
/// <param name="Roles">The roles that match. Not empty.</param>
/// <param name="Variation">The Variation served to users with a listed role.</param>
/// <param name="Otherwise">The Variation served to everyone else.</param>
public sealed record RolesRollout(
    [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles,
    [property: JsonPropertyName("variation")] string Variation,
    [property: JsonPropertyName("otherwise")] string Otherwise
) : Rollout
{
    /// <inheritdoc/>
    [JsonIgnore] // Not inherited from the base declaration.
    public override IReadOnlyList<VariationReference> VariationReferences =>
        [new("variation", Variation), new("otherwise", Otherwise)];

    /// <summary>
    /// Whether any of the user's roles is listed. ASCII case-insensitive, and otherwise exact: <c>A–Z</c>
    /// equals <c>a–z</c>, and every other character, <c>É</c> and <c>é</c> included, must be the same, so every
    /// SDK language reproduces the match without its own Unicode case tables.
    /// </summary>
    public bool Matches(IEnumerable<string> userRoles)
    {
        ArgumentNullException.ThrowIfNull(userRoles);
        return userRoles.Any(role =>
            role is not null && Roles.Any(listed => AsciiEqualsIgnoreCase(listed, role))
        );
    }

    /// <summary>
    /// Ordinal equality that also treats each ASCII letter as equal to its other case. Not
    /// <see cref="StringComparer.OrdinalIgnoreCase"/>, which folds non-ASCII letters too, nor
    /// <see cref="System.Text.Ascii.EqualsIgnoreCase(ReadOnlySpan{char}, ReadOnlySpan{char})"/>, which is
    /// false for any non-ASCII text, even identical text.
    /// </summary>
    private static bool AsciiEqualsIgnoreCase(string left, string right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i] && FoldAscii(left[i]) != FoldAscii(right[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static char FoldAscii(char c) => c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;

    private protected override IEnumerable<string> Validate()
    {
        if (Roles is null || Roles.Count == 0)
        {
            yield return "'roles' must list at least one role.";
        }
        else if (Roles.Any(string.IsNullOrWhiteSpace))
        {
            yield return "'roles' can't contain an empty role.";
        }

        foreach (string error in ValidateVariations(Variation, Otherwise))
        {
            yield return error;
        }
    }
}

/// <summary>One field of a rollout that names a Variation.</summary>
/// <param name="Path">
/// Where the field is, relative to the rollout, in <see cref="JsonException.Path"/> style without the
/// leading <c>$.</c>: <c>variation</c>, <c>otherwise</c>, and later paths such as <c>splits[1].variation</c>.
/// </param>
/// <param name="Key">The Variation key the field holds.</param>
public sealed record VariationReference(string Path, string Key);

/// <summary>The outcome of <see cref="Rollout.Parse(string?)"/>: a valid rollout, or the reasons it is invalid.</summary>
/// <param name="Rollout">The parsed rollout, or <see langword="null"/> when it is invalid.</param>
/// <param name="Errors">Why the rollout is invalid. Empty when it is valid.</param>
public sealed record RolloutParseResult(Rollout? Rollout, IReadOnlyList<string> Errors)
{
    /// <summary>Whether the rollout is valid.</summary>
    public bool IsValid => Rollout is not null;

    internal static RolloutParseResult Valid(Rollout rollout) => new(rollout, []);

    internal static RolloutParseResult Invalid(string error) => new(null, [error]);

    internal static RolloutParseResult Invalid(IReadOnlyList<string> errors) => new(null, errors);
}
