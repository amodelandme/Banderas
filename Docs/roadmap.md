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
  reasoning and evaluation debugging are core features. AI proposes, a person approves
  (ADR-0009).
- **Open core.** Self-hostable and MIT licensed. Managed hosting and enterprise features are
  the business model.

**Target users:** mid-market .NET-on-Azure teams who find LaunchDarkly expensive and Unleash
under-supported.

**The demo that validates the product:**
1. Clone the repo.
2. Run `docker compose up`.
3. Use a working flag service through its OpenFeature .NET provider.
4. Ask it *"which of my flags need attention?"*

All in under 15 minutes. Every phase builds toward that demo. When two technical approaches
are both valid, choose the one that better serves Azure-native deployment, SDK ergonomics,
or AI integration.

---

## Phase map

The plan was re-sequenced after the December 2026 architecture review. Decisions:
`Docs/Decisions/adr/` (ADR-0001 to ADR-0009).

| Phase | Name | Status |
|-------|------|--------|
| 0 | Foundation | ✅ Complete |
| 1 | MVP Completion | ✅ Complete |
| 1.5 | Azure Foundation + AI Integration | ✅ Complete |
| 2 | Model Reset & Shared Evaluation Engine | ✅ Complete |
| 3 | Two Security Planes | ✅ Complete |
| 4 | Targeting | ✅ Complete |
| 5 | Delivery to Apps (SDK) | ⭐ Key milestone |
| 6 | Insight & AI | Planned |
| 7 | v1.0 on Azure | 🚀 Launch |
| 8 | Admin UI | Planned |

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

## ✅ Phase 2 — Model Reset & Shared Evaluation Engine

The one API break: every model and contract change lands here, before anyone depends on the
API.

