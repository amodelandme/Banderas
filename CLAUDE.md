# CLAUDE.md — Banderas

Banderas is an Azure-native, .NET-first feature flag service (ASP.NET Core on .NET 10, EF Core + Postgres, Semantic Kernel + Azure OpenAI for AI health analysis). Clean Architecture, five projects:

| Project | Holds |
|---|---|
| `Banderas.Domain` | `Flag` entity, value objects (`StrategyConfig`, `Variation`, `FeatureEvaluationContext`), enums, repository/strategy interfaces, exception hierarchy |
| `Banderas.Application` | `BanderasService`, `FeatureEvaluator`, strategies, DTOs, FluentValidation validators, `InputSanitizer`, `IPromptSanitizer`, `IAiFlagAnalyzer` |
| `Banderas.Infrastructure` | EF Core repository + converters + migrations, `DatabaseSeeder`, `AiFlagAnalyzer`, telemetry |
| `Banderas.Api` | Controllers, `GlobalExceptionMiddleware`, `RouteParameterGuard`, OpenAPI/Scalar, composition root |
| `Banderas.Tests` / `Banderas.Tests.Integration` | xUnit unit tests / HTTP tests on Testcontainers Postgres |

## Commands

These are the commands CI runs (`.github/workflows/ci.yml`). Run them before calling work done.

```bash
dotnet tool restore                      # installs CSharpier
dotnet restore Banderas.sln              # lock files are enforced (RestorePackagesWithLockFile)
dotnet csharpier check .                 # format gate — use `dotnet csharpier format .` to fix
dotnet build Banderas.sln --no-restore -p:TreatWarningsAsErrors=true
dotnet test Banderas.sln --filter "Category!=Integration"   # unit
dotnet test Banderas.sln --filter "Category=Integration"    # integration — needs Docker
```

Run locally: `docker compose up -d`, then `Azure__KeyVaultUri="" dotnet run --project Banderas.Api --launch-profile http`. Smoke requests are in `Requests/smoke-test.http`.

- Analyzers run in the build (`EnforceCodeStyleInBuild`, `AnalysisMode=Recommended`). A style warning fails CI.
- After adding a package, commit the updated `packages.lock.json`.

## Architecture rules

Dependency direction is Api → Application → Domain ← Infrastructure. Request path: Controller → `IBanderasService` → `FeatureEvaluator` → `IRolloutStrategy`, with `IBanderasRepository` for persistence. The reasons behind these rules are in `Docs/architecture.md`.

- **Thin controllers.** Controllers validate, call the service and return. No business logic.
- **DTO boundary.** `Flag` never appears in an `IBanderasService` signature. Only `BanderasService` calls `ToResponse()`, never a controller.
  - `FeatureEvaluationContext` (an immutable value object) is the one ratified exception on the evaluation path.
- **Validation.** Controllers inject `IValidator<T>` and call `ValidateAsync()` manually. Don't use the `FluentValidation.AspNetCore` auto-validation package (deprecated).
- **Environment validity.** `EnvironmentRules.RequireValid()` in the service is the canonical `EnvironmentType.None` guard. Don't add env-sentinel checks to controllers.
- **Sanitization.**
  - Always call `InputSanitizer.Clean()` / `CleanCollection()`. Never inline trimming or control-character stripping.
  - Any non-HTTP input surface (seeds, CLI, jobs) must call it itself.
  - Never sanitize `StrategyConfig` content. It is JSON stored verbatim, and only its length and structure are validated.
  - Operator text sent to the AI prompt also goes through `IPromptSanitizer`.
- **Strategies.** A new strategy needs three things:
  - an `IRolloutStrategy` implementation;
  - an `IStrategyConfigValidator` implementation;
  - DI registration for both (`AddApplication()`).

  Nothing in `FeatureEvaluator`, `Flag`, `StrategyConfigFactory` or the EF converter changes. All strategies fail closed: bad or missing config evaluates to `false`.
- **Domain integrity.**
  - No public setters on `Flag`.
  - Mutations are named by concern, not by field: `Reconfigure`, `UpdateName`, `UpdateMetadata`, `UpdateVariations`, `Archive`. Don't add field-shaped setters like `SetEnabled`.
  - Archived is terminal: every mutation guards on `IsArchived` and throws `FlagDomainException` (409).
