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
    /// A line diff from the longest common subsequence of lines: changed lines with
    /// <see cref="ContextLines"/> lines of context, numbered as in the snapshot (added lines have no
    /// number), cut at
    /// <see cref="MaxDiffLines"/> lines.
    /// </summary>
    private static string Diff(string expected, string actual)
    {
        string[] a = expected.Split('\n');
        string[] b = actual.Split('\n');

        // lcs[i, j] is the length of the longest common subsequence of a[i..] and b[j..].
        int[,] lcs = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
        {
            for (int j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] =
                    a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        List<(char Kind, int Line, string Text)> edits = [];
        int x = 0;
        int y = 0;
        while (x < a.Length || y < b.Length)
        {
            if (x < a.Length && y < b.Length && a[x] == b[y])
            {
                edits.Add((' ', x + 1, a[x]));
                x++;
                y++;
            }
            else if (x < a.Length && (y == b.Length || lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                edits.Add(('-', x + 1, a[x]));
                x++;
            }
            else
            {
                edits.Add(('+', 0, b[y]));
                y++;
            }
        }

        StringBuilder output = new();
        int written = 0;
        int lastShown = -1;
        for (int k = 0; k < edits.Count && written < MaxDiffLines; k++)
        {
            bool nearChange = edits
                .Skip(Math.Max(0, k - ContextLines))
                .Take(2 * ContextLines + 1)
                .Any(e => e.Kind != ' ');
            if (!nearChange)
            {
                continue;
            }

            if (lastShown >= 0 && k > lastShown + 1)
            {
                output.AppendLine("...");
            }

            (char kind, int line, string text) = edits[k];
            string number = line == 0 ? "" : line.ToString(CultureInfo.InvariantCulture);
            output.AppendLine(CultureInfo.InvariantCulture, $"{kind} {number, 5}: {text}");
            lastShown = k;
            written++;
        }

        if (written == MaxDiffLines)
        {
            output.AppendLine(CultureInfo.InvariantCulture, $"(diff cut at {MaxDiffLines} lines)");
        }

        return output.ToString();
    }
}
