---
paths:
  - "Banderas.Tests/**"
  - "Banderas.Tests.Integration/**"
---

# Testing rules

## Setup

- Unit tests: xUnit, no DI needed for strategies and validators (they're pure).
- Assertions use Shouldly, not FluentAssertions (#78). Shouldly's string `ShouldContain` ignores case by default: pass `Case.Sensitive` unless the test means otherwise.
- Integration tests are tagged `Category=Integration`, run on Testcontainers Postgres, and use `UseEnvironment("Testing")`.
- `BanderasApiFactory` registers `StubAiFlagAnalyzer`. Never call live Azure from tests.
- Build `Flag`s with `FlagBuilder.Build(...)`, passing the values the test depends on. The integration project compiles the unit project's `FlagBuilder` as a linked file.
- Use the shared `RecordingTelemetryService` (`Banderas.Tests/Helpers`) for `ITelemetryService`; don't write a private fake per test class. The integration project links it too.
- In integration tests, get the DbContext and repository from `using var scope = new RepositoryScope(_factory.Services)`, and seed with `scope.SeedAsync(flag)`.
- Shared test helpers use only public Domain APIs: `Banderas.Domain` grants `InternalsVisibleTo` to `Banderas.Tests` but not `Banderas.Tests.Integration`.

## Test the observable contract, not the mechanism

- When a value passes through several sanitization layers, assert what arrives at the destination.
- When two layers guard one invariant, integration tests assert the outermost layer's response (for example 404 from the repository's archived filter). Cover the inner guard's middleware mapping with one synthetic endpoint (an `IStartupFilter` in the test factory).
- Private boundary guards get direct tests through the public boundary around them, plus one HTTP test for the error surface.

## Contract tests

- Parse the raw `JsonDocument` and assert field names as string literals. Typed deserialization is case-insensitive and hides wire-format changes.
- Keep contract tests separate from behavioral tests.

## Errors

- Assert ProblemDetails responses have content type `application/problem+json`.

<!-- Adapted dotnet-claude-kit testing rules land here after triage. -->
