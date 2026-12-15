# Current State — Banderas

> Update this file in any PR that changes the phase, next tasks, known issues or guardrails.
> What shipped: `git log` and merged PRs. Test results: CI. Feature history: GitHub issues
> and `Docs/Decisions/` (archive and ADRs). Rules: `CLAUDE.md` and `.claude/rules/`. Plan:
> `Docs/roadmap.md`.

---

## Status

**Phase 4 — Targeting is complete** (spec #154, tickets #155–#162). Phases 0, 1, 1.5, 2, 3 and 4 are
done; **Phase 5 — Delivery to Apps** is next. The roadmap was re-sequenced after the December 2026
architecture review (ADR-0001 to ADR-0009).

Phase 4 delivered (details: `Docs/architecture.md`, "Evaluation engine"; the format for SDK authors:
`Banderas.Tests/EvaluationEngine/rules-format.md`, pinned by `rules-golden-vectors.json`):

- **One Rollout format, `rules`:** an ordered list of Rules (Conditions joined by AND, the first Rule
  met decides), then a Fallthrough. A Rule or the Fallthrough serves one Variation or a weighted
  Split (#157, #158). The result carries `ruleIndex`; Reasons are `TargetingMatch`, `Split` and
  `Default`.
- **Attributes:** evaluate takes string, number or boolean `attributes` beside `userId` and
  `roles`, rejected (never cleaned) when invalid; nine operators; numbers compared as exact
  decimals; roles folded for ASCII letters only (#156, #159).
- **Strict reading** (ADR-0013): an unknown field or operator anywhere is `ParseError` (#156).
- **Migration:** every stored `everyone`, `percentage` and `roles` rollout converted to `rules` with
  a `flag.config.migrated` Audit Entry each, then the old types removed: they give 400 (#160).
  Splits reuse the frozen bucketing, so nobody moved.
- **Write-side limits** published in OpenAPI: 32 KB, 50 Rules, 10 Conditions per Rule, 500 values per
  Condition, 256 characters per value, Attribute-name pattern. The engine enforces none.
- **Health Analysis** sends a structural `RolloutSummary`, never Condition values (#161).
- Breaking change to the management API before v1.0: old rollout types are a 400 (release note).

Phase 3 — Two Security Planes (spec #122, sub-issues #123–#128, plus #140, #141, #145 and #148)
delivered (details: `Docs/architecture.md`, "Security planes"; threat model:
`Docs/Security/adr-input-security-model-v1.1.md`):

- **People** log in with a JWT from any OIDC provider (ADR-0008) and act by role, Viewer, Editor or
  Admin, in every Project (ADR-0011). Only an Admin changes a config in an Environment marked as
  production, or a Variation value such a config uses; the services check both (ADR-0012).
- **Applications** evaluate with an SDK Key (Server or Client) for one Environment: hashed, two active
  per kind for rotation, revocable, `lastUsedAt`. Evaluate is the only route with CORS.
- **Audit log:** one append-only entry per management change, in the same transaction; Admins read it
  at `GET /api/v1/audit`.
- **Rate limits:** a token-bucket Allowance per person, per key, or per client IP; 429 with
  `Retry-After`.
- No endpoint is anonymous except `/health/live` and `/health/ready`, which are also never rate
  limited (OpenAPI and Scalar are mapped, anonymously, in Development only). 401, 403 and 429 are ProblemDetails, declared on every operation in OpenAPI.

Phase 2 (spec #84, sub-issues #85–#96) delivered:

- Projects and Environments as data, with a seeded `default` Project (`development`,
  `staging`, `production`).
- Flags split into a definition (immutable Flag Key, renameable Name, Variations, salt) and a
  config per Environment, created eagerly. Archived Keys are never reused.
- `Banderas.Evaluation`, the shared engine: Ruleset in, Evaluation Detail (Variation, value,
  Reason, error code) out, with frozen bucketing and golden test vectors.
- Every route under `/api/v1/projects/{project}/...`. The old `/api/flags`, `/api/flags/health`
  and `/api/evaluate` routes and the old `Flag` model are gone (#94).
- AI Health Analysis scoped to one Project.
- A Stryker.NET mutation baseline for the engine (below).

After #94, the code moved from five Clean Architecture projects to hybrid vertical slices:
`Banderas.Domain`, `Banderas.Evaluation`, and `Banderas.Api` organised by feature folder, with
architecture tests (ADR-0010, #111–#113).

### Engine mutation score (baseline)

Stryker.NET 5.2.0 on `Banderas.Evaluation`, 2026-12-09:

| Commit | Score | Killed | Survived | No coverage |
|---|---|---|---|---|
| `e9ec8ce` (`dev`, before #95) | 78.91% | 101 | 23 | 4 |
| `ae52c45` (#95's new engine tests) | 98.44% | 126 | 1 | 1 |
| #118 (`Rollout.VariationReferences`, `CheckMenu`), 2026-12-12 | 98.51% | 132 | 1 | 1 |
| #156 (strict reading, ASCII role folding), 2026-12-14 | 98.16% | 160 | 2 | 1 |
| #157 (`rules` rollouts, path-carrying errors), 2026-12-14 | 98.59% | 279 | 2 | 2 |
| #158 (weighted Splits), 2026-12-14 | 98.37% | 362 | 2 | 4 |
| #159 (Attributes, the full operator set, exact numbers), 2026-12-14 | 97.56% | 480 | 7 | 5 |
| #160 (old rollout types removed), 2026-12-14 | 97.35% | 404 | 7 | 4 |
| #162 (Phase 4 close: 21 more golden vectors, no engine change), 2026-12-15 | **97.35%** | 404 | 7 | 4 |

The eleven mutants left are equivalent, so no test can kill them: `Evaluator.cs` `flag.Variations ?? []`
(a null menu has already failed the Off Variation check), both
mutants of `path is null` in `Rollout.Relative` (the only parse failure without a path, a missing
`type`, returns before `Relative` is called), and both mutants of the `UnreachableException` after the
loop in `Serve.Choose` (validated weights add up to 100, so every Bucket finds an entry first), and
the `UnreachableException` message in `Condition.Matches` (`Rollout.Parse` rejects unknown operators),
and five in `AttributeValue`: `e >= 0` / `dot >= 0` → `> 0` in `Canonical` (a JSON number never starts
with `e` or `.`), its `"0"` and its exponent arithmetic (both sides of the exactness check go through
`Canonical`, so a consistent change can't make them differ), and `HasValueSequence` in the converter
(only a streamed reader splits a number).
Write `Validate` loops without `is not { } x` + `continue`, and conditions without `is { } x`: Stryker's
mutants of those patterns don't compile, and its Safe Mode then drops every mutant in the method (the first #157 run scored 75%).
Re-run after changing the engine or its tests, and update this table when the score moves.

---

## Next tasks

1. **Spec Phase 5 — Delivery to Apps** (`Docs/roadmap.md`; ADR-0003, ADR-0004): the Ruleset
   endpoint, the in-memory Ruleset, OFREP and the OpenFeature .NET provider. The SDK ships
   `rules-format.md` as it stands, so settle the OFREP context mapping and `formatVersion` in that
   spec. Fix KI-011 and KI-013 before a generated client or SDK promises one error shape.
2. Small follow-up left by Phase 2 (worth a ticket): Health Analysis staleness ignores config
   edits (configs have no timestamp).
3. Code review follow-ups (10 December 2026): #118 (one configure operation; Variations in use
   from the engine), #119 and its follow-up #138 (the published limits are checked against the
   Domain constants) are done.
   The deferred candidates and their triggers are in `Docs/roadmap.md`.

---

## Open known issues

### KI-007 — devcontainer network requires `Host=postgres`

- The connection string must use the Docker Compose service name, not `localhost`. This is
  correct for the devcontainer. Don't change it.
- **Long-term fix:** a full docker-compose devcontainer (Phase 7).

### KI-011 — Framework-written client errors skip the house ProblemDetails shape

- Some errors are answered by ASP.NET before an action runs, so they never reach `ProblemResponses`
  and `.claude/rules/api.md`'s single shape. Confirmed: a request body without
  `Content-Type: application/json` gets a 415 whose body has an RFC link as `type`, a `traceId`, and
  no `detail` or `instance`. 405 and 406 are likely the same; not yet checked. Found in the #124 review.
- **Impact:** low. Only a client built wrong triggers these, and its developer sees it while writing
  the client, but a client that reads `detail` gets nothing.
- **Fix:** first list which statuses the framework writes (`ApiBehaviorOptions.ClientErrorMapping`,
  routing's 405), then answer each with `ProblemResponses` and test it with
  `AssertProblemBodyAsync`. Worth doing before a generated client or SDK promises one error shape.

### KI-012 — Trusted proxies are not configured yet

- Banderas believes `X-Forwarded-For` only from loopback and the addresses in
  `ForwardedHeaders:KnownProxies` / `KnownNetworks` (#127). Both lists ship empty, because nothing
  runs behind a proxy yet.
- **Impact:** none today. Once Banderas runs behind Azure ingress (Container Apps, App Service, Front
  Door), every request without a valid credential seems to come from the proxy's IP, so all such
  clients share one 30/minute Allowance: one noisy client gets the others a 429. Requests with a JWT
  or SDK Key are not affected; their Allowance is per person or per key.
- **Fix (configuration only, no code change):** when the first Azure deployment is set up, set
  `ForwardedHeaders__KnownNetworks__0` to the ingress subnet in CIDR notation (Container Apps' ingress
  addresses change, so trust its subnet rather than single addresses). Then check that a 429 from one
  client IP leaves another alone.

### KI-013 — Validator 400s and service 400s have different bodies

- A request a validator rejects (any controller's `ValidationProblem(...)`, for example evaluate with
  `"userId": " x "`) gets `application/problem+json` with only `title`, `status` and `errors`. A
  `BanderasValidationException` 400 (for example a rollout `TryConfigure` rejects) also has `type`,
  `detail` and `instance`, written by `ProblemResponses`. `.claude/rules/api.md` says they share one
  shape. Found running the smoke requests for #162.
- **Impact:** low. Both carry `errors` keyed by field; a client that reads `detail` or `type` gets
  nothing from the more common one.
- **Fix:** answer validator failures through `ProblemResponses` (or throw
  `BanderasValidationException`), and assert every member on one validator 400 per route family.

---

## Guardrails — not now

- No per-Project roles, per-Environment allowed origins, SDK Key expiry or distributed rate limits
  (after v1.0; #122 "Out of scope")
- No header-based or otherwise fake dev auth: Development uses `dotnet user-jwts` (#122)
- No anonymous endpoint besides the two health probes (`AnonymousEndpointTests`), and no JWT on the
  evaluate route: the two security planes never share a route (ADR-0007)
- No auditing of evaluations or Health Analysis; no audit purge endpoint (retention: threat model)
- No SDK, Ruleset or OFREP endpoints until a Phase 5 spec is approved
- No Segments, bucketing by an Attribute other than the user ID, stable Rule IDs, OR / NOT / nested
  logic, datetime or array Attributes, type coercion, or case-insensitive Attribute strings (#154
  "Out of Scope")
- No caching beyond the in-memory Ruleset planned for Phase 5; no Redis before v1.0
- No UI work (Phase 8)
- No AI action that changes a flag (ADR-0009)
