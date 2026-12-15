using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Banderas.Evaluation;

/// <summary>
/// The frozen bucketing formula (ADR-0006). Every SDK reproduces it bit for bit, and the golden
/// test vectors pin it. Changing anything here needs a new ADR and a versioned bucketing scheme.
/// </summary>
/// <remarks>
/// The exact formula is documented for SDK authors in
/// <c>Banderas.Tests/EvaluationEngine/bucketing-formula.md</c>.
/// </remarks>
public static class Bucketing
{
    /// <summary>The number of Buckets. Buckets run from 0 to 9,999, which allows 0.01% rollout steps.</summary>
    public const int BucketCount = 10_000;

    /// <summary>
    /// Returns the user's Bucket (0–9,999) for a Flag. The Environment is deliberately not an input,
    /// so a user is in the same Bucket in every Environment.
    /// </summary>
    /// <param name="flagKey">The Flag Key. Hashed exactly as given.</param>
    /// <param name="salt">The Flag's salt: 32 lowercase hex characters. Hashed exactly as given.</param>
    /// <param name="userId">The user ID. Hashed exactly as given: never trimmed or cleaned.</param>
    public static int GetBucket(string flagKey, string salt, string userId)
    {
        ArgumentNullException.ThrowIfNull(flagKey);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(userId);

        byte[] input = Encoding.UTF8.GetBytes($"{flagKey}:{salt}:{userId}");
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input, hash);

        // Big-endian through BinaryPrimitives: BitConverter's byte order depends on the machine.
        uint value = BinaryPrimitives.ReadUInt32BigEndian(hash);
        return (int)(value % BucketCount);
    }

    /// <summary>
    /// Decides whether a Bucket falls below a threshold: included when
    /// <c>bucket &lt; percentage × 100</c>. Percentage 0 includes nobody and 100 includes everybody.
    /// A Split calls it with each entry's running total of weights (<c>Serve.Choose</c>).
    /// </summary>
    /// <param name="bucket">A Bucket from <see cref="GetBucket"/>.</param>
    /// <param name="percentage">
    /// The threshold in percent, 0 to 100 with at most two decimal places (for example 0.01 or 12.5).
    /// <see cref="decimal"/> keeps the threshold exact: no binary floating-point rounding.
    /// </param>
    public static bool IsIncluded(int bucket, decimal percentage) => bucket < percentage * 100m;
}
