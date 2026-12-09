# CLAUDE.md — Banderas

<!-- Root file = facts needed in EVERY session. Rules for one project live in
     .claude/rules/ (path-scoped, load only when matching files are touched).
     Multi-step procedures belong in skills. Keep this file under ~60 lines. -->

Banderas is an Azure-native, .NET-first feature flag service (ASP.NET Core on .NET 10, EF Core + Postgres, Semantic Kernel + Azure OpenAI for AI health analysis). Clean Architecture, six projects:

| Project | Holds |
|---|---|
| `Banderas.Domain` | `Flag` entity, value objects, enums, repository/strategy interfaces, exception hierarchy |
| `Banderas.Application` | `BanderasService`, `FeatureEvaluator`, strategies, DTOs, validators, sanitizers, `IAiFlagAnalyzer` |
| `Banderas.Infrastructure` | EF Core repository + converters + migrations, `DatabaseSeeder`, `AiFlagAnalyzer`, telemetry |
| `Banderas.Evaluation` | Shared evaluation engine (ADR-0005), BCL only, no project references: frozen `Bucketing` (ADR-0006) |
| `Banderas.Api` | Controllers, `GlobalExceptionMiddleware`, `RouteParameterGuard`, OpenAPI/Scalar, composition root |
| `Banderas.Tests` / `Banderas.Tests.Integration` | xUnit unit tests / HTTP tests on Testcontainers Postgres |

## Commands

CI runs these (`.github/workflows/ci.yml`). Run them before calling work done.

```bash
dotnet tool restore                      # installs CSharpier
dotnet restore Banderas.sln              # lock files are enforced (RestorePackagesWithLockFile)
dotnet csharpier check .                 # format gate — `dotnet csharpier format .` to fix
dotnet build Banderas.sln --no-restore -p:TreatWarningsAsErrors=true
dotnet test Banderas.sln --filter "Category!=Integration"   # unit
dotnet test Banderas.sln --filter "Category=Integration"    # integration — needs Docker
```

Mutation testing of `Banderas.Evaluation` is on demand only (not in CI): `cd Banderas.Tests && dotnet stryker`, or the `Mutation Testing` workflow. Baseline: `Docs/current-state.md`.

Run locally: `docker compose up -d`, then `Azure__KeyVaultUri="" dotnet run --project Banderas.Api --launch-profile http`. Smoke requests: `Requests/smoke-test.http`.

- Analyzers and code style run in the build. A warning fails CI: fix it, don't suppress it without asking.
- After adding a package, commit the updated `packages.lock.json`.

## Branching

- Never commit to `dev`. Before implementing a ticket (e.g. with `/mattpocock-skills:implement`), create a branch off an up-to-date `dev` named `<type>/<issue#>-<slug>`, e.g. `feat/85-frozen-bucketing`. Types: `feat`, `fix`, `chore`, `docs`, `test`. A `PreToolUse` hook in `.claude/settings.json` blocks `git commit` on `dev`.

## Always-true rules

Dependency direction is Api → Application → Domain ← Infrastructure. Request path: Controller → `IBanderasService` → `FeatureEvaluator` → `IRolloutStrategy`, with `IBanderasRepository` for persistence. `/api/v1` evaluation: `FlagEvaluationController` → `IFlagEvaluationService` → Ruleset → `Banderas.Evaluation` engine. Reasons: `Docs/architecture.md`.

- **DTO boundary.** `Flag` never appears in an `IBanderasService` signature. `FeatureEvaluationContext` is the one ratified exception.
- **Fail closed.** Bad or missing strategy config evaluates to `false`. (From Phase 2, ADR-0005: it gives reason Error with no value, and the caller serves its own default value; the API has no `defaultValue` field.)
- **Sanitization.** Only through `InputSanitizer.Clean()` / `CleanCollection()`, never inline. Non-HTTP input surfaces (seeds, CLI, jobs) call it themselves. AI-bound text also goes through `IPromptSanitizer`. Never sanitize `StrategyConfig` JSON.
- **Naming.** Until Phase 2 adds an immutable `Key` (ADR-0001), `Flag.Name` is both display label and programmatic key, so don't add a rename endpoint.
- **Regex.** Prefer `[GeneratedRegex]` over `new Regex(...)`.
- **`var`.** Only when the type is apparent from a `new` expression. Factory and validator calls get explicit types (IDE0008, fails CI).
- **Scope.** Respect the "not now" guardrails in `Docs/current-state.md` (no auth, targeting, SDK endpoints, Redis or UI yet).

## Gotcha

- The connection string uses `Host=postgres` (the Docker Compose service name). Don't change it to `localhost` (KI-007).

## Docs map

| File | Update when |
|---|---|
| `Docs/current-state.md` — phase, next tasks, known issues, guardrails | Any of those four change |
| `Docs/roadmap.md` — vision and phase plan | A phase completes or the plan changes |
| `Docs/architecture.md` — layers, decisions, tradeoffs | An architectural decision changes |
| GitHub issues — spec issue + sub-issue tickets | Each feature. The spec issue body is frozen once work starts (changes go in comments); check its code samples against the real DTO/entity property names. Implementation notes go in a comment on the spec issue |
| `Docs/Decisions/<feature>/` — archive of pre-GitHub-issues feature docs | Never. Read-only; don't add new feature folders |
| `Docs/Decisions/adr/` — numbered ADRs | A hard-to-reverse cross-cutting decision is made |
| `Docs/agents/*.md` — agent-skill config | The tracker, labels or doc layout change |
| `Docs/Security/adr-input-security-model-v1.1.md` — threat model | Changing the security boundary |
| `Docs/c4/` — LikeC4 diagrams (`npx likec4 start Docs/c4`) | Structure changes |

## Agent skills

### Issue tracker

GitHub Issues on `amodelandme/Banderas`, via `gh`. Feature specs and implementation notes live in issues, not in the repo. See `Docs/agents/issue-tracker.md`.

### Triage labels

The five default labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `Docs/agents/triage-labels.md`.

### Domain docs

Single-context: root `GLOSSARY.md`, numbered ADRs in `Docs/Decisions/adr/`. See `Docs/agents/domain.md`.
