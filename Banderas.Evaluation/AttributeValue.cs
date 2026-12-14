using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Banderas.Evaluation;

/// <summary>The type of an <see cref="AttributeValue"/>. There is no coercion between them.</summary>
/// <remarks>CA1720 is suppressed, as for <see cref="VariationKind"/>: the names are the JSON types they stand for.</remarks>
[SuppressMessage(
    "Naming",
    "CA1720:Identifier contains type name",
    Justification = "The names are the JSON value types of the rules format."
)]
public enum AttributeValueKind
{
    /// <summary>A string, compared ordinally and case-sensitively.</summary>
    String,

    /// <summary>A number, compared as an exact <see cref="decimal"/>: <c>0.3</c> equals <c>0.30</c>.</summary>
    Number,

    /// <summary><see langword="true"/> or <see langword="false"/>.</summary>
    Boolean,
}

/// <summary>
/// One value of an Attribute, in a user's context or in a Condition: a string, a number or a boolean
/// (<c>rules-format.md</c>). Two values are equal only when they have the same <see cref="Kind"/> and the same
/// value: the string <c>"40"</c> never equals the number <c>40</c>, and numbers compare as decimals, so
/// <c>0.3</c> equals <c>0.30</c>.
/// </summary>
/// <remarks>
/// In JSON it is a plain string, number or boolean. Reading <c>null</c> gives a <see langword="null"/>
/// reference; reading an array, an object, or a number a <see cref="decimal"/> can't hold exactly (too large,
/// or with more significant digits than it keeps, so that it would be rounded) is a
/// <see cref="JsonException"/>.
/// </remarks>
[JsonConverter(typeof(AttributeValueJsonConverter))]
public sealed class AttributeValue : IEquatable<AttributeValue>
{
    private readonly string? _string;
    private readonly decimal _number;
    private readonly bool _boolean;

    private AttributeValue(
        AttributeValueKind kind,
        string? text = null,
        decimal number = 0m,
        bool boolean = false
    )
    {
        Kind = kind;
        _string = text;
        _number = number;
        _boolean = boolean;
    }

    /// <summary>Whether this is a string, a number or a boolean.</summary>
    public AttributeValueKind Kind { get; }

    /// <summary>The string, or <see langword="null"/> when <see cref="Kind"/> isn't <see cref="AttributeValueKind.String"/>.</summary>
    public string? StringValue => _string;

    /// <summary>The number, or <see langword="null"/> when <see cref="Kind"/> isn't <see cref="AttributeValueKind.Number"/>.</summary>
    public decimal? NumberValue => Kind == AttributeValueKind.Number ? _number : null;

    /// <summary>The boolean, or <see langword="null"/> when <see cref="Kind"/> isn't <see cref="AttributeValueKind.Boolean"/>.</summary>
    public bool? BooleanValue => Kind == AttributeValueKind.Boolean ? _boolean : null;

