---
paths:
  - "Banderas.Api/Infrastructure/Persistence/**"
---

# Persistence rules (`Banderas.Api/Infrastructure/Persistence`)

Only this folder uses `BanderasDbContext` (`ArchitectureTests`). Features go through `ProjectRepository`, `FlagDefinitionRepository`, `AuditRepository` and `SdkKeyRepository`, concrete classes with no interfaces (ADR-0010).

## Queries

- EF Core parameterized queries only. `FromSqlRaw` with string concatenation is prohibited.
- `FlagDefinitionRepository` reads Flags with their configs (`Include`) and skips Archived Flags on every read except `KeyExistsAsync`, because a Key is never reused. The unique index `ux_flag_definitions_project_key` on (Project, Key) is plain, not partial, for the same reason.
- The single-Flag `…ForUpdate` loads (`GetByKeyForUpdateAsync`, `GetRequiredForUpdateAsync`) return Archived Flags too: the "Archived Flags can't be changed" rule belongs to the domain (`FlagDefinition.EnsureNotArchived`, 409). Don't re-check `IsArchived` here.
- Retrieval is split by intent: `GetByKeyAsync` / `GetRequiredAsync` / `GetAllAsync` (`AsNoTracking`) for reads, `…ForUpdate…` (tracked) for paths that end in `SaveChangesAsync`.
- "Find or throw" lives here, once: `GetRequiredAsync`, `GetRequiredEnvironmentAsync`, `GetRequiredForUpdateAsync`. Services call these rather than repeating `?? throw`.
- Operations that decide which configs exist (Flag create, Environment create, archive, seeding) or check a config against the menu (config update, definition update) run inside `ProjectRepository.InProjectLockAsync`: one transaction holding `FOR NO KEY UPDATE` on the Project row. Do the reads they depend on inside the callback, after the lock is held, or two concurrent requests can each miss the other's row (#88).
- `audit_entries` is append-only: `AuditRepository` has only `Add` and `FindAsync`, and a row trigger (`audit_entries_append_only`) refuses every `UPDATE` and `DELETE`. Clear it with `TRUNCATE`, which row triggers don't see (the integration tests do; so does a manual purge). It stores keys, not foreign keys, and `changes` is `jsonb`, which reorders object members: `AuditChanges.InReadingOrder` puts `before` back ahead of `after` on read.
- Uniqueness: check `KeyExistsAsync` / `ExistsAsync` / `EnvironmentExistsAsync` first, and `SaveChangesAsync` translates a 23505 unique violation into `DuplicateProjectKeyException`, `DuplicateEnvironmentKeyException` or `DuplicateFlagKeyException`.

## Mapping

- Tables: `projects`, `environments`, `flag_definitions`, `environment_configs`, `audit_entries`, `sdk_keys` (the key's SHA-256 under the unique index `ux_sdk_keys_hash`, never the key; revoke sets `RevokedAt`, nothing is deleted). Unique indexes on Project key, (Project, Environment key), (Project, Flag Key) and (Flag, Environment).
- Enums are stored as strings. `Tags` and `Variations` are `jsonb` via value converters (`TagListConverter`, `VariationListConverter`). A config's rollout is a `jsonb` column holding the engine's canonical JSON string.
- `FlagDefinition.Configs` is read-only; EF fills its `_configs` field (`UsePropertyAccessMode(PropertyAccessMode.Field)`). Keep entity backing fields named and explicit: **don't replace one EF maps with the C# 14 `field` keyword.** EF can't find it, model building fails, and every integration test breaks while unit tests stay green.
- `IsSeeded` is a shadow property on `FlagDefinition` (`FlagDefinitionConfiguration.IsSeededProperty`), configured here, not on the entity.

## Migrations

- Migrations live in `Migrations/` (namespace `Banderas.Api.Infrastructure.Persistence.Migrations`). Their IDs are what `__EFMigrationsHistory` records: never rename one.
- Migrations are zero-downtime and preserve data: expand, backfill, then contract in a later migration (`DropOldFlagsTable` is the contract step of the Phase 2 reset).
- `Banderas.Api` references `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets=all`.

## Seeding

- Data steps that must run wherever migrations are applied live in `DataMigrations/` and are registered once, by `MigrationDataSteps.UseMigrationDataSteps()` (EF Core's `UseSeeding`/`UseAsyncSeeding`, run in EF's transaction inside the migration lock). They read the applied migrations once and each skips itself until the migration creating its tables is applied. In order:
  - `DefaultProjectSeeding`: the `default` Project and its `development`, `staging`, `production` Environments, which every install needs.
  - `LegacyRolloutConversion` (#160): rewrites every stored `everyone` / `percentage` / `roles` rollout as `rules`, with one `flag.config.migrated` Audit Entry each, under the Project lock of every Project it touches. It is the one writer that sets a config's rollout directly (`db.Entry(...).Property(...)`) rather than through `EnvironmentConfigRules.TryConfigure`: Archived Flags' configs convert too, nothing else in the config changes, and a writer's limit must never stop a migration. Its check is the engine's parse with the menu; a document that fails it stops the migration and converts nothing.
- `DatabaseSeeder` holds Development-only demo Flags. It is a non-HTTP input surface, so it calls `InputSanitizer` itself. It takes the Project lock like Flag create, and applies each config through `EnvironmentConfigRules.TryConfigure`, the same configure operation as the HTTP path. `SEED_RESET=true` re-creates seeded, non-archived Flags only.
