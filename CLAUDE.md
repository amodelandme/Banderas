# CLAUDE.md — Banderas

Banderas is an Azure-native, .NET-first feature flag service (ASP.NET Core on .NET 10, EF Core + Postgres, Semantic Kernel + Azure OpenAI for AI Health Analysis). Hybrid vertical slices (ADR-0010), five projects:

| Project | Holds |
|---|---|
| `Banderas.Domain` | `Project`, `Environment`, `FlagDefinition` (owns its `EnvironmentConfig`s), value objects (`FlagKey`, `FlagName`, `FlagSalt`, `ScopeKey`, `VariationMenu`…), exception hierarchy. References nothing |
| `Banderas.Evaluation` | The shared evaluation engine (ADR-0005): `Evaluator`, `Ruleset`, `Rollout`, frozen `Bucketing` (ADR-0006). BCL only, references nothing; ships inside customers' apps in Phase 5 |
| `Banderas.Api` | Feature folders (`Features/<X>/`: controller, service, DTOs, validators), `Shared/`, persistence (`Infrastructure/Persistence`: DbContext, repositories, migrations, seeding), HTTP plumbing and health probes (`Infrastructure/Http`), people's JWT authentication and the `Caller` binder (`Infrastructure/Auth`), composition root. Layout: ADR-0010 |
| `Banderas.Tests` / `Banderas.Tests.Integration` | xUnit unit tests (engine, domain, validators, architecture tests) / HTTP tests on Testcontainers Postgres |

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

Run locally: `docker compose up -d`, then `Azure__KeyVaultUri="" dotnet run --project Banderas.Api --launch-profile http`. Management routes need a person's JWT: `dotnet user-jwts create --project Banderas.Api --role Admin --claim name="Your Name"` prints one (Development only; the signing key stays in your user secrets), and you send it as `Authorization: Bearer <token>`. Paste it into `@token` in `Requests/smoke-test.http` for the smoke requests. `/health/live` and `/health/ready` need no token.

- Analyzers and code style run in the build. A warning fails CI: fix it, don't suppress it without asking.
- After adding a package, commit the updated `packages.lock.json`.

## Branching

- Never commit to `dev`. Before implementing a ticket (e.g. with `/mattpocock-skills:implement`), create a branch off an up-to-date `dev` named `<type>/<issue#>-<slug>`, e.g. `feat/85-frozen-bucketing`. Types: `feat`, `fix`, `chore`, `docs`, `test`. A `PreToolUse` hook in `.claude/settings.json` blocks `git commit` on `dev`.

## Always-true rules

Dependency direction: `Banderas.Api` → `Banderas.Domain` and `Banderas.Api` → `Banderas.Evaluation`; Domain and Evaluation reference nothing, not even each other. Inside `Banderas.Api`, no feature folder references another, and only `Infrastructure/Persistence` touches `BanderasDbContext` (architecture tests in `Banderas.Tests/Architecture`). Request path: controller → feature service (`ProjectService`, `FlagService`, `FlagConfigService`, `FlagEvaluationService`, `FlagHealthService`, `AuditService`, `SdkKeyService`) → `ProjectRepository` / `FlagDefinitionRepository` / `AuditRepository` / `SdkKeyRepository`. Every management change adds its one audit entry (`Shared/AuditTrail`) after the change succeeds, saved in the same `SaveChangesAsync`. Evaluation: `FlagEvaluationService` builds a `Ruleset` and calls `Evaluator.Evaluate`. Reasons: `Docs/architecture.md`.

- **DTO boundary.** No Domain entity appears in a controller signature or a service's public signature: services take request DTOs or route keys and return response DTOs. `FlagEvaluationService` takes the engine's `EvaluationContext`, which is engine input, not an entity.
- **Fail closed.** A broken or missing config evaluates to Reason Error with an error code and no Variation and no value; the caller serves its own Default Value (the API has no `defaultValue` field). The engine never throws for bad data.
- **Sanitization.** Through `InputSanitizer.Clean()` / `CleanCollection()` only, never inline. Names, descriptions, tags and new keys are cleaned and validated on the cleaned value. Evaluation inputs (user ID, roles) are rejected (400) when cleaning would change them, and reach the engine unchanged. Non-HTTP input surfaces (seeds, CLI, jobs) call it themselves. AI-bound text also goes through `IPromptSanitizer`. Never sanitize rollout JSON or Variation keys that refer to the menu.
- **Naming.** The Flag Key is the permanent programmatic identity: immutable, unique per Project, never reused after archiving, and an input to bucketing. The Flag Name is free display text, and renaming it (`PUT …/flags/{key}`) moves no Bucket.
- **Bucketing is frozen** (ADR-0006). Any change to `Bucketing` needs a new ADR and a versioned scheme; the golden vectors in `Banderas.Tests/EvaluationEngine` must keep passing.
- **Regex.** Prefer `[GeneratedRegex]` over `new Regex(...)`. Anchor validation regexes with `\z`, never `$`: in .NET `$` also matches before a final `\n`, so `^[a-z]+$` accepts `"on\n"` (KI-010, #155).
- **`var`.** Only when the type is apparent from a `new` expression. Factory and validator calls get explicit types (IDE0008, fails CI).
- **Auth.** No endpoint is anonymous except `/health/live` and `/health/ready` (`AnonymousEndpointTests`). Management controllers carry `[Authorize(Policy = AuthPolicies.…)]`; mutating actions take a `Caller` parameter (bound from the JWT) and pass it to their service (ADR-0012). The evaluate route takes an SDK Key, never a JWT (`AuthPolicies.SdkKey`), and is the only route with CORS.
- **Scope.** Respect the "not now" guardrails in `Docs/current-state.md` (no SDK, Ruleset or OFREP endpoints, Segments, Redis or UI yet).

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
