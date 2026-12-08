# The bucketing formula is frozen in Phase 2 and pinned by golden vectors

Every SDK will reproduce rollout bucketing bit for bit (ADR-0005). Any later change to the formula silently reshuffles every user in every rollout. Today's formula hashes `userId:flag.Name`, reads the hash with `BitConverter`, whose byte order depends on the machine, and uses 100 buckets. No test pins the actual bucket values. While only seeded demo data exists, we fix the formula once:

- SHA-256 over the **Flag Key**, a per-flag salt and the user ID, in a documented encoding.
- The first four bytes read in a documented byte order with `BinaryPrimitives`, never `BitConverter`.
- 10,000 **Buckets**, which allows 0.01% rollout steps.
- A table of golden test vectors (inputs → bucket) that the server and every SDK must pass.

The **Environment** is deliberately left out of the hash, so a user is in the same Bucket in Staging and Production.

## Considered Options

- **Keep 100 buckets.** Rejected: 1% steps are too coarse for large audiences, and raising the count later reshuffles everyone.
- **Defer the salt.** Viable, because existing flags could keep an empty salt without reshuffling. We include it because Phase 2 creates the flag-definition table anyway.

## Consequences

- Phase 2 reshuffles the seeded demo rollouts once.
- After Phase 2, changing the formula needs a new ADR, and a versioned bucketing scheme so existing flags keep their audiences.
