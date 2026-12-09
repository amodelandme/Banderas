---
paths:
  - "Banderas.Api/Infrastructure/Persistence/**"
---

# Persistence rules (`Banderas.Infrastructure`)

## Queries

- EF Core parameterized queries only. `FromSqlRaw` with string concatenation is prohibited.
- The repository filters archived flags on every read.
- Retrieval is split by intent:
  - `GetByNameReadOnlyAsync` (`AsNoTracking`) for evaluation and GETs;
  - `GetByNameForUpdateAsync` (tracked) for mutation paths that end in `SaveChangesAsync`.
- Phase 2 flag definitions (`FlagDefinitionRepository`) are read with their configs (`Include`). `KeyExistsAsync` is the one read that includes archived Flags, because a Key is never reused. The unique index `ux_flag_definitions_project_key` on (Project, Key) is plain, not partial, for the same reason.
- Operations that decide which configs exist (Flag create, Environment create, archive), or check a config against the menu (config update, #89), run inside `IProjectRepository.InProjectLockAsync`: one transaction holding a `FOR NO KEY UPDATE` lock on the Project row. Do the reads they depend on inside the callback, after the lock is held, or two concurrent requests can each miss the other's row (#88).
- Name uniqueness: check `ExistsAsync` first, and translate a unique-constraint violation into `DuplicateFlagNameException`. The partial unique index is `(Name, Environment) WHERE IsArchived = false`.

## Mapping

- Enums are stored as strings. `StrategyConfig`, `Tags` and `Variations` are `jsonb` via value converters.
- EF value converters can't see sibling properties. When a value object depends on another property (`StrategyConfig.ValidatedFor` ← `StrategyType`), use a backing field with a reconciling getter.
- `FlagConfiguration` maps some properties to named backing fields with `HasField("_name")`. **Don't replace them with the C# 14 `field` keyword.** EF can't find the field, model building fails, and every integration test breaks while unit tests stay green.
- `IsSeeded` is a shadow property on `Flag` and `FlagDefinition`, configured here, not on the entities.

## Migrations

- Migrations are zero-downtime. Example: `AddFlagVariations` adds the column with a temporary default, backfills, then drops the default.
- Both Infrastructure and Api reference `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets=all`.

## Seeding

- `DatabaseSeeder` is a non-HTTP input surface, so it must call `InputSanitizer` itself.
- Data every install needs (the default Project and its Environments) is seeded by `DefaultProjectSeeding` through EF Core's `UseSeeding`/`UseAsyncSeeding`, so it runs wherever migrations are applied. `DatabaseSeeder` holds Development-only demo data. Its flag definitions take the Project lock like Flag create, and each rollout is checked with the engine's `Rollout.Parse(json, menu)` before `Configure`.
