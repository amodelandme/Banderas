# Architecture — Banderas

> Why the system is shaped the way it is. The enforceable rules are summarized in
> `CLAUDE.md`. Diagrams live in `Docs/c4/`; the threat model is in
> `Docs/Security/adr-input-security-model-v1.1.md`. Product vision: `Docs/roadmap.md`.
> Numbered decisions: `Docs/Decisions/adr/`. Domain terms: `GLOSSARY.md`.
>
> This file describes the system as built. Phase 2 reshapes much of it; see "Planned
> evolution" below.

---

## Overview

Banderas evaluates feature flags deterministically, per environment, through pluggable
rollout strategies. It follows Clean Architecture with one-way dependencies:

```text
Banderas.Api ──▶ Banderas.Application ──▶ Banderas.Domain ◀── Banderas.Infrastructure
```

The old `/api/evaluate` path (left) stays until #94 removes it. `/api/v1` evaluation (right) runs the
shared engine.

```text
[ Client ]
    ↓  HTTP
[ API — controllers, validation, ProblemDetails middleware ]   DTOs only
    ↓
[ Application — IBanderasService ]   [ Application — IFlagEvaluationService ]   DTO ↔ domain mapping
    ↓                  ↘                   ↓ builds a Ruleset
[ FeatureEvaluator ]  [ IAiFlagAnalyzer ]  [ Banderas.Evaluation — Evaluator ]   shared with the SDK
  → IRolloutStrategy    → Azure OpenAI
    ↓                                      ↓
[ IBanderasRepository / IProjectRepository / IFlagDefinitionRepository → EF Core → Postgres ]
```

---

## Layers

### API (`Banderas.Api`)

- Thin controllers: `BanderasController` (`/api/flags` CRUD plus `POST /api/flags/health`)
  and `EvaluationController` (`POST /api/evaluate`, removed in #94), plus the `/api/v1` controllers,
  among them `FlagEvaluationController`
  (`POST /api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate`). No business
  logic and no domain knowledge.
- Mutating actions call `IValidator<T>.ValidateAsync()` manually at the top. An invalid
  request returns `400 ValidationProblemDetails` before any service code runs.
- `RouteParameterGuard` applies an allowlist to `{name}` route parameters.
- `GlobalExceptionMiddleware` maps exceptions to RFC 9457 ProblemDetails
  (`application/problem+json`):
  - `BanderasException` subtypes go to 400, 404 or 409;
  - `AiAnalysisUnavailableException` goes to 503;
  - anything else goes to 500 with no internal details.
- `ProblemResponses` builds every error ProblemDetails, so the middleware and a controller that
  answers an error itself (the evaluate 404 with its `errorCode` extension) share one shape.
- OpenAPI at `/openapi/v1.json`, with the Scalar UI at `/scalar/v1`.

### Validation + sanitization (`Banderas.Application/Validators`)

- **Request validators:** `CreateFlagRequestValidator`, `UpdateFlagRequestValidator`,
  `EvaluationRequestValidator` and `FlagHealthRequestValidator`.
- **Shared rule sets:**
  - `StrategyConfigRules` delegates to `StrategyConfigFactory`;
  - `VariationMenuRules` checks the variation menu invariants.
- **Strategy config validators:** one `IStrategyConfigValidator` per strategy (None,
  Percentage, RoleBased).
- **`InputSanitizer`** is the single source of truth for string cleanup. It trims and strips
  ASCII control characters below 0x20, except tab.

**Two input models.** Most inputs are cleaned twice (below). Evaluation inputs on `/api/v1` are
**rejected, never cleaned**: `EvaluateFlagRequestValidator` returns 400 for a user ID or role that
`InputSanitizer.Clean()` would change, and the engine gets the exact value. The SDK runs the same
engine with no server to clean its input, so silent cleaning on the server would bucket a user
differently there and in the SDK (input security model, Phase 2 amendment).

**Why sanitize in two places (everything else).** FluentValidation v12 removed `.Transform()`, so validators
clean values inside `Must()` lambdas. That validates the cleaned value but doesn't change the
DTO. Without a second pass in the service, `" Admin "` would pass validation but reach
`RoleStrategy` unchanged, and the `HashSet` lookup would fail. Users who should get the
feature would silently be denied. So `BanderasService` cleans values again before persisting
(and before evaluating on the old `/api/evaluate`). Both places call the same helper. The cost is negligible: O(n) work with
no I/O.

**What sanitization does not cover:**
- **AI prompts:** these have their own layer, `IPromptSanitizer`.
- **Non-HTTP input surfaces** (seeds, CLI, jobs): each must call `InputSanitizer` itself.
- **`StrategyConfig` JSON:** never sanitized. It is stored verbatim, and only its length and
  structure are validated.

**Environment validity is guarded in the service on purpose.** Every service method that
takes an `EnvironmentType` calls `EnvironmentRules.RequireValid()`, which rejects the
`None = 0` sentinel. On the evaluation path, the `FeatureEvaluationContext` constructor
enforces the same rule.
- GET endpoints bind the environment from the query string with no validator, so this guard
  is the only enforcement there.
- The request DTO validators also carry a `NotEqual(None)` rule as defense in depth.

This is a deliberate exception to "validate at the boundary". The check is one line, and
putting it in the service means any future non-HTTP caller gets it automatically.

**Input limits:**

| Field | Limit |
|---|---|
| `Name` | 100 chars, `^[a-zA-Z0-9\-_]+$` |
| `StrategyConfig` | 2,000 chars |
| `Description` | 500 chars |
| `Tags` | 20 entries × 50 chars, `^[a-z0-9\-_]+$` after lowercasing |
| `UserId` | 256 chars |
| `UserRoles` | 50 entries × 100 chars |
| Variations | 1–20 per flag; key `^[a-z0-9\-_]+$` ≤ 50 chars; value ≤ 2,000 chars |

### Application (`IBanderasService`)

- Orchestrates the use cases: CRUD, evaluation and AI health analysis. It works with the
  repository, the evaluator, telemetry and the AI analyzer.
- **Boundary rule:** `IBanderasService` speaks only in DTOs.
  - `Flag` is constructed, mutated and mapped (`FlagMappings.ToResponse()`) inside
    `BanderasService`, and never leaves it.
  - The one ratified exception is `IsEnabledAsync(flagName, FeatureEvaluationContext)`. The
    context is an immutable domain value object, not an entity.
- Rebuilds `FeatureEvaluationContext` from sanitized values before evaluating, so hashing
  and role lookups stay consistent.
- Checks `Flag.IsEnabled` before calling the evaluator. The evaluator doesn't check this
  itself (see below).

### Application (`IFlagEvaluationService`, Phase 2)

- Takes the engine's `EvaluationContext` (no `FeatureEvaluationContext`, no `Flag` in its
  signature) and returns `FlagEvaluationResponse`, the Evaluation Detail as a DTO.
