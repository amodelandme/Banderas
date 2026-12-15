# ADR: Input Security Model — v1.1

**Status:** Accepted — Phase 1 scope
**Date:** 2026-03-28
**Supersedes:** [v1.0](adr-input-security-model-v1.0.md)
**Supersedes because:** FluentValidation v12 removed `.Transform()` and the
`FluentValidation.AspNetCore` package was deprecated. The sanitization and
auto-validation wiring described in v1.0 Mitigations 1 and 2 was updated in
PR #30 to use manual `ValidateAsync()` in controllers and `Must()` lambdas for
sanitization-aware rules. All other mitigations, threat actors, and deferred
decisions are unchanged from v1.0.
**Related PR:** `Docs/Decisions/fluent-validation - PR#30/`
[Pull Request #XX](https://github.com/amodelandme/Banderas/pull/xx)

**Phase 2 amendment (#91, #96):** the model reset (#84) replaced every endpoint
this ADR analysed with `/api/v1/projects/...`, removed the strategy classes and
`StrategyConfig`, and moved the code into `Banderas.Api` feature folders
(ADR-0010). The threat actors, assets and deferred decisions below still hold. The
endpoint analysis and mitigations describe the current API; "What Changed from
v1.0" and "Why Two-Point Sanitization" are kept as the record of Phase 1.

**Phase 3 amendment (#122, #123–#128):** the API is no longer anonymous. It has
two security planes (ADR-0007): people send a JWT from an OIDC provider and act by
role, applications send an SDK Key for one Environment. Management changes are
audited and every caller is rate limited. See "Two Security Planes" below; the
deferred decisions on authentication, rate limiting and audit logging are resolved.

---

## Table of Contents

- [Context](#context)
- [What Changed from v1.0](#what-changed-from-v10)
- [Assets We Are Protecting](#assets-we-are-protecting)
- [Threat Actors](#threat-actors)
- [Attack Surface — Endpoint Analysis](#attack-surface--endpoint-analysis)
- [Two Security Planes (Phase 3)](#two-security-planes-phase-3)
- [Mitigations In Place — Phase 1](#mitigations-in-place--phase-1)
- [Consciously Deferred Decisions](#consciously-deferred-decisions)
- [Known Issues](#known-issues)
- [Consequences of This Decision](#consequences-of-this-decision)

---

## Context

Banderas exposes a REST API that accepts untrusted input across four
endpoints. As of Phase 1, the API has no authentication layer — it is assumed to
run in a controlled environment (local dev, internal network) rather than open
internet. The API is designed to become publicly accessible in Phase 3, and an
AI analysis endpoint (Phase 1.5) will embed stored flag data into AI model
prompts, introducing a qualitatively different threat model from standard HTTP
input handling.

This ADR documents the threat model, the mitigations applied in Phase 1 as
actually implemented, and the security decisions deferred to later phases.

---

## What Changed from v1.0

| Area | v1.0 (Designed) | v1.1 (Implemented) | Reason |
|---|---|---|---|
| Validation wiring | `AddFluentValidationAutoValidation()` via `FluentValidation.AspNetCore` | Manual `ValidateAsync()` in controllers | `FluentValidation.AspNetCore` deprecated |
| Sanitization mechanism | `.Transform()` in validators | `Must()` lambdas calling `InputSanitizer.Clean()` | `.Transform()` removed in FluentValidation v12 |
| Sanitization scope | Validator only (via `.Transform()`) | Validator + service layer (two-point) | `.Transform()` doesn't mutate DTO; service must sanitize independently |
| Validator registration | `AddValidatorsFromAssemblyContaining` | Explicit `AddScoped<IValidator<T>, TValidator>()` | `DependencyInjectionExtensions` is a separate package not bundled in core |

### Why Two-Point Sanitization

FluentValidation v12 validators validate the cleaned value via `Must()` lambdas
but do not mutate the DTO — the service layer receives the original unsanitized
value. Without service-layer sanitization, `" Admin "` would pass validation after
being cleaned to `"Admin"` in the `Must()` check, but `RoleStrategy` would receive
`" Admin "` and the `HashSet` lookup would silently fail, denying a legitimate user.

`InputSanitizer` is a shared static helper (today `Banderas.Api/Shared/`).
Validators call it inside `Must()` lambdas, and services call it again before
persisting. Same function, two call sites, one source of truth. (Phase 1 also
cleaned evaluation inputs this way; Phase 2 rejects them instead, see Mitigation 2.)

---

## Assets We Are Protecting

| Asset | Why It Matters |
|---|---|
| **Flag configuration** | Flags control feature availability — corruption could disable features or grant unintended access |
| **Evaluation correctness** | Evaluation results drive runtime behavior — manipulated inputs could route wrong users to wrong features |
| **Rollout integrity** | Operator-written JSON parsed by the engine on every evaluation, on the server and later in the SDK — highest-risk input in the system |
| **Application logs** | Contain flag names, user IDs, evaluation decisions — log injection corrupts audit trails |
| **AI prompts (Phase 1.5)** | Flag data embedded into AI model prompts — stored malicious content could hijack model instructions |
| **SDK Keys (Phase 3)** | A Server Key reads every Flag of its Environment; a leak lets anyone evaluate as that application |
| **Audit log (Phase 3)** | The record of who changed what. Holds personal data: each actor's user ID and display name |

---

## Threat Actors

Ranked by likelihood, from most to least probable:

### 1. Misconfigured or Malicious SDK Clients — *Highest Likelihood*
Primary consumers calling the evaluate endpoint at high frequency. Misconfigured clients
are the most probable source of bad data. Malicious clients could send oversized
payloads or craft rollout documents designed to survive storage and cause harm
when processed.

**Primary concern:** Malformed input, oversized payloads, rollout injection.

### 2. Automated Scanners and Bots — *High Likelihood*
Any endpoint exposed beyond localhost attracts automated scanners within hours.
Without authentication, every endpoint is a valid target for enumeration.

**Primary concern:** Injection probing, endpoint enumeration, payload fuzzing.

### 3. Curious or Probing External Developers — *Medium Likelihood*
Developers who discover the API will explore it manually. Some will probe for
misconfigured permissions or information leakage in error responses.

**Primary concern:** Verbose error messages leaking internal structure.

### 4. Insider Threats (Developers with API Access) — *Lower Likelihood, Higher Impact*
Before Phase 3, any developer with network access could mutate any flag with no
record. Lowest probability, highest impact.

**Primary concern:** Unaudited flag mutations, no identity attached to changes.
**Since Phase 3:** every change needs a JWT with a role allowed to make it, and
leaves an append-only audit entry naming the person. What remains: an Admin can do
everything an Admin may, and someone with direct database access is out of scope.

---

## Attack Surface — Endpoint Analysis

Every route is under `/api/v1/projects`, except `GET /api/v1/audit`. Every
management route needs a person's JWT with a Banderas role (401 without one, 403
without the role the action needs); evaluate needs an SDK Key. Every request DTO rejects unknown fields
(`JsonUnmappedMemberHandling.Disallow`, 400), and every `{project}`,
`{environment}` and `{key}` route value is checked by `RouteParameterGuard`
against its key pattern (400) before any service code runs.

### `POST /` and `POST /{project}/environments` — Projects and Environments

| Field | Risk | Mitigation |
|---|---|---|
| `key` | Path traversal, log injection, ambiguous routes | Cleaned, then `^[a-z0-9][a-z0-9-]{0,49}$`; immutable; unique (409) |
| `name` | Log injection, oversized value | Cleaned, 1–200 chars |

### `POST /{project}/flags` and `PUT /{project}/flags/{key}` — flag definitions

| Field | Risk | Mitigation |
|---|---|---|
| `key` (create only) | Path traversal, log injection, Key reuse | Cleaned, then `^[a-z0-9][a-z0-9._-]{0,99}$`; immutable; plain unique index on (Project, Key), so an archived Key is never reused (409) |
| `name` | Log injection, oversized value | Cleaned, 1–200 chars |
| `description`, `tags` | Oversized values, injection into AI prompts | Cleaned; 500 chars; 20 tags × 50 chars, `^[a-z0-9\-_]+$`; `IPromptSanitizer` before any prompt |
| `variations` | Oversized menu, mixed kinds | 1–20 entries, one kind, key `^[a-z0-9\-_]+$` ≤ 50, value ≤ 2,000; removing a Variation in use or changing kind while on is 409 |
| `salt` | Tampering with Bucket assignment | Server-generated, never accepted: an unknown field (400) |

### `PUT /{project}/flags/{key}/environments/{environment}` — environment config

| Field | Risk | Mitigation |
|---|---|---|
| `rollout` | JSON injection, oversized payload, references to missing Variations | Parsed by the engine (`Rollout.Parse`) into typed records, never executed; unknown fields rejected anywhere in the document; max 32 KB (bytes of UTF-8), and for `rules` at most 50 Rules, 10 Conditions per Rule, 500 values per Condition, 256 characters per value (the writer's limits, never the engine's); Variation keys checked against the stored menu (400). Never sanitized, stored in canonical form |
| `offVariation` | Reference to a missing Variation | Must match the menu exactly (400) |

### `POST /{project}/environments/{environment}/flags/{key}/evaluate` — EvaluateFlagRequest (#91)

| Field | Risk | Mitigation |
|---|---|---|
| `userId` | Log injection, oversized value, server and SDK hashing different bytes | Optional, max 256 chars. **Rejected (400) if `InputSanitizer.Clean(value) != value`**, never cleaned. Logged only as an 8-character SHA-256 fingerprint |
| `roles` | Oversized array, injection via role strings | Optional, max 50 entries, each 1–100 chars, **rejected (400) if cleaning would change it** |
| `attributes` (#159) | Oversized map, personal data in logs, server and SDK comparing different values, numbers that round | Optional, at most 50; names 1–100 chars `^[A-Za-z_][A-Za-z0-9_.-]*\z`, never `userId` or `roles` (400 points to the top-level field); values a string (≤ 256 chars, **rejected (400) if cleaning would change it**), a number that fits a `decimal` exactly, or a boolean; `null`, arrays and objects are 400. Passed to the engine unchanged; never logged, audited or sent to the AI model |
| Unknown fields (e.g. `defaultValue`) | Mass assignment, silent typos | 400 |
| `Authorization` | Anonymous use, a key for one Environment reading another, a person's JWT used as an app | **SdkKey scheme only (#126):** no key, an unknown or revoked key, or a JWT → 401; a key for another Project or Environment (or one that doesn't exist) → 403 |

### `…/environments/{environment}/keys` — SDK Keys (#126, Admin)

| Field | Risk | Mitigation |
|---|---|---|
| `kind` | Unknown kind, a number smuggled as an enum | `"Server"` or `"Client"`, any case; anything else 400 |
| `label` | Injection, oversized text | Optional, cleaned by `InputSanitizer`, max 100 chars after cleaning; blank means none |
| The key itself | Leak through logs, caches, the list or the audit log | Returned once, in the 201 (`Cache-Control: no-store`). Stored as SHA-256 only, with a 4-character hint. Never logged, listed or audited |

### SDK Keys and secret scanning (#126)

An SDK Key is `bnd_srv_` (Server Key) or `bnd_cli_` (Client Key) followed by 32 random bytes in base64url
(43 characters, no padding). The prefix exists so a leaked key can be found. Add this pattern to the
repository's secret scanning (GitHub custom pattern, gitleaks rule, or equivalent):

```text
bnd_(srv|cli)_[A-Za-z0-9_-]{43}
```

A Client Key is assumed public: it ships in browser code. Finding one is expected, but finding a **Server
Key** is an incident: revoke it (`DELETE …/keys/{id}`) and deploy a new one. Rotation is create, deploy,
revoke; each Environment holds two active keys of each kind for that reason.

- **Hash, not slow hash.** SHA-256 is enough: a random 32-byte secret can't be guessed, unlike a password
  (ADR-0007). Lookup is an equality match on a unique index; an attacker picks the key, not its hash, so
  timing can't guide them byte by byte.
- **No cache.** Every evaluate request looks the key up, so a revoked key fails on the next request.
- **`lastUsedAt`** is written only when the key is accepted (not on a 403), at most once a minute per key (an in-memory gate per instance plus a
  conditional `UPDATE`), and a failed write never fails the request.
- **CORS.** Evaluate allows any origin, `POST` with `Authorization` and `Content-Type`, no credentials
  (cookies): the key, not the origin, is the access control. Management routes send no CORS headers.

### `POST /{project}/health-analysis`

| Field | Risk | Mitigation |
|---|---|---|
| `stalenessThresholdDays` | Out-of-range value | 1–365 |
| Stored Flag data sent to the model | Prompt injection | Every operator-written string through `IPromptSanitizer`, inert-data system prompt, output validation |
| Rollout Condition values (user IDs, emails, customer names) | Personal data sent to a third-party model; unbounded prompt cost | **Rollout values never reach the model.** Only a structural summary of each parsed rollout does (`RolloutSummary`, #161): Rule order, each Condition's Attribute, operator and number of values, each serve and Split weight, the Fallthrough, and whether it is valid. An invalid rollout sends only `IsValid: false`. A Rule's summary is the same size with 5 values or 500 |
| Repeated calls | Runaway Azure OpenAI cost | Editor or Admin only; its own rate-limit Allowance per person: a burst of 3, then one every 6 minutes |

### `GET /api/v1/audit` (#125, Admin)

| Field | Risk | Mitigation |
|---|---|---|
| `project`, `environment`, `target`, `actor` | Injection | Exact-match filters through parameterized queries |
| `from`, `to`, `before`, `limit` | Unbounded reads | `limit` 1–200 (default 50), keyset paging by `before`; `from` ≤ `to` |
| The response | Personal data | Admin only; entries hold user IDs and names, never secrets |

---

## Two Security Planes (Phase 3)

Specified in #122; decisions in ADR-0007 (two planes), ADR-0008 (any OIDC
provider), ADR-0011 (roles apply to the whole installation) and ADR-0012 (services
receive the caller).

```text
            people (manage)                         applications (evaluate)
  credential  JWT from the identity provider          SDK Key bnd_srv_… / bnd_cli_…
  scheme      JwtBearer                               SdkKey (hash lookup, no cache)
  routes      every management route                  evaluate only
  401         no, expired or foreign token            no, unknown or revoked key, or a JWT
  403         role not allowed; production rules      key for another Project or Environment
  limited by  user ID                                 key ID
  audited     every change                            never
```

- **The route picks the credential**, never the token. A JWT on evaluate and an SDK
  Key on a management route are both 401, so one leaked credential can't be used on
  the other plane.
- **Closed by default.** A fallback policy requires an authenticated user on every
  endpoint; only `/health/live` and `/health/ready` are anonymous, and an
  architecture test (`AnonymousEndpointTests`) fails on any other. (OpenAPI and
  Scalar are anonymous too, but mapped in Development only.)
- **Roles** (`Viewer` < `Editor` < `Admin`) come from the identity provider and
  apply in every Project. Only an Admin changes a config in an Environment marked as
  production, or the value of a Variation a production config uses; the services
  check both after loading the data (ADR-0012).
- **No dev back door.** Local development uses `dotnet user-jwts` (Development
  environment only). There is no header-based or fake auth.
- **Error bodies don't explain token failures.** 401 and 403 are the house
  ProblemDetails with a generic `detail`; the reason goes in `WWW-Authenticate`
  (RFC 6750). 401, 403 and 429 are declared on every operation in the OpenAPI
  document (#145).

### Audit log: personal data and retention

- Entries record the actor's user ID and display name **at the time**. Both are
  personal data under GDPR-style rules: they identify a person.
- **Retention:** kept until purged by hand in v1. There is no purge endpoint, and a
  row trigger (`audit_entries_append_only`) refuses `UPDATE` and `DELETE`, so a
  purge is a deliberate database operation (`TRUNCATE`, or dropping the trigger in a
  migration), never an API call. Decide a retention period before the first
  production deployment with real users.
- **Erasure requests** conflict with append-only. Today the answer is a manual,
  recorded database change; pseudonymizing actors is the candidate fix if that
  becomes frequent.
- **Never secrets:** `sdk_key.*` entries hold kind, hint and label, not the key or
  its hash. Evaluations and Health Analysis are not audited, so end users' IDs never
  reach the audit log.
- Reading the log is Admin only.

### Rate limits

- One token-bucket Allowance per person (Management, or Health Analysis), per SDK
  Key (Server or Client) or, with no valid credential, per client IP. Budgets are in
  configuration (`RateLimits:*`); over budget is a 429 with `Retry-After`.
- **Per instance** (no Redis before v1.0): with N instances, a caller gets up to N
  times the budget.
- The limiter runs **after authentication and before authorization**: it knows who
  is calling, and requests authorization would refuse still spend budget, so a flood
  of bad tokens spends its IP's Allowance. Each SDK Key is still looked up before the
  limiter decides, so a flood of unknown keys costs one indexed lookup each until
  that Allowance runs out.
- **Client IP spoofing.** `X-Forwarded-For` is believed only from loopback and the
  configured known proxies or networks (both empty today: KI-012). A client that
  sends its own `X-Forwarded-For` can't pick another IP's Allowance.

---

## Mitigations In Place

### 1. Input Validation (FluentValidation v12 — Manual)
Every request DTO has an `AbstractValidator<T>` registered explicitly with
`AddScoped<IValidator<T>, TValidator>()` in its feature's `Add…Feature()` method.
Controllers inject `IValidator<T>` and call `ValidateAsync()` manually at the top
of each mutating action (POST, PUT). Invalid requests return `400` before any
service code executes. `FluentValidation.AspNetCore` is not used — it is
deprecated.

Rules enforced:
- Required field checks (`NotEmpty`, `NotNull`)
- Maximum length bounds on all string inputs
- Maximum count bounds on collection inputs
- Regex allowlists on keys and tags (applied to the cleaned value via `Must()`)
- Rollout structure validated by the engine, which also rejects unknown fields (ADR-0013)

### 2. Input Sanitization — Two-Point Pattern
`InputSanitizer` is a static class in `Banderas.Api/Shared/`.
It trims whitespace and strips ASCII control characters (below 0x20, except tab).

**Point 1 — Validators:** `Must()` lambdas call `InputSanitizer.Clean()` for rules
where sanitization changes the outcome (e.g. regex checks on `Name`). Structural
rules (`NotEmpty`, `MaximumLength`) run on the raw value — whitespace-only strings
fail `NotEmpty`, and oversized strings with spaces are still too long after trimming.

**Point 2 — Service layer:** `ProjectService` and `FlagService` clean keys,
Names, descriptions and tags again before constructing or changing an entity, so
what is stored is what was validated.

**Phase 2 amendment (#91) — evaluation inputs are rejected, not cleaned.** The
two-point pattern no longer applies to evaluation. `EvaluateFlagRequestValidator`
rejects a user ID or role that `InputSanitizer.Clean()` would change (leading or
trailing whitespace, control characters), and `FlagEvaluationService` passes the
values to the engine (`Banderas.Evaluation`) exactly as sent. Reason: the engine
hashes the user ID for Splits (and, since Phase 4, tests Attributes exactly as sent), and the SDK (Phase 5) runs the same
engine in-process with no server to clean its inputs. If the server cleaned
silently, the same user could land in different Buckets on the server and in the
SDK. Rejecting makes the caller fix the value once, everywhere. Other inputs
(Names, descriptions, tags, keys) keep the two-point pattern.

**Scope:** HTTP boundary only. Not a substitute for prompt injection defense
(Phase 1.5: `IPromptSanitizer`) or structured logging conventions (Phase 4).
Any non-HTTP input surface (CLI, seeds, migrations) must call `InputSanitizer`
independently.

### 3. SQL Injection Prevention (EF Core)
All database access uses EF Core parameterized queries. `FromSqlRaw()` with string
concatenation is prohibited. `FromSqlInterpolated()` must be used if raw SQL
becomes necessary.

### 4. Mass Assignment Prevention (Record Types)
All request DTOs are `sealed record` types that reject unknown fields with a 400,
so a server-owned field such as the salt can't be set.

### 5. Payload Size Limits
- Rollout JSON: maximum 32 KB (32,768 bytes of UTF-8); `rules`: 50 Rules, 10 Conditions per Rule,
  500 values per Condition, 256 characters per value. Checked when a config is written, never by
  the engine, so raising a limit later breaks no installed SDK (#157)
- `userId`: maximum 256 characters
- `roles`: maximum 50 entries, 100 characters per role
- Flag Key: 100 characters; Project and Environment keys: 50; Names: 200
- Variations: 20 per Flag, value 2,000 characters
- ASP.NET Core default body limit (28.6MB) as backstop

### 6. Structured Error Responses
`ValidationProblemDetails` (RFC 9110 compliant) for all `400` responses, with the
same members whichever check failed (`ProblemResponses.Validation`, KI-013); every
other error, 401, 403, 429 and the framework's own 404, 405 and 415 included
(KI-011), is a ProblemDetails of one shape (`type`, `title`, `status`, `detail`,
`instance`); 401, 403 and 429 are declared in OpenAPI. No
stack traces, connection strings, or entity names in HTTP responses.
A request body the JSON parser rejects gets a generic message under the field's
path (`AllowInputFormatterExceptionMessages = false`), because the parser's own
messages name internal .NET types. `/api/v1` request bodies reject unknown
fields, so a server-owned field such as a Flag's salt can't be sent.

---

## Consciously Deferred Decisions

### DEFERRED-001: Authentication and Authorization
**Deferred to:** Phase 3
**Rationale:** Identity provider decision depends on deployment target (Phase 1.5).
**Phase 3 plan:** JWT bearer auth on management endpoints; evaluation endpoint
optionally anonymous depending on SDK requirements.
**Resolved (#123, #126):** people send JWTs on management routes; the evaluate route takes an SDK Key for its
Environment and is never anonymous. Only `/health/live` and `/health/ready` are.

---

### DEFERRED-002: Rate Limiting
**Deferred to:** Phase 3
**Rationale:** Meaningful rate limits require caller identity. IP-based limiting is
easily bypassed and creates operational pain for NAT'd clients.
**Phase 3 plan:** `AddRateLimiter` on the evaluate endpoint keyed on SDK Key or authenticated identity.
**Resolved (#127):** every endpoint but the health probes is limited, not only
evaluate: per person, per SDK Key, or per client IP when there is no valid
credential (behind trusted proxies only). See "Rate limits" above.

---

### DEFERRED-003: Audit Logging
**Deferred to:** Phase 4
**Rationale:** Requires identity from Phase 3.
**Phase 4 plan:** Structured audit events on all flag mutations. Azure Application
Insights custom events as the initial sink.
**Resolved earlier, differently (#125, Phase 3):** the audit log is a Postgres table
written in the same transaction as each management change, not telemetry, so an
entry can't be lost or sampled away. Append-only, read by Admins at
`GET /api/v1/audit`. See "Audit log: personal data and retention" above.

---

### DEFERRED-004: Prompt Injection Defense (IPromptSanitizer)
**Deferred to:** Phase 1.5
**Rationale:** Only relevant when flag data is embedded in AI prompts. Building
`IPromptSanitizer` before the prompt template is designed would produce the wrong
abstraction. `InputSanitizer` (HTTP boundary) is a complementary first layer, not
a substitute.
**Phase 1.5 plan:** `IPromptSanitizer` introduced alongside `IAiFlagAnalyzer`,
targeting newline injection, instruction override patterns, and role confusion.

---

### DEFERRED-005: Route Parameter Validation on GET and PUT
**Deferred to:** Phase 1 (KI-008)
**Rationale:** EF Core prevents SQL injection. Risk is log noise only.
**Fix:** `RouteParameterGuard.ValidateName()` helper at top of affected controller
actions.

---

## Known Issues

### KI-008 — Route Parameters Lack Allowlist Validation
**Severity:** Low | **Status:** Fixed — `RouteParameterGuard` checks every `/api/v1` route value
The old `{name}` route param on GET and PUT had no character allowlist. The fix is
`RouteParameterGuard.ValidateProjectKey`, `ValidateEnvironmentKey` and
`ValidateFlagKey`, each returning `400` for a value that doesn't match its key
pattern. (The Phase 1 `ValidateName` was deleted in #117, unused since the old routes were removed.)

### KI-NEW-001 — `BeValidPercentageConfig` / `BeValidRoleConfig` Duplicated
**Severity:** Low — code quality, no runtime impact | **Status:** Closed — the validators were removed with the old model (#94)
Identical private static methods in both `CreateFlagRequestValidator` and
`UpdateFlagRequestValidator`.
**Candidate fix:** Extract to `StrategyConfigRules` internal static class.

---

## Consequences of This Decision

**What this creates:**
- A documented, accurate threat model reflecting the actual implementation
- Clear record of what changed from the original design and why
- Foundation for Phase 1.5 prompt injection threat model
- Interview-ready answers grounded in specific, real decisions

**What this does not create:**
- Per-Project roles, SDK Key expiry or distributed rate limits (after v1.0)
- A retention policy for the audit log (kept until purged by hand)
- Protection against a malicious actor with direct database access
- False confidence — deferred items represent real, open risk

**What future engineers must know:**
- Evaluation inputs are rejected, never cleaned; every other text input is
  cleaned in the validator and again in the service
- Any non-HTTP input surface must call `InputSanitizer` independently
- Any new rollout type is parsed and validated by the engine (`Rollout.Parse`), and
  lists every Variation field it has in `Rollout.VariationReferences` (the Domain reads
  them through `IVariationReader`, #118)
- When Phase 1.5 introduces the AI endpoint, a new ADR must document the prompt
  injection threat model specifically
- Rollout Condition values never reach the AI model: Health Analysis sends only a
  structural summary of each rollout (#161). A change that sends a value, or anything
  derived from one, changes this security boundary

---

*Banderas | Security ADR v1.1 — current*
