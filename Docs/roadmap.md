# Roadmap — Banderas

> The long-range plan. Changes when a phase completes or the plan changes.
> For what's happening right now, see `Docs/current-state.md`.

---

## Product vision

**Azure-native. .NET-first. AI-assisted feature flag management.**

Banderas is for teams that live in the Microsoft ecosystem.

- **Azure-native.** Key Vault, App Insights, Container Apps and Azure OpenAI are part of the
  design, not integrations added later.
- **.NET-first.** A production-quality .NET SDK ships alongside the service. An ASP.NET Core
  team should be productive in under 15 minutes.
- **AI-assisted.** Natural-language flag health analysis, stale-flag detection, rollout risk
  reasoning and evaluation debugging are core features.
- **Open core.** Self-hostable and MIT licensed. Managed hosting and enterprise features are
  the business model.

**Target users:** mid-market .NET-on-Azure teams who find LaunchDarkly expensive and Unleash
under-supported.

**The demo that validates the product:**
1. Clone the repo.
2. Run `docker compose up`.
3. Use a working flag service with a .NET SDK.
4. Ask it *"which of my flags need attention?"*

All in under 15 minutes. Every phase builds toward that demo. When two technical approaches
are both valid, choose the one that better serves Azure-native deployment, SDK ergonomics,
or AI integration.

---

## Phase map

| Phase | Name | Status |
|-------|------|--------|
| 0 | Foundation | ✅ Complete |
| 1 | MVP Completion | ✅ Complete |
| 1.5 | Azure Foundation + AI Integration | ✅ Complete |
| 2 | Testing & Reliability | 🚧 In progress |
| 3 | Auth, Authorization & Rate Limiting | Planned |
| 4 | Observability & Debugging | Planned |
| 5 | Advanced Rollout Strategies | Planned |
| 6 | Performance & Scaling | Planned |
| 7 | .NET SDK | ⭐ Key milestone |
| 8 | Production Readiness | Planned |
| 9 | Open Core Launch | Planned |

---

## Completed phases

- **Phase 0 — Foundation ✅**
  - domain model;
  - registry-dispatch evaluator with None/Percentage/RoleBased strategies;
  - EF Core + Postgres;
  - controllers with Scalar UI;
  - DTO-only service boundary.
- **Phase 1 — MVP ✅**
  - FluentValidation v12 and `InputSanitizer`;
  - RFC 9457 error middleware and `RouteParameterGuard`;
  - TOCTOU-safe name uniqueness;
  - CI (format gate, zero-warnings build, unit and integration jobs, AI PR reviewer);
  - evaluation logging, locked NuGet restore, seed data, `.http` smoke tests.
- **Phase 1.5 — Azure + AI ✅**
  - Key Vault (PR #50);
  - Application Insights (PR #51);
  - `POST /api/flags/health` AI analysis with `IPromptSanitizer` (PR #52);
  - a phase-end architecture review with gate decision GO WITH CONDITIONS
    (`Docs/Decisions/architecture-review-phase1/`). All conditions have since been closed.

---

## 🧪 Phase 2 — Testing & Reliability

**Shipped so far:**
- AI response semantic validation;
- archived state made terminal (PR #59);
- `IsSeeded` moved out of the domain;
- archived-flag integration coverage;
- the typed `StrategyConfig` value object;
- concern-named mutations;
- `Description` + `Tags` metadata;
- API contract tests (PR #65);
- the `Variation` value object (definition layer).

**Open:**
* [ ] `Flag` → `FlagDefinition` / `FlagEnvironmentConfig` aggregate split. This also moves
      `Description` / `Tags` off the per-environment `Flag`.
* [ ] Handle invalid strategy configurations gracefully
* [ ] Test environment-specific behavior edge cases
* [ ] Mutation testing baseline

---

## 🔐 Phase 3 — Authentication, Authorization & Rate Limiting

* [ ] JWT bearer authentication on all flag management endpoints
* [ ] Role-based access to create/update flags and to environment-specific actions
* [ ] Rate limiting on `/api/evaluate`, keyed on caller identity
* [ ] Audit trail: who changed what

---

## 📊 Phase 4 — Observability & Debugging

* [ ] Evaluation trace endpoint: "Why was this flag ON/OFF for user X?"
* [ ] `FlagQuery` record, replacing the nullable `EnvironmentType?` repository parameter
* [ ] Agentic AI: AI-initiated flag disable/archive with guardrails (requires Phase 3 auth
      and audit logging)
* [ ] Evaluation counts, strategy usage, success/failure rates
* [ ] Anomaly detection on evaluation patterns

---

## 🎯 Phase 5 — Advanced Rollout Strategies

* [ ] Evaluation returns a variation key instead of `bool`
* [ ] Attribute-based targeting rules
* [ ] User targeting by ID
* [ ] Time-based activation (scheduled flags)
* [ ] Gradual rollout (time + percentage)
* [ ] Dynamic strategy registration (DI-driven)

---

## ⚡ Phase 6 — Performance & Scaling

* [ ] In-memory cache between service and repository
* [ ] Redis option for distributed deployments
* [ ] Horizontal scaling validation
* [ ] Cache results for `POST /api/flags/health`

---

## 📦 Phase 7 — .NET SDK ⭐

* [ ] `Banderas.Client` NuGet package: `IBanderasClient.IsEnabledAsync(flagKey, userId, roles)`
* [ ] Separate the stable flag `Key` from the display `Name` (migration + new unique index)
* [ ] `services.AddBanderasClient()`, `UseBanderas()`, and the `[RequireFlag("...")]` filter
* [ ] SDK docs and quickstart
* [ ] NuGet publish via GitHub Actions on tag

---

## 🚀 Phase 8 — Production Readiness

* [ ] CD pipeline to Azure Container Apps, with Managed Identity
* [ ] SLA baseline (p99 evaluation latency)
* [ ] Full docker-compose devcontainer (resolves KI-007)
* [ ] Network hardening: Key Vault and App Insights on Selected Networks

---

## 🌐 Phase 9 — Open Core Launch

* [ ] Public repo prep: `CONTRIBUTING.md`, issue templates
* [ ] Self-hosted image on GitHub Container Registry
* [ ] Managed hosting offering documented
* [ ] Launch post and demo video

---

## 🔭 Long-term

* An observability + experimentation platform: A/B testing, real-time dashboards
* Optional service split: management (CRUD) / evaluation (read-heavy) / metrics
