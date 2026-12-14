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
[JsonDerivedType(typeof(RulesRollout), "rules")]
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
    /// format doesn't define anywhere in the document (ADR-0013), ranges, non-empty roles, a percentage from 0
    /// to 100 with at most two decimal places, and each Rule's Attributes, operators and values. Field names are
    /// case-sensitive. Never throws, and enforces no size or count limit: those belong to the writer.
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

        List<RolloutError> errors = [.. rollout.Validate()];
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

        IReadOnlyList<RolloutError> errors = result.Rollout.CheckMenu(variationKeys);
        return errors.Count == 0 ? result : RolloutParseResult.Invalid(errors);
    }

    /// <summary>
    /// Why this rollout can't be stored for a Flag whose menu is <paramref name="variationKeys"/>: one error
    /// for each field that serves a Variation not in the menu (exact, case-sensitive), naming the field. Empty
    /// when every one is. Only a <c>rules</c> rollout puts the field's path in <see cref="RolloutError.Path"/>:
    /// the older types report every error at the root until they are removed (#160).
    /// </summary>
    public IReadOnlyList<RolloutError> CheckMenu(IEnumerable<string> variationKeys)
    {
        ArgumentNullException.ThrowIfNull(variationKeys);

        HashSet<string> menu = new(variationKeys, StringComparer.Ordinal);
        return
        [
            .. VariationReferences
                .Where(reference => !menu.Contains(reference.Key))
                .Select(reference => new RolloutError(
                    ReportsFieldPaths ? reference.Path : string.Empty,
                    $"'{reference.Path}' serves Variation '{reference.Key}', which isn't in the Flag's menu."
                )),
        ];
    }

    /// <summary>Whether this type's errors carry the field's path (<c>rules</c>) or stay at the root.</summary>
    private protected virtual bool ReportsFieldPaths => false;

    /// <summary>Serializes this rollout as a JSON document with its <c>type</c> discriminator.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

    private protected abstract IEnumerable<RolloutError> Validate();

    /// <summary>The <c>type</c> of the rollout format that reports field errors at their path.</summary>
    private const string RulesType = "rules";

    /// <summary>The fields each rollout type needs, as the contract names them.</summary>
    private static readonly Dictionary<string, string> FieldsByType = new(StringComparer.Ordinal)
    {
        [RulesType] =
            "'rules' (an array of Rules) and 'fallthrough' (an object with a 'variation' or a 'split')",
        ["everyone"] = "'variation' (a string)",
        ["percentage"] =
            "'percentage' (a number from 0 to 100), 'variation' and 'otherwise' (strings)",
        ["roles"] = "'roles' (an array of strings), 'variation' and 'otherwise' (strings)",
    };

    /// <summary>
    /// The .NET type behind each rollout <c>type</c>, read from the serializer's own metadata, so it can't drift
    /// from the records. Must stay declared after <see cref="SerializerOptions"/>, because static fields are
    /// initialized in source order.
    /// </summary>
    private static readonly Dictionary<string, Type> TypesByDiscriminator = SerializerOptions
        .GetTypeInfo(typeof(Rollout))
        .PolymorphismOptions!.DerivedTypes.ToDictionary(
            derived => (string)derived.TypeDiscriminator!,
            derived => derived.DerivedType,
            StringComparer.Ordinal
        );

    /// <summary>
    /// Why a document the parser rejected isn't a rollout, without the parser's .NET type names: each field
    /// the format doesn't define, anywhere in the document, once each in document order; or else the one
    /// structural problem, at the path where the parser stopped. Only a <c>rules</c> rollout reports paths:
    /// the older types report at the root, as they always have, until they are removed (#160).
    /// </summary>
    private static RolloutError[] DescribeMalformed(string json, string? path)
    {
        const string TypeRequired =
            "The rollout needs a 'type' of 'rules', 'everyone', 'percentage' or 'roles'.";

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return [new(string.Empty, "The rollout must be a JSON object.")];
            }

            if (
                !root.TryGetProperty("type", out JsonElement type)
                || type.ValueKind != JsonValueKind.String
                || !TypesByDiscriminator.TryGetValue(type.GetString()!, out Type? rolloutType)
                || !FieldsByType.TryGetValue(type.GetString()!, out string? fields)
            )
            {
                return [new(string.Empty, TypeRequired)];
            }

            string typeName = type.GetString()!;
            bool reportsPaths = typeName == RulesType;
            RolloutError[] unknown =
            [
                .. UnknownFields(root, rolloutType, string.Empty)
                    .DistinctBy(field => field.Path, StringComparer.Ordinal)
                    .Select(field =>
                        field.Parent.Length == 0
                            ? new RolloutError(
                                reportsPaths ? field.Path : string.Empty,
                                $"'{field.Path}' isn't a field of a '{typeName}' rollout."
                            )
                            : new RolloutError(
                                field.Path,
                                $"'{field.Name}' isn't a field of '{field.Parent}'."
                            )
                    ),
            ];
            if (unknown.Length > 0)
            {
                return unknown;
            }

            string relative = Relative(path);
            if (reportsPaths && relative.Length > 0)
            {
                return
                [
                    new(
                        relative,
                        $"'{relative}' is missing a required field, is null, or holds a value of the wrong type."
                    ),
                ];
            }

            string at = relative.Length == 0 ? string.Empty : $" Check {path}.";
            return
            [
                new(string.Empty, $"A '{typeName}' rollout needs {fields}, none of them null.{at}"),
            ];
        }
        catch (JsonException)
        {
            return [new(string.Empty, "The rollout isn't valid JSON.")];
        }
    }

    /// <summary>A field the format doesn't define: its name, the path of the object holding it, and its own path.</summary>
    private sealed record UnknownField(string Name, string Parent, string Path);

    /// <summary>
    /// Every field in <paramref name="element"/> that <paramref name="type"/> doesn't define, recursively, read
    /// from the serializer's metadata. At the root, <c>type</c> is the discriminator, so it is always known.
    /// </summary>
    private static IEnumerable<UnknownField> UnknownFields(
        JsonElement element,
        Type type,
        string path
    )
    {
        JsonTypeInfo info = SerializerOptions.GetTypeInfo(type);
        if (info.Kind == JsonTypeInfoKind.Enumerable && element.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in element.EnumerateArray())
            {
                foreach (
                    UnknownField field in UnknownFields(item, info.ElementType!, $"{path}[{index}]")
                )
                {
                    yield return field;
                }

                index++;
            }
        }
        else if (info.Kind == JsonTypeInfoKind.Object && element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                string child = path.Length == 0 ? property.Name : $"{path}.{property.Name}";
                JsonPropertyInfo? known = info.Properties.FirstOrDefault(p =>
                    p.Name == property.Name
                );
                if (known is not null)
                {
                    foreach (
                        UnknownField field in UnknownFields(
                            property.Value,
                            known.PropertyType,
                            child
                        )
                    )
                    {
                        yield return field;
                    }
                }
                else if (path.Length > 0 || property.Name != "type")
                {
                    yield return new UnknownField(property.Name, path, child);
                }
            }
        }
    }

    /// <summary>
    /// A <see cref="JsonException.Path"/> relative to the rollout: <c>$</c> → empty, <c>$.rules[0]</c> →
    /// <c>rules[0]</c>, and <c>$['a b']</c> → <c>['a b']</c>.
    /// </summary>
    private static string Relative(string? path) =>
        path is null ? string.Empty : path.TrimStart('$').TrimStart('.');

    /// <summary>Validates the <c>variation</c> and <c>otherwise</c> fields of a two-way rollout.</summary>
    private protected static IEnumerable<RolloutError> ValidateVariations(
        string? variation,
        string? otherwise
    ) =>
        ValidateVariation(variation, "variation").Concat(ValidateVariation(otherwise, "otherwise"));

    private protected static IEnumerable<RolloutError> ValidateVariation(string? key, string field)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            yield return RolloutError.AtRoot($"'{field}' must name a Variation.");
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

    private protected override IEnumerable<RolloutError> Validate() =>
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

    private protected override IEnumerable<RolloutError> Validate()
    {
        if (Percentage is < 0m or > MaxPercentage)
        {
            yield return RolloutError.AtRoot(
                $"'percentage' must be from 0 to 100, but it is {Percentage}."
            );
        }
        else if (decimal.Round(Percentage, 2) != Percentage)
        {
            yield return RolloutError.AtRoot(
                $"'percentage' allows at most two decimal places, but it is {Percentage}."
            );
        }

        foreach (RolloutError error in ValidateVariations(Variation, Otherwise))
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
    /// Whether any of the user's roles is listed. ASCII case-insensitive, and otherwise exact (see
    /// <see cref="AsciiCase.Equal"/>).
    /// </summary>
    public bool Matches(IEnumerable<string> userRoles)
    {
        ArgumentNullException.ThrowIfNull(userRoles);
        return userRoles.Any(role =>
            role is not null && Roles.Any(listed => AsciiCase.Equal(listed, role))
        );
    }

    private protected override IEnumerable<RolloutError> Validate()
    {
        if (Roles is null || Roles.Count == 0)
        {
            yield return RolloutError.AtRoot("'roles' must list at least one role.");
        }
        else if (Roles.Any(string.IsNullOrWhiteSpace))
        {
            yield return RolloutError.AtRoot("'roles' can't contain an empty role.");
        }

        foreach (RolloutError error in ValidateVariations(Variation, Otherwise))
        {
            yield return error;
        }
    }
}

