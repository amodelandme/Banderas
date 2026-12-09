using Banderas.Domain.ValueObjects;
using Microsoft.AspNetCore.Http;

namespace Banderas.Domain.Exceptions;

/// <summary>
/// Thrown when a definition update removes a Variation key that a config still uses. Maps to HTTP 409
/// Conflict, with every use listed in the ProblemDetails' <c>variationsInUse</c>.
/// </summary>
public sealed class VariationInUseException : BanderasException
{
    public VariationInUseException(string flagKey, IReadOnlyList<VariationUsage> usages)
        : base(BuildMessage(flagKey, usages), StatusCodes.Status409Conflict)
    {
        Usages = usages;
    }

    /// <summary>Each Environment and field that uses a removed Variation key.</summary>
    public IReadOnlyList<VariationUsage> Usages { get; }

    public override IReadOnlyDictionary<string, object?> ProblemExtensions =>
        new Dictionary<string, object?> { ["variationsInUse"] = Usages };

    private static string BuildMessage(string flagKey, IReadOnlyList<VariationUsage> usages)
    {
        ArgumentNullException.ThrowIfNull(usages);
        string uses = string.Join(
            "; ",
            usages.Select(u => $"'{u.Variation}' in {u.Environment} {u.Field}")
        );
        return $"Flag '{flagKey}' still uses the Variations this update removes: {uses}. "
            + "Change those configs first.";
    }
}