- Resolves the Project and Environment (unknown → 404), loads the non-archived
  `FlagDefinition`, and builds a Ruleset holding only that Flag's config for the Environment.
- Calls `Evaluator.Evaluate` with the context unchanged. The engine checks on/off itself.
- Logs and tracks Flag Key, Environment, Reason, Variation key and error code. The user ID is
  logged only through `UserIdFingerprint.Of()`.

### Evaluation engine (`FeatureEvaluator`)

- A pure strategy dispatcher: `Dictionary<RolloutStrategy, IRolloutStrategy>`. No I/O and no
  side effects.
- **Precondition (KI-002):** callers must check `Flag.IsEnabled` first. This is documented in
  XML comments but not enforced by a guard clause. If a second caller is ever added,
  reconsider adding the guard.

### Strategies (`IRolloutStrategy`)

- **The three strategies:**
  - `NoneStrategy` always returns true;
  - `PercentageStrategy` uses SHA-256 bucketing into 100 buckets;
  - `RoleStrategy` does a case-insensitive role match.
- They are stateless singletons. Each one is paired with an `IStrategyConfigValidator` that
  defines its config shape.
- All strategies **fail closed**: null, malformed or out-of-range config evaluates to
  `false`.

### Domain (`Banderas.Domain`)

- **`Flag`** has private setters and is changed only through concern-named mutations:
  - `Reconfigure` atomically replaces enabled state, strategy type and config;
  - `UpdateName`;
  - `UpdateMetadata` sets description and tags;
  - `UpdateVariations` replaces the whole variation menu at once;
  - `Archive`.

  Every mutation guards against an archived flag (archived is terminal and throws
  `FlagDomainException`, which maps to 409) and bumps `UpdatedAt`. `Version` is an
  optimistic-concurrency token; a conflict raises `FlagConcurrencyException`.
