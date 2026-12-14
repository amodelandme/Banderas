# Ruleset readers fail closed on anything they don't understand

From Phase 5, customers' apps evaluate a downloaded **Ruleset** themselves (ADR-0003), and they update far more slowly than the server. So the server will often send a **Rollout** that uses something an app's SDK doesn't know yet. Until Phase 4 the engine skipped unknown fields on purpose, so that an older SDK could read a newer document; only the management API rejected them, as typos. But an old SDK that skips a new field, such as a future "bucket by this Attribute" setting, serves a **Variation**, just the wrong one, with no error. We decided that the engine rejects a Rollout with any field it doesn't know: that Flag evaluates to Reason Error (`ParseError`) and the app serves its own **Default Value**, while every other Flag keeps working. The management API keeps rejecting such a document with 400. This is the fail-closed rule (ADR-0005) applied across versions: a reader that doesn't fully understand a Flag's config must not guess.

## Considered Options

- **Skip unknown fields, so old readers can read newer documents.** The engine did this until Phase 4. Dropped: it holds only for fields that don't change the outcome, and an old reader that skips one that does serves the wrong Variation silently, which is the one failure a flag service can't afford.
- **A format version on the Ruleset as the only safeguard.** Rejected as the safeguard: an SDK that refuses a newer version loses every Flag in the Environment because one Flag uses a new feature, unless the server keeps producing old versions. Phase 5 still adds a `formatVersion`, for diagnostics.
- **Skip unknown fields, but list required features in each document** (like JWT's `crit` header). Rejected: every writer must remember to fill the list, and forgetting it brings back the silent wrong answer.

## Consequences

- An unknown `type` was already an error. Unknown fields now are too.
- A new field never reaches apps on older SDKs: Flags that use it give Reason Error there until the app upgrades. Release notes for a format change must say so.
- No field in a Rollout can be "optional and safe to ignore". Display-only data belongs outside the Rollout.
- Stored Rollouts are unaffected: the server stores the canonical form it parsed, so they never held unknown fields.
- The write side and the read side now apply the same rule, so the management API's own unknown-field check can rely on the engine's.
