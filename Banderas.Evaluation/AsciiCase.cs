namespace Banderas.Evaluation;

/// <summary>The engine's one case rule for roles: ASCII letters fold, nothing else does.</summary>
internal static class AsciiCase
{
    /// <summary>
    /// Ordinal equality that also treats each ASCII letter as equal to its other case: <c>A–Z</c> equals
    /// <c>a–z</c>, and every other character, <c>É</c> and <c>é</c> included, must be the same, so every SDK
    /// language reproduces the match without its own Unicode case tables. Not
    /// <see cref="StringComparer.OrdinalIgnoreCase"/>, which folds non-ASCII letters too, nor
    /// <see cref="System.Text.Ascii.EqualsIgnoreCase(ReadOnlySpan{char}, ReadOnlySpan{char})"/>, which is
    /// false for any non-ASCII text, even identical text.
    /// </summary>
    public static bool Equal(string left, string right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i] && Fold(left[i]) != Fold(right[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static char Fold(char c) => c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
}