- **Value objects:**
  - `StrategyConfig` (`ValidatedFor` + `RawJson`). `Flag` requires
    `config.ValidatedFor == StrategyType`, so a config can't be attached to the wrong
    strategy.
  - `Variation` (`Key`, `Kind`, `Value`). Validates itself when constructed. `Flag` checks
    the menu as a whole: non-empty, at most 20, a single `Kind`, unique keys and unique
    values.
  - `FeatureEvaluationContext`: immutable, with guard clauses.
- **Enums:**
  - `RolloutStrategy`;
  - `EnvironmentType` (`None = 0` is a sentinel);
  - `VariationKind`. Its names are the wire contract, so CA1720 is suppressed.
- **Principle:** the domain is never in an invalid state.

### Infrastructure (`Banderas.Infrastructure`)

- **Repository:** `BanderasRepository` over EF Core + Npgsql. Reads filter out archived
  flags. Only parameterized queries are allowed.
  - Retrieval is split by intent. `GetByNameReadOnlyAsync` (`AsNoTracking`) serves
    evaluation and GETs. `GetByNameForUpdateAsync` returns a tracked entity for mutation
    paths that end in `SaveChangesAsync`.
- **Column mapping:**
  - enums are stored as strings;
  - `StrategyConfig`, `Tags` and `Variations` are `jsonb` columns, using value converters;
  - `Description` is `varchar(500)`.
- **Backing fields for converters:** EF value converters can't read sibling properties. So
  `StrategyConfig` maps through a named backing field, and its getter fixes up
  `ValidatedFor` from `StrategyType`.
- **Uniqueness:** a partial unique index on `(Name, Environment) WHERE IsArchived = false`.
  - Archived flags don't block reusing a name.
  - `ExistsAsync` is checked first, and a constraint violation raises
    `DuplicateFlagNameException`. Together these make name uniqueness safe against races
    (TOCTOU).
- **Migrations are zero-downtime.** For example, `AddFlagVariations` adds the column with a
  temporary default, backfills an `[off, on]` Boolean menu, then drops the default.
