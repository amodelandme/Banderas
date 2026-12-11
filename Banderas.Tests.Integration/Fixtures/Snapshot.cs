using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Shouldly;

namespace Banderas.Tests.Integration.Fixtures;

/// <summary>
/// Compares text to a snapshot file committed under <c>Banderas.Tests.Integration/Snapshots/</c>. Run the
/// tests with <c>UPDATE_SNAPSHOTS=1</c> to rewrite the files instead, then review the change as a git diff.
/// </summary>
internal static class Snapshot
{
    private const string UpdateVariable = "UPDATE_SNAPSHOTS";
    private const int ContextLines = 3;
    private const int MaxDiffLines = 200;

    /// <summary>
    /// Fails unless <paramref name="actual"/> equals the snapshot <paramref name="fileName"/>, line endings
    /// aside. The failure lists the changed lines.
    /// </summary>
    public static void ShouldMatch(
        string actual,
        string fileName,
        [CallerFilePath] string callerFile = ""
    )
    {
        // The compiler's path to the caller's source file locates the Snapshots folder. A PathMap or
        // ContinuousIntegrationBuild setting would rewrite that path (to /_/...) and break this.
        string path = Path.Combine(ProjectDirectory(callerFile), "Snapshots", fileName);
        string normalized = Normalize(actual);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            // A CI run must compare, or a stray variable would turn every snapshot test green.
            Environment
                .GetEnvironmentVariable("CI")
                .ShouldBeNull($"{UpdateVariable}=1 is for local runs only, not CI.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, normalized);
            return;
        }

        File.Exists(path)
            .ShouldBeTrue(
                $"No snapshot at {path}. Create it with {UpdateVariable}=1 (see .claude/rules/testing.md)."
            );
        string expected = Normalize(File.ReadAllText(path));

        if (expected != normalized)
        {
            throw new ShouldAssertException(
                $"""
                {fileName} no longer matches the snapshot. If the change is intended, rerun with
                {UpdateVariable}=1 and commit the updated snapshot (see .claude/rules/testing.md).
                (- snapshot, + actual)
                {Diff(expected, normalized)}
                """
            );
        }
    }

    /// <summary>The test project's folder: the nearest folder above the calling source file with a .csproj.</summary>
    private static string ProjectDirectory(string callerFile)
    {
        DirectoryInfo? directory = new FileInfo(callerFile).Directory;
        while (directory is not null && directory.GetFiles("*.csproj").Length == 0)
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull($"No .csproj above {callerFile}.");
        return directory.FullName;
    }

    private static string Normalize(string text) =>
        text.ReplaceLineEndings("\n").TrimEnd('\n') + "\n";

    /// <summary>
    /// A line diff: changed lines with <see cref="ContextLines"/> lines of context, numbered as in the
    /// snapshot (added lines have no number), cut at <see cref="MaxDiffLines"/> lines.
    /// </summary>
    private static string Diff(string expected, string actual)
    {
        List<(char Kind, int Line, string Text)> edits = LineEdits(
            expected.Split('\n'),
            actual.Split('\n')
        );

        // Show each line within ContextLines of a change.
        bool[] shown = new bool[edits.Count];
        for (int k = 0; k < edits.Count; k++)
        {
            if (edits[k].Kind == ' ')
            {
                continue;
            }

            int last = Math.Min(edits.Count - 1, k + ContextLines);
            for (int c = Math.Max(0, k - ContextLines); c <= last; c++)
            {
                shown[c] = true;
            }
        }

        StringBuilder output = new();
        int written = 0;
        for (int k = 0; k < edits.Count; k++)
        {
            if (!shown[k])
            {
                continue;
            }

            if (written == MaxDiffLines)
            {
                output.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"(diff cut at {MaxDiffLines} lines)"
                );
                break;
            }

            if (k > 0 && !shown[k - 1] && written > 0)
            {
                output.AppendLine("...");
                written++;
            }

            (char kind, int line, string text) = edits[k];
            string number = line == 0 ? "" : line.ToString(CultureInfo.InvariantCulture);
            output.AppendLine(CultureInfo.InvariantCulture, $"{kind} {number, 5}: {text}");
            written++;
        }

        return output.ToString();
    }

    /// <summary>
    /// Every line, kept (' '), removed ('-') or added ('+'), from the longest common subsequence (LCS) of
    /// the two texts' lines. The common first and last lines are matched first, so the quadratic LCS table
    /// covers only the region that changed.
    /// </summary>
    private static List<(char Kind, int Line, string Text)> LineEdits(
        string[] expectedLines,
        string[] actualLines
    )
    {
        int prefix = 0;
        while (
            prefix < expectedLines.Length
            && prefix < actualLines.Length
            && expectedLines[prefix] == actualLines[prefix]
        )
        {
            prefix++;
        }

        int suffix = 0;
        while (
            suffix < expectedLines.Length - prefix
            && suffix < actualLines.Length - prefix
            && expectedLines[^(suffix + 1)] == actualLines[^(suffix + 1)]
        )
        {
            suffix++;
        }

        int expectedEnd = expectedLines.Length - suffix;
        int actualEnd = actualLines.Length - suffix;

        // lcs[i, j]: the LCS length of expectedLines[prefix + i .. expectedEnd] and
        // actualLines[prefix + j .. actualEnd].
        int[,] lcs = new int[expectedEnd - prefix + 1, actualEnd - prefix + 1];
        for (int i = expectedEnd - prefix - 1; i >= 0; i--)
        {
            for (int j = actualEnd - prefix - 1; j >= 0; j--)
            {
                lcs[i, j] =
                    expectedLines[prefix + i] == actualLines[prefix + j]
                        ? lcs[i + 1, j + 1] + 1
                        : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        List<(char Kind, int Line, string Text)> edits = [];
        for (int i = 0; i < prefix; i++)
        {
            edits.Add((' ', i + 1, expectedLines[i]));
        }

        int x = prefix;
        int y = prefix;
        while (x < expectedEnd || y < actualEnd)
        {
            if (x < expectedEnd && y < actualEnd && expectedLines[x] == actualLines[y])
            {
                edits.Add((' ', x + 1, expectedLines[x]));
                x++;
                y++;
            }
            else if (
                x < expectedEnd
                && (
                    y == actualEnd
                    || lcs[x - prefix + 1, y - prefix] >= lcs[x - prefix, y - prefix + 1]
                )
            )
            {
                // Ties go to the removal, so a changed line shows as '-' then '+'.
                edits.Add(('-', x + 1, expectedLines[x]));
                x++;
            }
            else
            {
                edits.Add(('+', 0, actualLines[y]));
                y++;
            }
        }

        for (int i = expectedEnd; i < expectedLines.Length; i++)
        {
            edits.Add((' ', i + 1, expectedLines[i]));
        }

        return edits;
    }
}
