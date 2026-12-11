---
paths:
  - "Banderas.Tests/**"
  - "Banderas.Tests.Integration/**"
---

# Testing rules

## Setup

- Unit tests: xUnit, no DI. The engine (`Banderas.Tests/EvaluationEngine`), domain and validators are pure. Test folders mirror production: `Features/<X>/`, `Infrastructure/…`, plus `Domain/`, `EvaluationEngine/` and `Architecture/`.
- The engine is tested through its public seams: `Evaluator.Evaluate` (Ruleset + Flag Key + context → Evaluation Detail) and `Bucketing.GetBucket`, driven by `bucketing-golden-vectors.json`. Those vectors are a contract for every SDK: add rows, never change an expected Bucket.
- Stryker.NET measures the engine on demand (`cd Banderas.Tests && dotnet stryker`). Re-run after changing `Banderas.Evaluation` or its tests and update the baseline in `Docs/current-state.md` when the score moves.
- Assertions use Shouldly, not FluentAssertions (#78). Shouldly's string `ShouldContain` ignores case by default: pass `Case.Sensitive` unless the test means otherwise.
- Integration tests are tagged `Category=Integration`, run on Testcontainers Postgres, and use `UseEnvironment("Testing")`.
- `BanderasApiFactory` registers `StubAiFlagAnalyzer`. Never call live Azure from tests.
- Build engine inputs with `TestRulesets` (`Banderas.Tests/EvaluationEngine`). Integration tests create Flags through the `/api/v1` endpoints.
- Use the shared `RecordingTelemetryService` (`Banderas.Tests/Helpers`) for `ITelemetryService`; don't write a private fake per test class. The integration project links it too.
- In integration tests, get the DbContext and repositories from `using var scope = new RepositoryScope(_factory.Services)`.
- Shared test helpers use only public Domain APIs: `Banderas.Domain` grants `InternalsVisibleTo` to `Banderas.Tests` but not `Banderas.Tests.Integration` (which sees `Banderas.Api` internals instead).
- `Banderas.Tests/Architecture` enforces ADR-0010: no feature references another, `Infrastructure/` and `Shared/` reference no feature (checked in IL and, for `nameof`, in source), only `Infrastructure/Persistence` uses `BanderasDbContext`, no endpoint returns a Domain type. `EngineDependencyTests` (`Banderas.Tests/EvaluationEngine`) checks `Banderas.Evaluation` references only the BCL. When you add a rule, watch it fail on a planted violation first.

## Test the observable contract, not the mechanism

- When a value passes through several sanitization layers, assert what arrives at the destination.
- When two layers guard one invariant, integration tests assert the outermost layer's response (for example 409 from `FlagDefinition.EnsureNotArchived` before the config's menu check). Cover the inner guard's middleware mapping with one synthetic endpoint (an `IStartupFilter` in the test factory).
- Private boundary guards get direct tests through the public boundary around them, plus one HTTP test for the error surface.

## Contract tests

- Parse the raw `JsonDocument` and assert field names as string literals. Typed deserialization is case-insensitive and hides wire-format changes.
- Keep contract tests separate from behavioral tests.

## Errors

- Assert ProblemDetails responses have content type `application/problem+json`.

<!-- Adapted dotnet-claude-kit testing rules land here after triage. -->