- **`DatabaseSeeder`** seeds demo flags in Development: six old-model rows (until #94) and four
  flag definitions in the `default` Project, whose rollouts the engine validates before they are
  stored. Seed provenance is an `IsSeeded` shadow property on both tables, so it stays out of
  the domain. A second start adds nothing; `SEED_RESET=true` deletes and re-creates seeded rows
  and skips Keys a manual flag holds. Archived seeded definitions are kept, so their Keys stay
  taken.
- **`AiFlagAnalyzer`** uses Semantic Kernel + Azure OpenAI.
  - All failures are wrapped as `AiAnalysisUnavailableException`.
  - It checks model output before returning: a non-empty summary, every input flag covered,
    and only documented status values.
  - `UnavailableAiFlagAnalyzer` is registered when no endpoint is configured, so the app
    still starts and only the AI endpoint returns 503.
- **Azure:** Key Vault supplies secrets through `DefaultAzureCredential`. Application
  Insights receives a `flag.evaluated` custom event per old-route evaluation, and
  `flag.evaluated.v1` per `/api/v1` evaluation.

---

## Request flows

### Evaluate — `POST /api/evaluate`

1. `EvaluationController` validates `EvaluationRequest`. If invalid, it returns 400.
2. The controller builds `FeatureEvaluationContext`, which guards the environment, and calls
   `IBanderasService.IsEnabledAsync`.
3. The service sanitizes `UserId` and `UserRoles` and loads the `Flag` for
   `(name, environment)`. If it isn't found, the response is 404.
4. If the flag is disabled, the result is `false`, and it is logged and tracked.
5. Otherwise `FeatureEvaluator` dispatches on `Flag.StrategyType` and the strategy returns a
   bool.
6. The result is logged and sent as telemetry, and the controller returns
   `{ "isEnabled": bool }`.

### Evaluate — `POST /api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate`

```text
FlagEvaluationController ─ RouteParameterGuard, EvaluateFlagRequestValidator (reject uncleaned) ─▶ 400
        │ EvaluationContext(userId, roles), unchanged
        ▼
FlagEvaluationService ─ Project / Environment unknown ─▶ 404
        │ Ruleset { the Flag + this Environment's config }   (missing config → on, no rollout)
        ▼
Evaluator.Evaluate ─▶ Evaluation Detail ─▶ log + telemetry
        │
        ▼
ErrorCode FlagNotFound ─▶ 404 ProblemDetails { errorCode: "FlagNotFound" }
anything else          ─▶ 200 { flagKey, variationKey, value (real JSON), reason, errorCode, errorMessage }
```

- On Reason Error the response has no Variation and no value: the calling application serves
  its own **Default Value**. The request has no `defaultValue` field (OFREP shape).
- A Flag with no config in the Environment fails closed: it is evaluated as on with no
  rollout, which the engine answers with Reason Error / `ParseError`.

### Create — `POST /api/flags`

1. `BanderasController` validates `CreateFlagRequest`, including the strategy-config and
   variation-menu rules. If invalid, it returns 400.
2. The service checks the environment and sanitizes the name. It normalizes tags (cleaned,
   lowercased, deduplicated) and the description (blank becomes null).
3. `StrategyConfigFactory.Create()` builds the typed config. The `Flag` constructor enforces
   the invariants.
4. The repository runs `AddAsync` + `SaveChangesAsync`. A duplicate name gives 409.
5. The service maps the result to `FlagResponse`. The controller returns `201 Created`.

### AI health — `POST /api/flags/health`

1. The service loads non-archived flags across all environments
   (`GetAllAsync(environment: null)`).
2. Every operator-authored string goes through `IPromptSanitizer` before being added to the
   prompt payload:
   - name, `StrategyConfig`, description, tags;
   - variation keys and values.

   The sanitizer normalizes newlines, redacts override phrases, strips role markers and
   caps length.
3. The system prompt declares all flag data inert, and the model's output is validated
   before a 200 is returned.

---

## Security model (summary)

The full model is in `Docs/Security/adr-input-security-model-v1.1.md`.

**Threat actors, most likely first:**
1. misconfigured or malicious SDK clients;
2. scanners and bots;
3. probing developers;
4. insiders with API access.

| Threat | Mitigation in place |
|---|---|
| Malformed / oversized input | Manual FluentValidation, length and count limits |
| Whitespace / control characters | `InputSanitizer` in validators and the service; on `/api/v1` evaluate, rejected (400) |
| SQL injection | EF Core parameterized queries only |
| Mass assignment | `sealed record` DTOs |
| StrategyConfig injection | Per-strategy structural validation + 2,000-char cap |
| Env sentinel bypass | `EnvironmentRules` / `FeatureEvaluationContext` guard |
| Prompt injection | `IPromptSanitizer` + an inert-data system prompt + output validation |
| Error leakage | ProblemDetails with no stack traces |

| Deferred | Phase | Why |
|---|---|---|
| Authentication / authorization | 3 | Needs a deployment identity model |
| Rate limiting | 3 | Meaningful limits need caller identity |
| Audit logging | 3–4 | Needs identity |
| Network hardening (Key Vault, App Insights) | 8 | Production deployment work |

---

## Design principles and tradeoffs

- **DTO boundary at the service.**
  - *Benefit:* controllers stay stable while the domain evolves, and mapping lives in one
    place.
  - *Cost:* mapping overhead, and the `EnvironmentType` enum still appears on the interface.
- **Strategy pattern with registry dispatch.**
  - *Benefit:* a new strategy is one `IRolloutStrategy`, one `IStrategyConfigValidator` and
    a DI registration. The evaluator, `Flag`, the factory and the converter don't change.
- **Typed `StrategyConfig` stored as `jsonb`.**
  - *Benefit:* each strategy owns its config shape, so a config change needs no schema
    migration. Mismatches are rejected in the domain.
  - *Cost:* the backing-field reconciliation pattern. Strategies still fail closed at
    evaluation time as defense in depth.
- **Deterministic evaluation.**
  - SHA-256 bucketing gives the same result across restarts and servers.
  - On the old route, sanitization means `" user-123 "` and `"user-123"` hash to the same
    bucket. On `/api/v1`, `" user-123 "` is rejected, so the server and the SDK always hash the
    same bytes.
- **Fail closed.**
  - A misconfigured flag disables the feature rather than granting it by mistake.
  - Missing a feature is better than receiving one the user shouldn't have.
- **One record per environment.** *(Replaced in Phase 2 by a flag definition plus a config
  per Environment: ADR-0001, ADR-0002.)*
  - `(Name, Environment)` is a flag's identity. Evaluation is a single-row lookup and the
    schema stays flat.
  - *Cost:* cross-environment views and promotion workflows have to coordinate several rows.
  - LaunchDarkly instead embeds all environments in one document, optimizing for dashboards.
    We optimize for evaluation, the main read path.
  - Environment-agnostic metadata (`Description`, `Tags`, and eventually `Variations`)
    currently lives on each per-environment row. It moves to `FlagDefinition` with the
    planned aggregate split.
- **Repository over direct `DbContext`, and layering over simplicity.**
  - *Cost:* more boilerplate.
  - *Benefit:* testability and independent evolution of each layer. The cost is accepted for
    long-term maintainability.
- **Testability.**
  - Strategies and validators are pure, so no DI is needed to test them.
  - The repository and service are interfaces.
  - Integration tests replace AI with stubs and run against a real Postgres in a container.

---

## Planned evolution

These aren't built yet. Phases are tracked in `Docs/roadmap.md`, and the reasons are in the
ADRs.

- **Model reset (Phase 2).**
  - Flags belong to a Project, and Environments are per-project rows with an "is
    production" marker. `EnvironmentType` and `EnvironmentRules.RequireValid()` go away
    (ADR-0002).
  - `FlagDefinition` (Key, Name, description, tags, variations, salt, archived) is split from
    `FlagEnvironmentConfig` (on/off, off variation, rollout, version) (ADR-0001).
  - An immutable Flag Key, `^[a-z0-9][a-z0-9._-]{0,99}$`, unique per Project and never
    reused. Name becomes free display text of up to 200 characters. Archiving retires the
    whole flag.
  - Each environment's rollout is one self-describing `jsonb` document with a `"type"`
    discriminator, read into typed records by System.Text.Json polymorphism. The
    `StrategyType` column, `StrategyConfigConverter` placeholder and the reconciling getter
    in `Flag.StrategyConfig` go away.
  - Routes move to `/api/v1/projects/{project}/...`.
- **Shared evaluation engine (Phase 2).**
  - `Banderas.Evaluation` has no EF Core, ASP.NET or Azure dependency. It evaluates a
    Ruleset and returns an Evaluation Detail (variation, value, reason, error code). The
    server and the SDK both use it (ADR-0005).
  - The engine checks on/off itself. Disabled serves the off variation; a bad config gives
    reason Error with no value, and the caller serves its own default value (over HTTP, the
    client application does this: the API has no `defaultValue` field).
  - Bucketing is frozen: SHA-256 of Key + salt + user ID, a specified byte order, 10,000
    buckets, and golden test vectors (ADR-0006).
- **Service split (Phase 2).** `IBanderasService` becomes `IFlagManagementService`,
  `IFlagEvaluationService` and `IFlagHealthService`, each with only its own dependencies.
  Evaluation takes the engine's context type, which retires the `FeatureEvaluationContext`
  exception to the DTO boundary.
- **Security planes (Phase 3).** JWTs from any OIDC provider for people (Entra ID by
  default); per-Environment Server Keys and Client Keys for applications; rate limits
  partitioned by identity or key; an audit log written in the same transaction
  (ADR-0007, ADR-0008).
- **Targeting (Phase 4).** Attribute rules (`in`, `notIn`, `startsWith`, `endsWith`,
  `contains`, `greaterThan`, `lessThan`; clauses ANDed, rules ORed), user ID lists and
  weighted splits, all as Ruleset data evaluated by the shared engine.
- **Delivery (Phase 5).** Server SDKs download a versioned Ruleset with ETags and evaluate
  locally. Browsers and mobile apps use OFREP bulk evaluation. SDKs send Evaluation
  Summaries. The server keeps one in-memory Ruleset per Environment, invalidated on write
  (ADR-0003, ADR-0004).
- **Insight and AI (Phase 6).** Flag-debt signals are computed in code; the model only ranks
  and explains candidates. A Roslyn-based CLI proposes cleanup PRs. AI never changes flags
  (ADR-0009).
- **Devcontainer (Phase 7).** Docker Compose starts the devcontainer and Postgres together,
  which removes the network-join workaround (KI-007).
