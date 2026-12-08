# Flags get an immutable Key in Phase 2, not Phase 7

Until now `Flag.Name` was both the display label and the programmatic identifier, with a separate `Key` planned for Phase 7. Percentage rollouts hash `userId:flag.Name`, so renaming a flag would silently re-sort which users are in a rollout. We add an immutable **Flag Key** in Phase 2, in the same migration and API version change as the definition/environment-config split, and make **Flag Name** free display text. Rollouts hash on the Key.

## Shape

- **Flag Key**: `^[a-z0-9][a-z0-9._-]{0,99}$`, lowercase only so a mistyped capital can't silently select a different flag. Dots are allowed for namespacing (`checkout.new-header`). Unique per Project (ADR-0002).
- **Flag Name**: free display text, 1–200 characters, sanitized as usual, not unique.
- **Archiving** moves to the flag definition: it retires the flag in every Environment, and is terminal. Turning a flag off in one Environment is a separate, per-environment switch.
- **Keys are never reused** within a Project, even after archiving, so code still calling a retired key can't silently start reading an unrelated new flag. This is enforced by a plain unique index on (Project, Key), not a partial one that excludes archived rows.

## Considered Options

- **Keep the Phase 7 plan.** Rejected: it breaks the API a second time, after the SDK exists and has outside users. The rename bug can't fire yet only because no endpoint exposes `Flag.UpdateName`.
- **Forbid renames instead.** Rejected: it keeps one string doing two jobs, and display labels legitimately change.

## Consequences

- Phase 2 gets bigger. Because no real data existed, its migration resets the flag tables, and `DatabaseSeeder` repopulates them in the new shape. Per-environment rows are not merged. Later migrations must preserve data again.
- Until the Key lands, `Name` is still the lookup key, and no rename endpoint may be added.
