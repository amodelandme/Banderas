# Banderas

**Azure-native. .NET-first. AI-assisted feature flag management.**

A production-quality feature flag evaluation service built for .NET teams on Azure —
designed from the ground up as an open-source alternative to LaunchDarkly and Unleash,
with AI-assisted flag analysis and a first-class .NET SDK as core product features.

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com)
[![CI](https://img.shields.io/github/actions/workflow/status/amodelandme/Banderas/ci.yml?label=CI&logo=github)](https://github.com/amodelandme/Banderas/actions)
[![Tests](https://img.shields.io/badge/Tests-604%20passing-brightgreen?logo=github)](#testing)
[![Phase](https://img.shields.io/badge/Phase-4%20Complete-brightgreen)](#️-roadmap)

---

## Table of Contents

- [Why This Exists](#-why-this-exists)
- [What Makes This Different](#-what-makes-this-different)
- [Architecture](#️-architecture)
- [Key Design Decisions](#-key-design-decisions)
- [Features](#-features)
- [Getting Started](#-getting-started)
- [API Overview](#-api-overview)
- [Error Handling](#️-error-handling)
- [Testing](#-testing)
- [AI-Assisted Development Workflow](#-ai-assisted-development-workflow)
- [AI Features](#-ai-features)
- [Tech Stack](#️-tech-stack)
- [Roadmap](#️-roadmap)
- [Contributing](#-contributing)

---

## 🎯 Why This Exists

Mid-market engineering teams running .NET on Azure are underserved by the feature flag market:

| Tool | The Problem |
|------|------------|
| **LaunchDarkly** | Powerful, but pricing scales aggressively. SDK is language-agnostic — not .NET-first. |
| **Unleash** | Open source, but limited .NET SDK support and no Azure-native integration story. |
| **Azure App Configuration** | Feature flags are a secondary concern — no rollout strategies, targeting rules, or evaluation analytics. |

**Banderas is built to fill that gap.** Self-hostable, open-core in direction, and designed specifically for .NET teams on Azure — with AI-assisted flag analysis built in from the start, not bolted on later.

> **The target demo:** clone the repo, run the local quickstart, have a working flag service with a .NET SDK, and ask *"which of my flags need attention?"* — all in under 15 minutes.

---

## ✨ What Makes This Different

**🏗️ Azure-native by design**
Key Vault, Application Insights, Container Apps, and Azure OpenAI are designed in from Phase 1.5 onward — not integrations added as an afterthought.

**🎯 .NET-first**
A production-quality NuGet SDK ships alongside the service. ASP.NET Core teams get middleware extensions, action filter attributes, and service registration helpers — all idiomatic .NET.

**🤖 AI-assisted flag management**
Natural language flag health analysis, stale flag detection, rollout risk reasoning, and evaluation debugging are core product features — powered by Azure OpenAI and Semantic Kernel.

**🔓 Open core direction**
Self-hostable by design. Managed hosting and enterprise features are the intended business model — not infrastructure lock-in.

**🧪 Production-quality engineering**
600+ tests cover the evaluation engine (golden bucketing vectors, mutation-tested with Stryker.NET), domain invariants, validators, prompt sanitization, architecture rules, and every HTTP endpoint against real Postgres. CI runs format gating, zero-warnings builds, unit tests, integration tests, and an optional AI reviewer.

---

## 🏗️ Architecture

Banderas is built as hybrid vertical slices ([ADR-0010](Docs/Decisions/adr/0010-hybrid-vertical-slices.md)): `Banderas.Domain` (entities, no dependencies), `Banderas.Evaluation` (the shared engine, BCL only, ships in the SDK), and `Banderas.Api` organised by feature folder. Architecture tests keep features independent. Details: [`Docs/architecture.md`](Docs/architecture.md).

<table>
  <tr>
    <th align="center">System Landscape</th>
    <th align="center">Container View</th>
  </tr>
  <tr>
    <td align="center"><img src="Docs/c4/exports/index.png" alt="System Landscape" width="480"/></td>
    <td align="center"><img src="Docs/c4/exports/container.png" alt="Container View" width="480"/></td>
  </tr>
  <tr>
    <th align="center">Banderas.Api — Feature Folders</th>
    <th align="center">Banderas.Domain — Entities</th>
  </tr>
  <tr>
    <td align="center"><img src="Docs/c4/exports/apiComponents.png" alt="Banderas.Api feature folders" width="480"/></td>
    <td align="center"><img src="Docs/c4/exports/model.png" alt="Banderas.Domain entities" width="480"/></td>
  </tr>
  <tr>
    <th align="center" colspan="2">Banderas.Evaluation — Engine</th>
  </tr>
  <tr>
    <td align="center" colspan="2"><img src="Docs/c4/exports/engineComponents.png" alt="Banderas.Evaluation engine" width="720"/></td>
  </tr>
  <tr>
    <th align="center" colspan="2">Evaluation Request Flow</th>
  </tr>
  <tr>
    <td align="center" colspan="2"><img src="Docs/c4/exports/evaluationFlow.png" alt="Evaluation Request Flow" width="720"/></td>
  </tr>
</table>

> Diagrams are generated from [`Docs/c4/banderas.c4`](Docs/c4/banderas.c4) using [LikeC4](https://likec4.dev).
> To explore interactively: `npx likec4 start Docs/c4`

### Project Structure

```
Banderas/
├── Banderas.Domain/          # Project, Environment, FlagDefinition, EnvironmentConfig, value objects, exceptions
├── Banderas.Evaluation/      # Shared evaluation engine: Ruleset → Evaluation Detail, frozen bucketing. BCL only
├── Banderas.Api/
│   ├── Features/                # One folder per feature: controller, service, DTOs, validators
│   │   ├── Projects/               # Projects and Environments
│   │   ├── Flags/                  # Flag definitions and per-Environment configs
│   │   ├── RemoteEvaluation/       # Evaluate endpoint, telemetry
│   │   └── HealthAnalysis/         # AI Health Analysis (Semantic Kernel + Azure OpenAI)
│   ├── Shared/                  # InputSanitizer, VariationResponse
│   └── Infrastructure/
│       ├── Http/                   # Exception handlers, RouteParameterGuard, OpenAPI
│       └── Persistence/            # DbContext, repositories, migrations, seeding
├── Banderas.Tests/           # Unit + architecture tests — xUnit + Shouldly
└── Banderas.Tests.Integration/ # HTTP integration tests with Testcontainers Postgres
```

---

## 🔑 Key Design Decisions

### Feature Folders with Entity Boundary Enforcement
Domain entities never cross the service boundary. Every service signature uses DTOs (`FlagDefinitionResponse`, `CreateFlagDefinitionRequest`, `EvaluateFlagRequest`, etc.), and an architecture test fails if any endpoint returns a Domain type. Each feature has its own concrete services (`ProjectService`, `FlagService`, `FlagConfigService`, `FlagEvaluationService`, `FlagHealthService`), each with only its own dependencies.

### One Shared Evaluation Engine
`Banderas.Evaluation` evaluates a **Ruleset** (rules as data) and returns an **Evaluation Detail**: the Variation served, its value, a Reason and an error code. It depends only on the BCL, so the coming SDK can run the same code, and it never throws for bad data: a broken config gives Reason `Error` and the caller serves its own default value.

### FluentValidation v12 (Manual Validation)
`FluentValidation.AspNetCore` is deprecated. All validators call `ValidateAsync()` explicitly in controllers before any service code runs. A shared `InputSanitizer` handles HTTP boundary sanitization. Shared rule classes (`FlagMetadataRules`, `VariationMenuRules`) keep the create and update validators in step. Rollout documents are validated by the engine's own parser, so the server can't accept a rollout the engine would reject.

### RFC 9457 Problem Details (Error Responses)
Every error returns an `application/problem+json` response conforming to RFC 9457. A domain exception hierarchy (`BanderasException` → `FlagNotFoundException`, `DuplicateFlagKeyException`, `VariationInUseException`, `BanderasValidationException`, …) maps cleanly to HTTP status codes via ASP.NET Core's `UseExceptionHandler` and `IExceptionHandler`s. AI availability failures use `AiAnalysisUnavailableException` and return `503`.

### Route Parameter Hardening
`RouteParameterGuard` checks the Project, Environment and Flag Key route values against their key patterns. Requests with characters outside the allowlist are rejected before service logic runs.

### Keys That Are Never Reused
A Flag Key is unique in its Project, enforced by a plain unique index on `(Project, Key)` that includes archived rows. Archiving is terminal and soft: the Flag leaves every list and GET, but its Key stays taken, so old code calling that Key can never read an unrelated new Flag. Concurrent creates that slip past the application check hit the index, and Postgres error `23505` becomes a `409`.

### Frozen, Deterministic Bucketing
Weighted Splits hash the Flag Key, the Flag's server-generated salt and the user ID with SHA-256 into one of 10,000 Buckets (0.01% steps). The formula is frozen and pinned by golden test vectors every SDK must pass. Renaming a Flag never changes a user's Bucket, and a user gets the same Bucket in every Environment.

### Endpoint-Scoped AI Availability
Azure OpenAI integration is behind `IAiFlagAnalyzer`. Missing `AzureOpenAI:Endpoint` registers `UnavailableAiFlagAnalyzer`, so non-AI endpoints still start and only `POST /api/v1/projects/{project}/health-analysis` returns the documented `503`.

---

## 🚀 Features

### ✅ Available Now

| Feature | Details |
|---------|---------|
| **Projects and Environments** | Every Flag belongs to a Project; Environments are per-Project data with an "is production" marker |
| **Flag definition + per-Environment config** | One definition (Key, Name, description, tags, Variations, salt) and one config per Environment (on/off, Off Variation, rollout) |
| **Rollouts** | One `rules` format: ordered Rules on `userId`, `roles` and any Attribute the app sends, then a Fallthrough; each serves one Variation or a weighted Split (0.01% steps, frozen SHA-256 bucketing) |
| **Evaluation Details** | Every evaluation returns the Variation, its value as real JSON, a Reason (`Disabled`, `Default`, `Split`, `TargetingMatch`, `Error`), an error code and the `ruleIndex` of the Rule that decided |
| **Input validation** | FluentValidation v12 with two-point sanitization (`InputSanitizer` + validators) on all write paths |
| **Route parameter hardening** | `RouteParameterGuard` checks Project, Environment and Flag Key route values |
| **Key uniqueness** | Flag Keys are unique per Project and never reused, enforced by a unique index that includes archived rows |
| **Standardized error responses** | RFC 9457 `ProblemDetails` shape on every error (`application/problem+json`) |
| **Domain exception hierarchy** | `FlagNotFoundException` (404), `DuplicateFlagKeyException` (409), `VariationInUseException` (409), `BanderasValidationException` (400) |
| **Self-documenting API** | Enriched OpenAPI spec with Scalar UI at `/scalar/v1` |
| **Seed data** | A `default` Project with three Environments and four demo Flags, after development startup |
| **Evaluation telemetry** | Structured logs and Application Insights custom events for evaluation decisions |
| **Azure Key Vault integration** | Runtime secret loading via `Azure:KeyVaultUri` and `DefaultAzureCredential` |
| **Application Insights integration** | Azure-native telemetry sink with evaluation custom events |
| **AI flag health analysis** | `POST /api/v1/projects/{project}/health-analysis` uses Azure OpenAI + Semantic Kernel behind `IAiFlagAnalyzer` |
| **Endpoint-scoped AI failure** | Missing Azure OpenAI endpoint leaves non-AI endpoints available and returns `503` only for AI analysis |
| **AI PR Reviewer** | Claude-powered code review on every PR — checks the feature-folder layout, FluentValidation v12 patterns, and project conventions |
| **CI pipeline** | GitHub Actions — format gate (CSharpier), zero-warnings build, unit tests, integration tests, optional AI review |
| **Flag description + tags** | Operator-authored metadata on every flag — description (varchar 500) and tags (jsonb array); included in AI health analysis prompts |
| **AI response contract validation** | `AiFlagAnalyzer` validates model output before returning — full flag coverage, allowed status values, non-empty summary |
| **Archived state terminal enforcement** | Every definition and config change to an archived Flag is rejected with 409 |

### ✅ Recently Completed (Phase 4 — Targeting)

| Feature | Details |
|---------|---------|
| **Rules** | An ordered list of Rules, then a Fallthrough; the first Rule whose Conditions all hold decides, and its position comes back as `ruleIndex` |
| **Attributes** | Apps send string, number or boolean `attributes` on evaluate; operators `in`, `notIn`, `startsWith`, `endsWith`, `contains`, `greaterThan(OrEqual)`, `lessThan(OrEqual)`; numbers compared as exact decimals |
| **Weighted Splits** | Two or more Variations by weight (0.01% steps), in a Rule or the Fallthrough; existing users keep their Bucket |
| **Strict reading** | An unknown field or operator fails the Flag closed (ADR-0013), so an old SDK never guesses |
| **One format** | Stored `everyone`, `percentage` and `roles` rollouts converted to Rules with an Audit Entry each, then removed |
| **Private Health Analysis** | The AI model sees a structural summary of each Rollout, never Condition values |
| **SDK spec** | `rules-format.md` plus language-neutral golden vectors every SDK must pass |

### ✅ Phase 3 — Two Security Planes

| Feature | Details |
|---------|---------|
| **People sign in** | JWTs from any OIDC provider (Entra ID by default); roles Viewer, Editor, Admin apply in every Project |
| **Production is Admin-only** | Only an Admin changes a config in an Environment marked as production, or a Variation value it uses |
| **SDK Keys for apps** | Server and Client Keys per Environment: shown once, stored hashed, two active per kind for rotation, revocable |
| **Audit log** | One append-only entry per management change, in the same transaction; Admins read `GET /api/v1/audit` |
| **Rate limits** | A token-bucket Allowance per person, per key or per client IP; `429` with `Retry-After` |
| **Closed by default** | No anonymous endpoint except `/health/live` and `/health/ready`; `401`/`403`/`429` documented in OpenAPI |

### ✅ Phase 2

| Feature | Details |
|---------|---------|
| **Model reset** | `Flag` split into `FlagDefinition` + per-Environment `EnvironmentConfig`, inside Projects with Environments as data |
| **Immutable Flag Key** | Separate from the free-text Name, so Flags can be renamed without re-sorting any rollout |
| **Shared engine** | `Banderas.Evaluation`: one implementation of rollout logic for the server and the coming SDK |
| **Versioned API** | Everything under `/api/v1/projects/{project}/...`; the old `/api/flags` and `/api/evaluate` routes are removed |
| **Mutation baseline** | Stryker.NET score recorded for the engine (manual `Mutation Testing` workflow) |

### 🔜 Coming Soon

| Phase | Feature |
|-------|---------|
| **5** | OpenFeature .NET provider with local evaluation; OFREP endpoints for browser and mobile |
| **6** | Flag-debt AI and a Roslyn cleanup CLI |
| **7** | v1.0 on Azure: `azd` + Bicep, CD, load test, public image |

---

## ⚡ Getting Started

### Prerequisites

- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [VS Code](https://code.visualstudio.com/) + [Dev Containers extension](https://marketplace.visualstudio.com/items?itemName=ms-vscode-remote.remote-containers) *(recommended)*

### Local Quickstart

```bash
git clone https://github.com/amodelandme/Banderas.git
cd Banderas
docker compose up -d
Azure__KeyVaultUri="" dotnet run --project Banderas.Api --launch-profile http
```

The API starts at `http://localhost:5000` (the `http` profile, which the devcontainer uses).
Interactive docs are available at `http://localhost:5000/scalar/v1`. The `local` profile
listens on 5227, which [`Requests/smoke-test.http`](Requests/smoke-test.http) targets.

> `docker compose up -d` starts PostgreSQL. `dotnet run` starts the API. The
> `Azure__KeyVaultUri=""` override disables the development Key Vault setting for
> local runs that are not authenticated to Azure.

Management routes need a person's JWT. In Development, make one locally (the signing key stays in
your user secrets) and send it as `Authorization: Bearer <token>`:

```bash
dotnet user-jwts create --project Banderas.Api --role Admin --claim name="Your Name"
```

The evaluate route takes an SDK Key instead: create one with `POST …/environments/{environment}/keys`.

### Dev Container (Recommended)

The repo ships with a fully configured devcontainer including .NET 10, Claude Code, GitHub CLI, and Docker-outside-of-Docker:

1. Open the repo in VS Code
2. Click **Reopen in Container** when prompted
3. Run `docker compose up -d` from the integrated terminal
4. Run `Azure__KeyVaultUri="" dotnet run --project Banderas.Api --launch-profile http`
5. The devcontainer auto-joins the Postgres Docker network on start — `Host=postgres` resolves without any manual configuration

> **Note:** Start `docker compose up -d` before or immediately after opening the devcontainer.

---

## 📡 API Overview

All responses use `application/json`. All errors use `application/problem+json` (RFC 9457).

Every route is under `/api/v1/projects`, except `GET /api/v1/audit` and the health probes. Keys in routes are lowercase; an unknown Project, Environment or Flag gives `404`. A fresh install has a `default` Project with `development`, `staging` and `production` Environments.

**Two credentials, chosen by route** (ADR-0007):

| Caller | Sends | Routes | Allowed by |
|--------|-------|--------|------------|
| A person | `Authorization: Bearer <JWT>` | Every management route | Role: Viewer reads; Editor creates and edits Flags, changes non-production configs, runs Health Analysis; Admin does everything, including production configs, archiving, SDK Keys and the audit log |
| An application | `Authorization: Bearer bnd_srv_…` or `bnd_cli_…` | Evaluate only | The key's Project and Environment must be the route's |

`/health/live` and `/health/ready` are the only anonymous routes (plus OpenAPI and Scalar, which exist in Development only).

### Projects and Environments

| Method | Route | Description |
|--------|-------|-------------|
| `GET` | `/api/v1/projects` | List Projects |
| `POST` | `/api/v1/projects` | Create a Project (key + name) |
| `GET` | `/api/v1/projects/{project}` | Get a Project |
| `GET` | `/api/v1/projects/{project}/environments` | List a Project's Environments |
| `POST` | `/api/v1/projects/{project}/environments` | Create an Environment; every live Flag gets an off config there |

### Flags

| Method | Route | Description |
|--------|-------|-------------|
| `GET` | `/api/v1/projects/{project}/flags` | List the Project's Flags, each with its config in every Environment |
| `POST` | `/api/v1/projects/{project}/flags` | Create a Flag; every Environment gets an off config serving the first Variation |
| `GET` | `/api/v1/projects/{project}/flags/{key}` | Get a Flag |
| `PUT` | `/api/v1/projects/{project}/flags/{key}` | Update the definition (Name, description, tags, Variations) |
| `DELETE` | `/api/v1/projects/{project}/flags/{key}` | Archive a Flag (terminal; the Key stays taken) |
| `GET` | `/api/v1/projects/{project}/flags/{key}/environments/{environment}` | Get one Environment's config |
| `PUT` | `/api/v1/projects/{project}/flags/{key}/environments/{environment}` | Replace one Environment's config |

### SDK Keys and the audit log (Admin)

| Method | Route | Description |
|--------|-------|-------------|
| `POST` | `/api/v1/projects/{project}/environments/{environment}/keys` | Create a Server or Client Key (`{ "kind": "Server", "label": "…" }`); the key is in this response only |
| `GET` | `/api/v1/projects/{project}/environments/{environment}/keys` | List keys: hint, kind, label, created, last used, revoked |
| `DELETE` | `/api/v1/projects/{project}/environments/{environment}/keys/{id}` | Revoke a key (effective on the next request) |
| `GET` | `/api/v1/audit` | Audit entries, newest first; filters `project`, `environment`, `target`, `actor`, `from`, `to`; paging `limit`, `before` |

**Create a Flag** (the first Variation is the safe default)
```json
POST /api/v1/projects/default/flags
{
  "key": "checkout.new-header",
  "name": "New checkout header",
  "variations": [
    { "key": "off", "kind": "Boolean", "value": "false" },
    { "key": "on",  "kind": "Boolean", "value": "true" }
  ]
}
```

**Configure it in one Environment**
```json
PUT /api/v1/projects/default/flags/checkout.new-header/environments/production
{
  "isOn": true,
  "offVariation": "off",
  "rollout": {
    "type": "rules",
    "rules": [
      { "conditions": [ { "attribute": "roles", "operator": "in", "values": ["admin", "beta"] } ],
        "serve": { "variation": "on" } }
    ],
    "fallthrough": { "split": [ { "variation": "on", "weight": 30 }, { "variation": "off", "weight": 70 } ] }
  }
}
```

Admins and beta testers get `on`; 30% of everyone else gets `on`. Serving one Variation to everyone is `{ "type": "rules", "rules": [], "fallthrough": { "variation": "on" } }`. The older `everyone`, `percentage` and `roles` types were converted to `rules` and removed (#160): they now give 400.

### Evaluation

| Method | Route | Description |
|--------|-------|-------------|
| `POST` | `/api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate` | Evaluate a Flag for one user |

```json
POST /api/v1/projects/default/environments/production/flags/checkout.new-header/evaluate
Authorization: Bearer bnd_srv_…
{
  "userId": "user-123",
  "roles": ["beta-tester"],
  "attributes": { "country": "NL", "seats": 50, "isBeta": true }
}
```

```json
{
  "flagKey": "checkout.new-header",
  "variationKey": "on",
  "value": true,
  "reason": "Split",
  "errorCode": null,
  "errorMessage": null,
  "ruleIndex": null
}
```

`ruleIndex` is the 0-based position of the Rule that decided, or `null` when the Fallthrough did. A broken config gives `200` with reason `Error`, an error code and no value: the caller serves its own default value.

### AI Flag Health

| Method | Route | Description |
|--------|-------|-------------|
| `POST` | `/api/v1/projects/{project}/health-analysis` | Analyze the Project's Flags, one assessment per Flag Key |

```json
POST /api/v1/projects/default/health-analysis
{
  "stalenessThresholdDays": 7
}
```

`Requests/smoke-test.http` walks through all of these against a local run.

---

## 🛡️ Error Handling

All errors return RFC 9457 `ProblemDetails` with `Content-Type: application/problem+json`.

| Scenario | Status | Type |
|----------|--------|------|
| Project, Environment or Flag not found | `404` | `ProjectNotFoundException`, `EnvironmentNotFoundException`, `FlagNotFoundException` |
| Duplicate key | `409` | `DuplicateProjectKeyException`, `DuplicateEnvironmentKeyException`, `DuplicateFlagKeyException` |
| Change to an archived Flag, Variation still in use, or concurrent edit | `409` | `FlagDomainException`, `VariationInUseException`, `FlagConcurrencyException` |
| Validation failure | `400` | `BanderasValidationException` |
| Invalid route parameter | `400` | `RouteParameterGuard` rejection |
| Missing or invalid credential (JWT, or SDK Key on evaluate) | `401` | Authorization, with `WWW-Authenticate` |
| Role doesn't allow the action, production rule, or SDK Key for another Environment | `403` | Authorization, `ForbiddenException` |
| Over a rate limit | `429` | Rate limiter, with `Retry-After` |
| AI analysis unavailable | `503` | `AiAnalysisUnavailableException` |
| Unexpected server error | `500` | Generic ProblemDetails |

**Example error response:**
```json
{
  "type": "about:blank",
  "title": "Not Found",
  "status": 404,
  "detail": "Project 'default' has no Flag with key 'dark-mode'.",
  "instance": "/api/v1/projects/default/flags/dark-mode"
}
```

The exception hierarchy follows the **Open/Closed Principle** — new exception types extend `BanderasException` without modifying `BanderasExceptionHandler`.

---

## 🧪 Testing

### Test Suite — 592 Tests

Unit tests live in `Banderas.Tests/` and cover pure logic: the evaluation engine (golden bucketing vectors, rollout parsing, every Reason), the domain entities and value objects, validators, prompt sanitization and AI analysis orchestration.

Integration tests live in `Banderas.Tests.Integration/` and run the HTTP stack against Testcontainers PostgreSQL. They cover every `/api/v1` endpoint, ProblemDetails responses, archived-flag and concurrency paths, the Project lock, seed data, AI health analysis and its 503 path, startup without Azure OpenAI, and the JSON wire shape (contract tests).

| Suite | Count | Coverage |
|-------|------:|----------|
| Unit | 368 | Engine, bucketing, domain, validators, prompt sanitization, AI analysis, architecture rules |
| Integration | 236 | API endpoints, ProblemDetails, archived and concurrent edits, seed data, AI health, startup resilience, contract tests, migrations |
| **Total** | **604** | |

### A Bug Story Worth Telling

During the Phase 1 test session (on the strategy classes the engine has since replaced), two silent production bugs were discovered and fixed:

1. **Missing `JsonException` catch** — `PercentageStrategy` and `RoleStrategy` would throw an unhandled exception on malformed `StrategyConfig` JSON instead of failing closed.

2. **`System.Text.Json` case sensitivity** — `System.Text.Json` is case-sensitive by default. `StrategyConfig` JSON stored in Postgres uses `PascalCase` property names (`Percentage`, `Roles`). Without `PropertyNameCaseInsensitive = true`, *every* Percentage and RoleBased evaluation silently returned `false` — the flag appeared to be working but was always disabled for real users. Fixed with a static `JsonSerializerOptions` instance.

These bugs had no visible errors. They would have been invisible in production without tests.

### Running Tests

```bash
dotnet test Banderas.sln
```

---

## 🤖 AI-Assisted Development Workflow

AI-assisted development is a deliberate engineering practice here, not just a productivity hack. A human orchestrator (Jose, product owner) drives Claude Code through a fixed set of engineering skills, and every step leaves a trail in GitHub issues:

```
 idea
  │  /grill-with-docs      interview the idea; settled terms → GLOSSARY.md, hard decisions → ADRs
  ▼
 /to-spec                  spec published as a GitHub issue (frozen once work starts)
  ▼
 /to-tickets               sub-issue tickets with native "blocked by" links
  ▼
 /implement                per ticket: test-first (/tdd), then /code-review on two axes:
  │                          Standards (CLAUDE.md + .claude/rules) and Spec (the issue)
  ▼
 PR → CI                   format + zero-warning build + unit + integration tests,
  │                          repo hygiene, optional AI PR reviewer (Claude API, PR #35)
  ▼
 /retro                    improve the agent's environment: checks, rules, pointers
```

Incoming issues go through `/triage` (`needs-triage` → `ready-for-agent` / `ready-for-human`) before `/implement`.

### Living Documentation

These documents are the persistent memory across sessions:

| Document | Purpose |
|----------|---------|
| `Docs/architecture.md` | Structural source of truth: layer boundaries, design decisions |
| `CLAUDE.md` + `.claude/rules/` | Agent rules: commands, layer boundaries, conventions, gotchas |
| `Docs/agents/` | Engineering-skill config: issue tracker, triage labels, domain docs |
| `Docs/current-state.md` | Phase, next tasks, known issues, guardrails |
| `Docs/roadmap.md` | Phase-gated plan: where things are going |

Feature specs, tickets and implementation notes live in GitHub issues. `Docs/Decisions/` holds the specs of features built before that change, plus numbered ADRs.

---

## 🔮 AI Features

AI is split between capabilities available now and features planned for later phases:

| Feature | Phase | Description |
|---------|-------|-------------|
| **Flag health analysis** | 1.5 ✅ | Natural language analysis of flag state, age, and strategy configuration |
| **Stale flag detection** | 1.5 ✅ | Uses `UpdatedAt` and caller-supplied staleness threshold to flag stale candidates |
| **AI unavailable fallback** | 1.5 ✅ | Missing Azure OpenAI endpoint returns `503` only on the AI health endpoint |
| **AI response contract validation** | 2 ✅ | Full flag coverage, allowed status values, and non-empty summary enforced before returning `200` |
| **Evaluation debugging** | 6 | "Why was this flag OFF for user X?" answered from engine reasons |
| **Flag debt + cleanup PRs** | 6 | Signals computed in code, ranked and explained by the model; a Roslyn CLI proposes the cleanup PR |
| **Rollout risk reasoning** | After v1.0 | "Is it safe to roll this flag out to 100%?" — answered in plain English |
| **Natural language rule drafting** | After v1.0 | Describe a rule in English; get a proposed configuration back |
| **Anomaly detection** | After v1.0 | Alert when evaluation patterns change unexpectedly |

AI proposes, a person approves: no AI feature changes a flag by itself (ADR-0009).

All AI features will use **Azure OpenAI** and **Semantic Kernel** — consistent with the Azure-native design principle.

---

## 🛠️ Tech Stack

| Category | Technology |
|----------|-----------|
| **Runtime** | .NET 10 / ASP.NET Core |
| **ORM** | EF Core 10 + Npgsql |
| **Database** | PostgreSQL 16 (Docker locally; Azure Database for PostgreSQL Flexible Server in production) |
| **Validation** | FluentValidation v12 |
| **Testing** | xUnit + Shouldly |
| **API Docs** | Scalar UI (replaces Swagger) |
| **Code Style** | CSharpier 1.x + `.editorconfig` |
| **CI/CD** | GitHub Actions |
| **AI (Dev Workflow)** | Claude API (Anthropic) — PR reviewer |
| **AI (Product)** | Azure OpenAI + Semantic Kernel |
| **Containerization** | Docker + Docker Compose |
| **Dev Environment** | VS Code Dev Containers |

---

## 🗺️ Roadmap

### Phase Progress

```
Phase 0  ✅  Foundation — domain, strategies, persistence, API
Phase 1  ✅  MVP Completion — validation, CI, error handling, tests, telemetry
Phase 1.5 ✅  Azure Foundation + AI — Key Vault, App Insights, AI analysis endpoint
Phase 2  ✅  Model Reset & Shared Engine — projects, flag Key, aggregate split, Banderas.Evaluation
Phase 3  ✅  Two Security Planes — OIDC/Entra for people, SDK keys for apps, rate limits, audit
Phase 4  ✅  Targeting — attribute rules, user targeting, weighted splits
Phase 5  ⭐  Delivery to Apps — OpenFeature provider, Ruleset sync, OFREP, NuGet
Phase 6      Insight & AI — evaluation debugging, flag-debt AI, Roslyn cleanup CLI
Phase 7  🚀  v1.0 on Azure — azd + Bicep, CD, load test, public image, launch
Phase 8      Admin UI
```

### Phase 1 Definition of Done

- [x] FluentValidation on all request DTOs
- [x] Global exception middleware — RFC 9457 ProblemDetails
- [x] Input sanitization + route parameter hardening
- [x] Name uniqueness with TOCTOU protection
- [x] Unit tests for strategies, evaluator, validators, services, and AI helpers
- [x] CI pipeline — format gate + zero-warnings build
- [x] AI PR reviewer in CI
- [x] Integration tests for all current endpoints
- [x] `.http` smoke test file
- [x] Seed data for local development
- [x] Evaluation decision logging

### Phase 1.5 Definition of Done

- [x] Azure Key Vault integration
- [x] Application Insights integration
- [x] AI flag health analysis endpoint
- [x] Prompt sanitization before AI calls
- [x] AI unavailability maps to `503 ProblemDetails`
- [x] Missing Azure OpenAI endpoint does not block non-AI app startup
- [x] Architecture review completed — gate: GO WITH CONDITIONS

### Phase 2 Progress

- [x] AI response semantic validation — full flag coverage, allowed statuses, non-empty summary
- [x] Archived state as terminal — guard clause on all `Flag` mutation methods
- [x] `IsSeeded` removed from domain entity — moved to EF Core shadow property
- [x] Archived-flag integration test coverage — PUT/DELETE/evaluate → 404, `FlagDomainException` → 409
- [x] Typed `StrategyConfig` value object — config/strategy consistency enforced by `Flag`
- [x] Mutation methods consolidated by concern — `Reconfigure`, `UpdateName`, `UpdateMetadata`, `Archive`
- [x] `Flag.Description` + `Flag.Tags` — operator metadata, zero-downtime migration, AI prompt enrichment
- [x] Contract tests for API responses — JSON wire shape pinned for all 4 success types and all error shapes
- [x] Model reset and shared evaluation engine — Projects, Environments, immutable Flag Key, `Banderas.Evaluation`, `/api/v1` (#84)
- [x] Restructure to hybrid vertical slices with architecture tests (ADR-0010)

### Phase 3 Definition of Done

- [x] JWT login for people through any OIDC provider; roles Viewer, Editor, Admin (#123)
- [x] Role policies per action; production configs and the Variation values they use are Admin-only (#124, #148)
- [x] Audit log of management actions, in the same transaction (#125)
- [x] SDK Keys per Environment on the evaluate route; CORS on evaluate only (#126)
- [x] Rate limits per person, key and client IP (#127)
- [x] `401`, `403` and `429` as ProblemDetails, declared in OpenAPI (#140, #145)
- [x] No endpoint anonymous except `/health/live` and `/health/ready`

### Phase 4 Definition of Done

- [x] Key patterns anchored by `\z` (#155); strict reading of rollouts (ADR-0013, #156)
- [x] `rules` rollouts: Rules, Conditions, Fallthrough, `ruleIndex` (#157)
- [x] Weighted Splits in a Rule or the Fallthrough (#158)
- [x] `attributes` on evaluate and the full operator set (#159)
- [x] Old rollout types converted to Rules and removed (#160)
- [x] Health Analysis sends a structural summary, never Condition values (#161)
- [x] Docs sweep and mutation baseline (#162)

---

## 🤝 Contributing

This project is in active development. Contributions, feedback, and questions are welcome.

Contribution guidelines are planned for Phase 7.

For questions or architectural discussions, open an issue.

---