/// <summary>One field of a rollout that names a Variation.</summary>
/// <param name="Path">
/// Where the field is, relative to the rollout, in <see cref="JsonException.Path"/> style without the
/// leading <c>$.</c>: <c>variation</c>, <c>otherwise</c>, <c>rules[1].serve.variation</c> or
/// <c>fallthrough.variation</c>.
/// </param>
/// <param name="Key">The Variation key the field holds.</param>
public sealed record VariationReference(string Path, string Key);

/// <summary>Why a rollout is invalid, and where.</summary>
/// <param name="Path">
/// The field at fault, relative to the rollout, in the same style as <see cref="VariationReference.Path"/>:
/// <c>rules[2].conditions[0].values</c>. Empty for the document as a whole, and for every error of the older
/// rollout types.
/// </param>
/// <param name="Message">A human-readable explanation in the contract's terms. Never a .NET type name.</param>
public sealed record RolloutError(string Path, string Message)
{
    internal static RolloutError AtRoot(string message) => new(string.Empty, message);
}

/// <summary>The outcome of <see cref="Rollout.Parse(string?)"/>: a valid rollout, or the reasons it is invalid.</summary>
/// <param name="Rollout">The parsed rollout, or <see langword="null"/> when it is invalid.</param>
/// <param name="FieldErrors">Why the rollout is invalid, each with its field's path. Empty when it is valid.</param>
public sealed record RolloutParseResult(Rollout? Rollout, IReadOnlyList<RolloutError> FieldErrors)
{
    /// <summary>Whether the rollout is valid.</summary>
    public bool IsValid => Rollout is not null;

    /// <summary>The messages of <see cref="FieldErrors"/>, in order.</summary>
    public IReadOnlyList<string> Errors => [.. FieldErrors.Select(error => error.Message)];

    internal static RolloutParseResult Valid(Rollout rollout) => new(rollout, []);

    internal static RolloutParseResult Invalid(string error) =>
        new(null, [RolloutError.AtRoot(error)]);

    internal static RolloutParseResult Invalid(IReadOnlyList<RolloutError> errors) =>
        new(null, errors);
}