    /// <summary>A string value, used exactly as given.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static AttributeValue FromString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(AttributeValueKind.String, text: value);
    }

    /// <summary>A number value.</summary>
    public static AttributeValue FromDecimal(decimal value) =>
        new(AttributeValueKind.Number, number: value);

    /// <summary>A boolean value.</summary>
    public static AttributeValue FromBoolean(bool value) =>
        new(AttributeValueKind.Boolean, boolean: value);

    /// <summary>
    /// Reads a JSON value as an Attribute value: a string, a number a <see cref="decimal"/> holds exactly, or a
    /// boolean. <see langword="false"/> for anything else: <c>null</c>, an array, an object, or a number that
    /// is too large or would be rounded (<c>1e-30</c>, <c>0.10000000000000000000000000001</c>).
    /// </summary>
    public static bool TryFromJson(
        JsonElement element,
        [NotNullWhen(true)] out AttributeValue? value
    )
    {
        value = element.ValueKind switch
        {
            JsonValueKind.String => FromString(element.GetString()!),
            JsonValueKind.Number when TryParseExact(element.GetRawText(), out decimal number) =>
                FromDecimal(number),
            JsonValueKind.True => FromBoolean(true),
            JsonValueKind.False => FromBoolean(false),
            _ => null,
        };
        return value is not null;
    }

    /// <summary>
    /// Parses a JSON number into a <see cref="decimal"/> only when the decimal has exactly its value: not when
    /// it overflows, and not when <see cref="decimal"/>'s 28–29 significant digits would round it. Trailing
    /// zeros don't count: <c>50.000</c> is 50.
    /// </summary>
    internal static bool TryParseExact(string json, out decimal value) =>
        decimal.TryParse(json, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && Canonical(json) == Canonical(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// A number's magnitude as text that doesn't depend on how it was written: significant digits and power
    /// of ten (<c>0.0350</c> and <c>35e-3</c> both give <c>35E-3</c>; every zero gives <c>0</c>). The sign is
    /// left out: <see cref="decimal.TryParse(string, NumberStyles, IFormatProvider, out decimal)"/> never
    /// rounds it.
    /// </summary>
    private static string Canonical(string number)
    {
        string rest = number.TrimStart('-');
        long exponent = 0;
        int e = rest.IndexOfAny(['e', 'E']);
        if (e >= 0)
        {
            // An exponent too large for a long only parses as a decimal when it is negative, so the decimal is
            // 0: the digits then differ (5e-99…9 isn't 0), unless they are all zeros (0e-99…9 is 0).
            _ = long.TryParse(rest.AsSpan(e + 1), CultureInfo.InvariantCulture, out exponent);

            rest = rest[..e];
        }

        int dot = rest.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            exponent -= rest.Length - dot - 1;
            rest = rest.Remove(dot, 1);
        }

        string digits = rest.TrimStart('0');
        string significant = digits.TrimEnd('0');
        return significant.Length == 0
            ? "0"
            : $"{significant}E{exponent + digits.Length - significant.Length}";
    }

    /// <summary>A string value (see <see cref="FromString"/>).</summary>
    public static implicit operator AttributeValue(string value) => FromString(value);

    /// <summary>A number value (see <see cref="FromDecimal"/>).</summary>
    public static implicit operator AttributeValue(decimal value) => FromDecimal(value);

    /// <summary>A boolean value (see <see cref="FromBoolean"/>).</summary>
    public static implicit operator AttributeValue(bool value) => FromBoolean(value);

    /// <inheritdoc/>
    public bool Equals(AttributeValue? other) =>
        other is not null
        && Kind == other.Kind
        && Kind switch
        {
            AttributeValueKind.String => string.Equals(
                _string,
                other._string,
                StringComparison.Ordinal
            ),
            AttributeValueKind.Number => _number == other._number,
            _ => _boolean == other._boolean,
        };

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as AttributeValue);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        Kind switch
        {
            AttributeValueKind.String => HashCode.Combine(
                Kind,
                StringComparer.Ordinal.GetHashCode(_string!)
            ),
            // decimal's hash is the same for 0.3 and 0.30, as its equality is.
            AttributeValueKind.Number => HashCode.Combine(Kind, _number),
            _ => HashCode.Combine(Kind, _boolean),
        };

    /// <summary>The value as JSON: <c>"NL"</c>, <c>0.30</c> or <c>true</c>.</summary>
    public override string ToString() => JsonSerializer.Serialize(this);
}

/// <summary>Reads and writes an <see cref="AttributeValue"/> as a plain JSON string, number or boolean.</summary>
internal sealed class AttributeValueJsonConverter : JsonConverter<AttributeValue>
{
    public override AttributeValue Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    ) =>
        reader.TokenType switch
        {
            JsonTokenType.String => AttributeValue.FromString(reader.GetString()!),
            JsonTokenType.Number
                when AttributeValue.TryParseExact(
                    Encoding.UTF8.GetString(
                        reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan
                    ),
                    out decimal number
                ) => AttributeValue.FromDecimal(number),
            JsonTokenType.True => AttributeValue.FromBoolean(true),
            JsonTokenType.False => AttributeValue.FromBoolean(false),
            // An array, an object, or a number a decimal can't hold exactly. The serializer adds the path.
            _ => throw new JsonException(),
        };

    public override void Write(
        Utf8JsonWriter writer,
        AttributeValue value,
        JsonSerializerOptions options
    )
    {
        switch (value.Kind)
        {
            case AttributeValueKind.String:
                writer.WriteStringValue(value.StringValue);
                break;
            case AttributeValueKind.Number:
                writer.WriteNumberValue(value.NumberValue!.Value);
                break;
            default:
                writer.WriteBooleanValue(value.BooleanValue!.Value);
                break;
        }
    }
}
