---
paths:
  - "Banderas.Tests/**"
  - "Banderas.Tests.Integration/**"
---

# Testing rules

## Setup

- Unit tests: xUnit, no DI needed for strategies and validators (they're pure).
- Integration tests are tagged `Category=Integration`, run on Testcontainers Postgres, and use `UseEnvironment("Testing")`.
- `BanderasApiFactory` registers `StubAiFlagAnalyzer`. Never call live Azure from tests.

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
