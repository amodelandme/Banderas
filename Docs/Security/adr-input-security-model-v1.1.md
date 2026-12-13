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

---

## Table of Contents

- [Context](#context)
- [What Changed from v1.0](#what-changed-from-v10)
- [Assets We Are Protecting](#assets-we-are-protecting)
- [Threat Actors](#threat-actors)
- [Attack Surface — Endpoint Analysis](#attack-surface--endpoint-analysis)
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
No authentication and no audit logging means any developer with network access
can mutate any flag with no record. Lowest probability, highest impact.

**Primary concern:** Unaudited flag mutations, no identity attached to changes.

---

## Attack Surface — Endpoint Analysis

Every route is under `/api/v1/projects`. Every request DTO rejects unknown fields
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
| `rollout` | JSON injection, oversized payload, references to missing Variations | Parsed by the engine (`Rollout.Parse`) into typed records, never executed; unknown fields rejected; max 2,000 chars; Variation keys checked against the stored menu (400). Never sanitized, stored in canonical form |
| `offVariation` | Reference to a missing Variation | Must match the menu exactly (400) |

### `POST /{project}/environments/{environment}/flags/{key}/evaluate` — EvaluateFlagRequest (#91)

| Field | Risk | Mitigation |
|---|---|---|
| `userId` | Log injection, oversized value, server and SDK hashing different bytes | Optional, max 256 chars. **Rejected (400) if `InputSanitizer.Clean(value) != value`**, never cleaned. Logged only as an 8-character SHA-256 fingerprint |
| `roles` | Oversized array, injection via role strings | Optional, max 50 entries, each 1–100 chars, **rejected (400) if cleaning would change it** |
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
- Rollout structure validated by the engine, plus rejection of unknown fields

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
hashes the user ID for percentage rollouts, and the SDK (Phase 5) runs the same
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
- Rollout JSON: maximum 2,000 characters
- `userId`: maximum 256 characters
- `roles`: maximum 50 entries, 100 characters per role
- Flag Key: 100 characters; Project and Environment keys: 50; Names: 200
- Variations: 20 per Flag, value 2,000 characters
- ASP.NET Core default body limit (28.6MB) as backstop

### 6. Structured Error Responses
`ValidationProblemDetails` (RFC 9110 compliant) for all `400` responses. No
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

---

### DEFERRED-003: Audit Logging
**Deferred to:** Phase 4
**Rationale:** Requires identity from Phase 3.
**Phase 4 plan:** Structured audit events on all flag mutations. Azure Application
Insights custom events as the initial sink.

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
- Authentication or authorization of any kind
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

---

*Banderas | Security ADR v1.1 — current*