- **Persistence.**
  - EF Core parameterized queries only. `FromSqlRaw` with string concatenation is prohibited.
  - The repository filters archived flags on reads.
  - `IsSeeded` is an EF shadow property, not a domain field.
- **Errors.**
  - Domain exceptions extend `BanderasException` and are mapped to RFC 9457 ProblemDetails by `GlobalExceptionMiddleware`.
  - `AiAnalysisUnavailableException` extends `Exception` directly and is caught explicitly, which gives a 503.
- **Naming.** `Flag.Name` is both display label and programmatic key. Don't introduce a separate `Key` until the Phase 7 SDK design.

## Conventions and lessons learned

- **FluentValidation v12** has no `.Transform()`. Validate cleaned values inside `Must()` lambdas.
- **Error content type.** ProblemDetails responses use `application/problem+json`, not `application/json`.
- **`var`** only when the type is apparent from a `new` expression (`.editorconfig`). Factory and validator calls get explicit types (IDE0008).
- **Evolving a positional record DTO:** add init-only properties with body-level defaults. Don't add positional parameters. Collection defaults like `[]` and existing call sites both keep working.
- **Validator fields in a multi-validator controller** get action-scoped names (`_createValidator`, `_healthValidator`), never a bare `_validator`.
- **Prefer `[GeneratedRegex]`** over `new Regex(...)`.
- **EF value converters can't see sibling properties.** When a value object depends on another entity property (`StrategyConfig.ValidatedFor` ← `StrategyType`), use a backing field with a reconciling getter.
- **After introducing a typed value object,** audit the tests for `null`-construction patterns.
- **Contract tests** parse the raw `JsonDocument` and assert field names as literals. Typed deserialization is case-insensitive and hides wire-format changes. Keep contract tests separate from behavioral tests.
- **Test the observable contract, not the mechanism.**
  - When a value passes through several sanitization layers, assert what arrives at the destination.
  - When two layers guard one invariant, integration tests assert the outermost layer's response (for example 404 from the repository filter). Add one synthetic endpoint (an `IStartupFilter` in the test factory) to cover the inner guard's middleware mapping.
- **Private boundary guards** (for example `AiFlagAnalyzer` response validation) get direct tests through the public boundary around them, plus one HTTP test for the error surface.
- **Specs with code samples:** check property names against the real DTO or entity before publishing.

## Gotchas

- **Connection string:** the connection string uses `Host=postgres` (the Docker Compose service name). Don't change it to `localhost` (KI-007).
- **Testing environment:** integration tests run under `UseEnvironment("Testing")`.
  - Semantic Kernel and `DefaultAzureCredential` are never registered there.
  - `BanderasApiFactory` registers `StubAiFlagAnalyzer`, so there are no live Azure calls in CI.
  - `AddInfrastructure()` takes `IHostEnvironment` for this reason.
- **AI degradation:** if `AzureOpenAI:Endpoint` is missing, `UnavailableAiFlagAnalyzer` is registered. The app still starts, and only `POST /api/flags/health` returns 503.
- **Backing fields:** `FlagConfiguration` maps some `Flag` properties to named backing fields with `HasField("_name")`. Don't replace those with the C# 14 `field` keyword: EF can't find the field, model building fails, and every integration test breaks while unit tests stay green.
- **EF Design package:** both Infrastructure and Api reference `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets=all`.
- **Azure resources** (dev):
  - resource group `rg-banderas-dev`;
  - Key Vault `kv-banderas-dev`;
  - App Insights `appi-banderas-dev`;
  - Azure OpenAI `aoai-banderas-dev`, with deployment `gpt-5-mini`.

  Secrets come from Key Vault at runtime. Set `Azure__KeyVaultUri=""` to skip it locally.

## Docs map

| File | Purpose | Update when |
|---|---|---|
| `Docs/current-state.md` | Current phase, next tasks, open known issues, guardrails | End of every PR |
| `Docs/roadmap.md` | Vision and phase plan | A phase completes or the plan changes |
| `Docs/architecture.md` | Layers, boundaries, design decisions and tradeoffs | An architectural decision changes |
| `Docs/Decisions/<feature>/` | `spec.md` (written before work, never edited after) + `implementation-notes.md` | Each feature |
| `Docs/Security/adr-input-security-model-v1.1.md` | Threat model and deferred mitigations | Changing the security boundary |
| `Docs/c4/` | LikeC4 diagrams (`npx likec4 start Docs/c4`) | Structure changes |
