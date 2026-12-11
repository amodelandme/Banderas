---
paths:
  - "Banderas.Tests/**"
  - "Banderas.Tests.Integration/**"
---

# Testing rules

## Setup

- Unit tests: xUnit, no DI. The engine (`Banderas.Tests/EvaluationEngine`), domain and validators are pure. Test folders mirror production: `Features/<X>/`, `Infrastructure/…`, plus `Domain/`, `EvaluationEngine/` and `Architecture/`. `Banderas.Api/Shared` is tested in `InputSanitization/`, because a `Shared` namespace trips CA1716 (VB keyword).
- The engine is tested through its public seams: `Evaluator.Evaluate` (Ruleset + Flag Key + context → Evaluation Detail) and `Bucketing.GetBucket`, driven by `bucketing-golden-vectors.json`. Those vectors are a contract for every SDK: add rows, never change an expected Bucket.
- Stryker.NET measures the engine on demand (`cd Banderas.Tests && dotnet stryker`). Re-run after changing `Banderas.Evaluation` or its tests and update the baseline in `Docs/current-state.md` when the score moves.
- Assertions use Shouldly, not FluentAssertions (#78). Shouldly's string `ShouldContain` ignores case by default: pass `Case.Sensitive` unless the test means otherwise.
- Integration tests are tagged `Category=Integration`, run on Testcontainers Postgres, and use `UseEnvironment("Testing")`.
- `BanderasApiFactory` registers `StubAiFlagAnalyzer`. Never call live Azure from tests.
- Build engine inputs with `TestRulesets` (`Banderas.Tests/EvaluationEngine`). Integration tests create Flags through the `/api/v1` endpoints.
- Use the shared `RecordingTelemetryService` (`Banderas.Tests/Helpers`) for `ITelemetryService`; don't write a private fake per test class. The integration project links it too.
- In integration tests, get the DbContext and repositories from `using var scope = new RepositoryScope(_factory.Services)`.
- Shared test helpers use only public Domain APIs: `Banderas.Domain` grants `InternalsVisibleTo` to `Banderas.Tests` but not `Banderas.Tests.Integration`. `Banderas.Api` grants it to both.
- `Banderas.Tests/Architecture` enforces ADR-0010: no feature references another, `Infrastructure/` and `Shared/` reference no feature (checked in IL and, for `nameof`, in source), only `Infrastructure/Persistence` uses `BanderasDbContext`, no endpoint returns a Domain type. `EngineDependencyTests` (`Banderas.Tests/EvaluationEngine`) checks `Banderas.Evaluation` references only the BCL. When you add a rule, watch it fail on a planted violation first.

## Test the observable contract, not the mechanism

- When a value passes through several sanitization layers, assert what arrives at the destination.
- When two checks could answer one request, integration tests assert the one the caller sees (for example 409 from `FlagDefinition.EnsureNotArchived` before the config's menu check). Cover an exception's handler mapping through a real endpoint that raises it, not a test-only route.
- Private boundary guards get direct tests through the public boundary around them, plus one HTTP test for the error surface.

## Contract tests

- Parse the raw `JsonDocument` and assert field names as string literals. Typed deserialization is case-insensitive and hides wire-format changes.
- Keep contract tests separate from behavioral tests.

## Snapshot tests

- `OpenApiSnapshotTests` compares the `v1` OpenAPI document to `Banderas.Tests.Integration/Snapshots/openapi-v1.json`. Any change to the document fails it, with a line diff.
- After an intended change, rewrite the snapshot and review it as a git diff:
  `UPDATE_SNAPSHOTS=1 dotnet test Banderas.sln --filter "FullyQualifiedName~OpenApiSnapshotTests"`, then commit the file with the change. Update runs refuse to run in CI (`CI` set).
- A snapshot says only that something changed. Keep the semantic contract tests (e.g. `RolloutOpenApiSchemaTests`) that say what must stay true.
- Compare with `Snapshot.ShouldMatch` (`Fixtures/Snapshot.cs`); it normalizes line endings.

## Errors

- Assert ProblemDetails responses have content type `application/problem+json`.

<!-- Adapted dotnet-claude-kit testing rules land here after triage. -->
