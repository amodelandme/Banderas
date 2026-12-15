---
paths:
  - "Banderas.Domain/**"
---

# Domain rules (`Banderas.Domain`)

The domain is never in an invalid state. It references no other project: no EF Core, no ASP.NET, and not `Banderas.Evaluation` (ADR-0005). Reasons: `Docs/architecture.md` → Domain.

## Aggregates

- `Project` and `Environment` have an immutable `ScopeKey` (`^[a-z0-9][a-z0-9-]{0,49}\z`) and a `ScopeName`. `Environment.IsProduction` drives the production rule, in the services, not in the Domain (ADR-0012): only an Admin changes a config in a production Environment (`FlagConfigService`), or the value of a Variation a production config uses (`FlagService`, #148). The Domain only answers which uses a menu change touches (`FlagDefinition.ChangedVariationsUsedIn`).
- `FlagDefinition` is the aggregate root for a Flag. It owns one `EnvironmentConfig` per Environment of its Project; configs change only through it (`AddDefaultConfig`, `Configure`), and `EnvironmentConfig`'s mutators stay `internal`. The one exception is a persistence data step that converts stored data without changing behaviour (`LegacyRolloutConversion`, see `persistence.md`).
- The Flag Key (`FlagKey`) and the salt (`FlagSalt.Generate()`, 32 lowercase hex characters) are set once in the constructor and never change. The Flag Name (`FlagName`) is display text.
- A new config starts off, with the first Variation as Off Variation and a `rules` rollout with no Rules whose Fallthrough serves it: the first Variation in the menu is every new config's Off Variation, so operators put their "off" value first.

## Mutations

- No public setters. Mutations are named by concern: `UpdateDefinition`, `Configure`, `AddDefaultConfig`, `Archive`. Add a method named for the operator's intent, not a field-shaped setter.
- Every mutation guards on `IsArchived` and throws `FlagDomainException` (409). Archived is terminal and retires the Flag in every Environment.
- `UpdatedAt` is the time the *definition* last changed. Config changes don't bump it; each `EnvironmentConfig` has its own `Version`.
- `UpdateDefinition` rejects removing a Variation a config uses (`VariationInUseException`, listing each use) before it rejects a kind change while any config is on (`FlagDomainException`).
- `UpdateDefinition` learns which Variations each stored rollout serves from the `IVariationReader` port (`Ports/`), which the API answers with the engine (`EngineVariationReader`). The Domain never reads rollout JSON itself. `VariationInUseException` lists uses ordered by Environment, then field.
- "This Flag's config in that Environment" is `FindConfig` (nullable) or `GetConfig` (throws `InvalidOperationException`, 500: configs are eager, so a missing one is corrupted data). Only evaluation uses `FindConfig`, and fails closed.
- `Version` is the optimistic-concurrency token (Postgres `xmin`). A conflict raises `FlagConcurrencyException`.
- `IsSeeded` is an EF shadow property. Keep it, and every other persistence concern, in `Infrastructure/Persistence`.

## Value objects

- `FlagName`, `FlagDescription` and `FlagTags` hold the metadata rules (limits, tag pattern, normalizing). Callers clean with `InputSanitizer` first, then normalize; `FlagDefinition` re-checks them in its constructor and `UpdateDefinition`, and validators reuse the same constants and checks.
- `Variation` validates itself when constructed. `VariationMenu.EnsureValid` checks the menu as a whole: 1–20 entries, a single `Kind`, unique keys, unique values.
- After introducing a new typed value object, audit the tests for `null`-construction patterns.

## Enums

- `VariationKind` names are the wire contract (CA1720 is suppressed for that reason). Don't rename members. The engine has its own `VariationKind`; `FlagEvaluationService` maps between them.

## Exceptions

- Domain exceptions extend `BanderasException` and carry their status code. `BanderasExceptionHandler` (`Infrastructure/Http`) maps them to 400/403/404/409 ProblemDetails, and copies `ProblemExtensions` (such as `variationsInUse`) into the body.