**Shipped before the spec (#84):**
- AI response semantic validation;
- archived state made terminal (PR #59);
- `IsSeeded` moved out of the domain;
- archived-flag integration coverage;
- the typed `StrategyConfig` value object;
- concern-named mutations;
- `Description` + `Tags` metadata;
- API contract tests (PR #65);
- the `Variation` value object (definition layer).

**Before the model work:**
* [x] Migrate FluentAssertions to Shouldly (#78)
* [x] Cleanup: telemetry strategy label for disabled evaluations, `[GeneratedRegex]` in
      `Variation` and `CreateFlagRequestValidator`, stale converter comment, README phase
      and contract-test lines, one solution file

**Model and engine** (spec #84, sub-issues #85–#96):
* [x] Projects and Environments as data; remove `EnvironmentType` (ADR-0002) — #87
* [x] `FlagDefinition` / `EnvironmentConfig` split, with the immutable Flag Key, archive on
      the definition, and keys never reused (ADR-0001). Migrations expand, then drop the old
      table; the seeder repopulates — #88, #90, #93, #94
* [x] `Banderas.Evaluation` engine returning an Evaluation Detail (variation, value, reason);
      off variation when disabled, reason Error on bad config (ADR-0005) — #86
* [x] Frozen bucketing: Key + salt, specified byte order, 10,000 buckets, golden test
      vectors (ADR-0006) — #85
* [x] Rollouts stored as one self-describing `jsonb` document, parsed into typed records — #89
* [x] Split `IBanderasService` into management, evaluation and health services — #89–#92,
      then concrete per-feature services after the restructure (ADR-0010, #111)
* [x] `/api/v1/projects/{project}/...` routes; contract tests rewritten — #87–#92, #94
* [x] Environment-specific edge-case tests — #91
* [x] Mutation-testing baseline (Stryker.NET) on the engine — #95
* [x] Docs and agent rules for the new model — #96

**Also shipped:** the restructure from five Clean Architecture projects to hybrid vertical
slices with architecture tests (ADR-0010, #111–#113).

**Done when:** evaluation returns a variation and a reason, the API break has shipped, and a
mutation score is recorded.

---

## ✅ Phase 3 — Two Security Planes

Spec #122 (sub-issues #123–#128). ADR-0007, ADR-0008, ADR-0011, ADR-0012.

**Before starting:**

* [x] #117 (architecture rule: `Infrastructure` and `Shared` don't depend on features), so
      auth, rate-limit and audit code in `Infrastructure/Http` starts clean
* [x] #121 (the Archived-Flag rule in one place; archiving an Archived Flag is 409), so the
      audit log wraps one rule
* [x] #130 (one error-handling pipeline), so auth's 401/403 land in it

**Phase 3:**

* [x] JWT bearer auth for people through any OIDC provider; Entra ID app roles by default
      (Admin, Editor, Viewer); `/health/live` and `/health/ready` — #123
* [x] 401 and 403 as ProblemDetails; the bearer scheme in OpenAPI — #140, #141
* [x] Role policies per action; only Admins change Environments marked as production — #124,
      and the Variation values production uses — #148
* [x] Audit log of management actions, written in the same transaction — #125
* [x] Server Keys and Client Keys per Environment: hashed, two active keys for rotation,
      last-used time; CORS on evaluate only — #126
* [x] Rate limits partitioned by user identity, Server Key, Client Key and client IP; Forwarded
      Headers from known proxies — #127
* [x] 401, 403 and 429 declared in OpenAPI — #145
* [x] Docs sweep — #128

**Done when:** no endpoint is anonymous except health probes. ✅ Met: the fallback policy closes
every endpoint, and `AnonymousEndpointTests` fails on any anonymous one but the two probes.

---

## ✅ Phase 4 — Targeting

**Before the targeting spec:** #118 (done). **Before the engine work:** KI-010, with every
key pattern anchored by `\z` (#155).

Design session: 14 December 2026. Decisions: ADR-0013; the spec issue records the rest.

Spec #154, tickets #155–#162.

* [x] Every key pattern anchored by `\z` (KI-010) — #155
* [x] One Rollout shape: ordered Rules (Conditions joined by AND, first match wins), then a
      Fallthrough. A Rule or the Fallthrough serves a Variation or a Split — #157
* [x] Attributes on the Evaluation context: string, number or boolean — #159
* [x] Conditions: `in`, `notIn`, `startsWith`, `endsWith`, `contains`, `greaterThan`,
      `greaterThanOrEqual`, `lessThan`, `lessThanOrEqual` — #157, #159
* [x] User targeting by ID and by role, as Conditions on the built-in `userId` and `roles` — #157
* [x] Weighted Splits across Variations, on the frozen Bucket (no new bucketing ADR) — #158
* [x] Readers reject unknown fields (ADR-0013) — #156
* [x] `everyone`, `percentage` and `roles` converted to Rules by a migration, then removed — #160
* [x] Health Analysis sends the model a summary of each Rollout, never Condition values — #161
* [x] Language-neutral golden vectors and an SDK-author spec for Rules
      (`Banderas.Tests/EvaluationEngine/rules-format.md`) — #157–#160, #162
* [x] Docs sweep; engine mutation score kept at 95% or higher — #162

**Done when:** rules evaluate through the shared engine and are covered by golden tests, so
the SDK ships with the complete Ruleset format. ✅ Met: `rules` is the only Rollout type,
`rules-golden-vectors.json` pins every rule in `rules-format.md`, and Stryker scores the engine
above 95%.

---

## 📦 Phase 5 — Delivery to Apps ⭐

ADR-0003 and ADR-0004.

* [ ] Ruleset endpoint per Environment, with ETag/304, behind Server Keys. First, lift the
      private `FlagEvaluationService.ToRulesetFlag` into a named Ruleset builder (Environment
      and Flags in, Ruleset out) that remote evaluation and this endpoint share, so the
      fail-closed policy is unit-tested once (code review, December 2026)
* [ ] In-memory Ruleset per Environment on the server, invalidated on write
* [ ] OFREP single and bulk evaluation endpoints behind Client Keys (recheck the OFREP spec
      version first). Map the flat OFREP context to the user ID, roles and Attributes, and
      decide whether unsupported values (arrays, objects, dates) are rejected or ignored
* [ ] A `formatVersion` on the Ruleset, for diagnostics. Safety comes from readers rejecting
      unknown fields (ADR-0013), not from the version
* [ ] OpenFeature .NET provider: polling, last-known-good Ruleset, an internal data-source
      seam for future streaming
* [ ] ASP.NET Core helpers and the `[RequireFlag("...")]` filter
* [ ] Evaluation Summary ingest endpoint
* [ ] SDK docs and quickstart; NuGet publish via GitHub Actions on tag

**Done when:** the 15-minute demo works locally from a clean clone.

---

## 📊 Phase 6 — Insight & AI

* [ ] "Why was this flag ON/OFF for user X?" from engine Reasons
* [ ] `FlagQuery` record for filtered flag listing
* [ ] Evaluation dashboards (App Insights workbook from Evaluation Summaries)
* [ ] Flag-debt signals computed in code (last evaluated, last changed, one variation
      served to everyone, identical across environments); only candidates go to the model,
      which ranks and explains
* [ ] `banderas` CLI (dotnet tool): management commands, Roslyn code references, and
      proposed cleanup pull requests that a person reviews and merges

**Done when:** "which flags need attention?" returns a ranked list and a ready-to-review
cleanup PR.

---

## 🚀 Phase 7 — v1.0 on Azure

* [ ] `azd` + Bicep template: Container Apps, Postgres Flexible Server, Key Vault, App
      Insights, Managed Identity, private networking
* [ ] Trusted proxies for the ingress subnet, so the no-credential rate limit is per client
      (KI-012)
* [ ] An audit-log retention period (kept until purged by hand since Phase 3; the threat model
      records why)
* [ ] CD on tag
* [ ] Load test and p99 evaluation latency target
* [ ] Full docker-compose devcontainer (resolves KI-007)
* [ ] Self-hosted image on GitHub Container Registry
* [ ] Public repo prep: `CONTRIBUTING.md`, issue templates, docs
* [ ] Launch post and demo video

The operator interface for v1.0 is the CLI plus Scalar.

**Done when:** `azd up` deploys a working instance and v1.0.0 is tagged.

---

## 🖥️ Phase 8 — Admin UI

* [ ] A full, well-designed web UI for flags, environments, rollouts, targeting and keys,
      with OIDC login and role-aware screens
* [ ] An "explain this result" debug view: its own management endpoint behind a person's JWT
      (Viewer or above). The evaluate endpoint stays SDK-Key-only (Phase 3), so the two
      security planes don't share a route
* [ ] Key list highlights SDK Keys that are old or unused (thresholds decided then; the API
      returns `createdAt` and `lastUsedAt` from Phase 3)

Framework and design system are decided at the start of the phase. Until then, "No UI work"
remains a guardrail.

---

## Deferred design work (code review, 10 December 2026)

The review of the Phase 2 code raised seven candidates. Three are tickets: #117 (before
Phase 3), #118 (before the Phase 4 spec, with the "config in an Environment" lookup folded
in) and #119 (any time). The Ruleset builder is under Phase 5. The rest wait for a trigger, as
does one candidate from the Phase 4 design (14 December 2026):

| Candidate | Do it when |
|---|---|
| **Variation menu rules in one place.** `Features/Flags/VariationMenuRules` and `Domain/ValueObjects/Variation` + `VariationMenu` hold the same rules. They match today; drift would turn a 400 into a 409. The key rule is shared since #155 (`Variation.IsValidKey`); the value-for-Kind check and the menu invariants (count, one Kind, unique keys and values) are still written twice. Fix: the domain returns field errors, the validator translates them, as with `FlagName` | Any change to the value or menu rules, or when Rules (#157) need the menu's checks outside the Flag validators |
| **Bucket by an Attribute other than the user ID** (Phase 4 design). A Split would hash, say, `companyId`, so a whole company gets one Variation. The formula doesn't change, but the SDK spec must say how a number becomes the hashed string, and what a missing Attribute gives | The first request for company-level (B2B) consistency. Until then, an app can send the company ID as the user ID for that Flag |
| **Health Analysis Key remap inside the input builder.** `FlagHealthService` maps sanitized Keys back to stored Keys with `ToDictionary`. It's safe today, because `[REDACTED]` holds characters a Key can't, so no two Keys sanitize alike | Any change to `PromptSanitizer`'s replacement text or to the Flag Key pattern, or Phase 6's Health Analysis work |

---

## Cut

* Agentic AI disable/archive: replaced by "AI proposes, a person approves" (ADR-0009)
* Dynamic strategy registration: server-only strategies can't run in the SDK; new behaviour
  comes from rules as data (ADR-0005)

## After v1.0

* Redis and horizontal-scaling validation
* Caching `POST /api/flags/health` results
* Scheduled flags and gradual (time + percentage) rollouts
* Anomaly detection on evaluation patterns
* Streaming Ruleset updates (SSE) (ADR-0003)
* Relay proxy / sidecar: a small deployable that polls the Ruleset (Server Key), serves it to
  SDKs and answers OFREP locally, cutting fan-out and riding out upstream outages. It must
  validate Client Keys and forward Evaluation Summaries. Phase 5 should keep the Ruleset
  polling client and the OFREP adapter reusable outside `Banderas.Api` so this stays cheap
* Natural-language rule drafting (as proposals only)
* Segments: named, reusable groups of users that Rules refer to (Phase 4 design). Until then,
  an app sends a shared fact as an Attribute, such as `isBeta`
* Stable Rule IDs, so evaluation results and audit diffs survive reordering Rules (Phase 4
  returns the Rule's position)
* Organizations, teams and multi-tenancy (ADR-0002), including roles per Project (Phase 3 roles apply to the whole installation)
* Experimentation: A/B analysis, real-time dashboards
* Managed hosting offering
* Allowed browser origins per Environment for Client Keys (Phase 3 evaluate routes allow any
  origin)
