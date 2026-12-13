using Banderas.Domain.Enums;

namespace Banderas.Api.Features.SdkKeys;

/// <summary>Reads a request's <c>kind</c>: a kind's name, any case. Never a number.</summary>
internal static class SdkKeyKinds
{
    public static bool TryParse(string? value, out SdkKeyKind kind)
    {
        foreach (SdkKeyKind candidate in Enum.GetValues<SdkKeyKind>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <exception cref="ArgumentException">Not a kind: the validator rejects that first.</exception>
    public static SdkKeyKind Parse(string value) =>
        TryParse(value, out SdkKeyKind kind)
            ? kind
            : throw new ArgumentException($"'{value}' isn't an SDK Key kind.", nameof(value));
}
