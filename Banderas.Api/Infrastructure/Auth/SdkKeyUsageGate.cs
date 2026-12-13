using System.Collections.Concurrent;
using System.Data.Common;
using Banderas.Api.Infrastructure.Persistence;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// Records an SDK Key's last-used time at most once a minute per key (#126): an in-memory gate keeps each
/// instance from writing more often, and <see cref="SdkKeyRepository.TryRecordUseAsync"/>'s conditional update
/// keeps instances together from doing so. Without it, every evaluation would be a database write.
/// </summary>
/// <remarks>
/// Best effort: the time is for people deciding which key to revoke, so a failed write is logged and the request
/// goes on. The gate holds one entry per key used since start-up, a handful per Environment.
/// </remarks>
internal sealed class SdkKeyUsageGate(TimeProvider time, ILogger<SdkKeyUsageGate> logger)
{
    /// <summary>How often a key's last-used time is written, at most.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, DateTime> _lastWritten = new();

    public async Task RecordAsync(Guid keyId, SdkKeyRepository keys, CancellationToken ct)
    {
        DateTime now = time.GetUtcNow().UtcDateTime;
        if (!TryClaim(keyId, now))
        {
            return;
        }

        try
        {
            await keys.TryRecordUseAsync(keyId, now, Interval, ct);
        }
        catch (DbException ex)
        {
            logger.LogWarning(ex, "Couldn't record the last use of SDK Key {SdkKeyId}.", keyId);
        }
    }

    /// <summary>Whether this request writes: true for at most one caller per key and interval.</summary>
    private bool TryClaim(Guid keyId, DateTime now)
    {
        while (true)
        {
            if (!_lastWritten.TryGetValue(keyId, out DateTime last))
            {
                if (_lastWritten.TryAdd(keyId, now))
                {
                    return true;
                }

                continue; // another request added it first: compare against its time
            }

            if (now - last < Interval)
            {
                return false;
            }

            if (_lastWritten.TryUpdate(keyId, now, last))
            {
                return true;
            }
        }
    }
}
