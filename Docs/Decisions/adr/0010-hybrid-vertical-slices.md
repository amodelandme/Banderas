# Hybrid vertical slices: two kept projects, one feature-foldered API

Banderas started as Clean Architecture in five projects, with an interface in front of every service and repository. After the Phase 2 model reset we measured what that cost: each feature still changed three or four projects (#89 touched Api, Application, Domain and Infrastructure), three service interfaces repeated 183 lines of signatures for one implementation each and were never faked in a test, and "which project does this go in?" was a recurring question. We keep the two boundaries that protect something real. `Banderas.Domain` keeps entities free of EF Core and ASP.NET, and `Banderas.Evaluation` ships inside customers' apps (ADR-0005). We merge `Banderas.Application` and `Banderas.Infrastructure` into `Banderas.Api`, organised by feature folder, and replace the lost compile-time boundaries with architecture tests. This reverses "Repository over direct `DbContext`, and layering over simplicity" in `Docs/architecture.md`.

## Shape

```
Banderas.Domain/        entities, value objects, exceptions
Banderas.Evaluation/    the engine: BCL only
Banderas.Api/
  Features/<Feature>/   controller, services, DTOs, validators, and any class only this feature uses
  Shared/               product logic two or more features use
  Infrastructure/       plumbing every feature uses: Persistence/ and Http/
```

The features are `Projects`, `Flags`, `RemoteEvaluation` and `HealthAnalysis`, named from the glossary.

## Rules

- **Placement.** A class one feature uses lives in that feature's folder, even when it talks to an outside system (the Azure OpenAI analyzer lives in `HealthAnalysis/`). When a second feature needs it, it moves to `Shared/`. A feature never references another feature.
- **Interfaces earn their place.** Keep one only for two or more implementations, or for a test seam that proves something a real implementation can't (`IPromptSanitizer` lets a test show every operator-written field is sanitized). Services and repositories are concrete classes.
- **Repositories stay, without interfaces.** They hold rules every caller needs: reads skip **Archived Flags**, `…ForUpdate` loads, the Project row lock, and the `GetRequired…` "find or throw" lookups.
- **One service per feature area, not one handler per use case.** With 14 endpoints, feature folders already give one change one place.
- **Enforced by ArchUnitNET:** no feature references another; only `Infrastructure/Persistence/` uses `BanderasDbContext`; no controller returns a `Banderas.Domain` type. `EngineDependencyTests` still guards the engine.

## Considered Options

- **Clean Architecture as built (five projects, an interface per service and repository).** We did this through Phase 2 and dropped it for the costs above. Its benefits, swappable layers and fakes for every dependency, went unused: there is one database, and the newer code is tested against real Postgres in Testcontainers.
- **Keep the projects, only drop the single-implementation interfaces, or add feature folders inside `Banderas.Application`.** Rejected: a feature still crosses three projects, and the "which project?" question stays.
- **Full vertical slices in one project, `Banderas.Domain` included.** Rejected: a separate Domain project costs little and keeps the compiler, not a test, guarding entity purity.
- **One handler per use case, with MediatR.** Rejected: a rewrite of how controllers call logic, for no gain at this size. MediatR is also commercially licensed since v13.
- **`DbContext` directly in services, with global query filters.** Rejected: query rules would spread across services, and global filters apply silently.
- **Minimal APIs.** Not rejected, deferred. Changing endpoint style in the same move would hide behaviour changes among renames; it can come later, one feature at a time.

## Consequences

- Compile-time layer enforcement is gone inside `Banderas.Api`. The architecture tests are the boundary now, and they must land in the same pull request that merges the projects.
- `Docs/architecture.md`, `CLAUDE.md`, the `.claude/rules` files and `Docs/c4/` describe five layers until #96 rewrites them. #96 is blocked by the restructure so they're written once.
- Logic that tests used to reach through repository fakes moves into plain functions without database access (`FlagHealthInputBuilder`), or into integration tests.
- The 21 migrations move to `Banderas.Api` under a new namespace. `__EFMigrationsHistory` keys on migration IDs, which don't change, so existing databases see nothing.
- A feature that later needs the AI (the proposals in ADR-0009) moves the analyzer to `Shared/` under the placement rule.
