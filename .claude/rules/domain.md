---
paths:
  - "Banderas.Domain/**"
---

# Domain rules (`Banderas.Domain`)

The domain is never in an invalid state. Reasons: `Docs/architecture.md` → Domain.

## `Flag` integrity

- No public setters on `Flag`.
- Mutations are named by concern, not by field: `Reconfigure`, `UpdateName`, `UpdateMetadata`, `UpdateVariations`, `Archive`. Don't add field-shaped setters like `SetEnabled`.
- Every mutation:
  - guards on `IsArchived` and throws `FlagDomainException` (409). Archived is terminal;
  - bumps `UpdatedAt`.
- Phase 2: `FlagDefinition.UpdatedAt` is the time the *definition* last changed. Config changes (`AddDefaultConfig`, `Configure`) don't bump it; each `EnvironmentConfig` has its own `Version`.
- `Version` is the optimistic-concurrency token. A conflict raises `FlagConcurrencyException`.
- `IsSeeded` is an EF shadow property. Don't add it (or any persistence concern) to the domain.

## Value objects

- `StrategyConfig`: `Flag` requires `config.ValidatedFor == StrategyType`.
- `Variation` validates itself when constructed. `Flag` validates the menu as a whole: non-empty, at most 20, a single `Kind`, unique keys, unique values.
- `FeatureEvaluationContext` is immutable, with guard clauses.
- After introducing a new typed value object, audit the tests for `null`-construction patterns.

## Enums

- `EnvironmentType.None = 0` is a sentinel, never a valid environment.
- `VariationKind` names are the wire contract (CA1720 is suppressed for that reason). Don't rename members.

## Exceptions

- Domain exceptions extend `BanderasException`. `GlobalExceptionMiddleware` maps them to 400/404/409 ProblemDetails.
