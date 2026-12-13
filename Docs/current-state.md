# Current State — Banderas

> Update this file in any PR that changes the phase, next tasks, known issues or guardrails.
> What shipped: `git log` and merged PRs. Test results: CI. Feature history: GitHub issues
> and `Docs/Decisions/` (archive and ADRs). Rules: `CLAUDE.md` and `.claude/rules/`. Plan:
> `Docs/roadmap.md`.

---

## Status

**Phase 2 — Model Reset & Shared Evaluation Engine is complete.** Phases 0, 1, 1.5 and 2 are
done; **Phase 3 — Two Security Planes** is in progress, specified in #122 (sub-issues #123–#128): #123
(JWT login, `/health/live` and `/health/ready`), #124 (role policies per action and the production rule
in `FlagConfigService`), #125 (audit log), #126 (SDK Keys on the evaluate route, CORS) and #127 (rate
limits, Forwarded Headers) are done. No endpoint is anonymous except the two health probes, and every
endpoint but those two is rate limited. The roadmap was
re-sequenced after the December 2026 architecture review (ADR-0001 to ADR-0009).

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
| #118 (`Rollout.VariationReferences`, `CheckMenu`), 2026-12-12 | **98.51%** | 132 | 1 | 1 |

The two mutants left are equivalent, so no test can kill them: `Evaluator.cs` `flag.Variations ?? []`
(a null menu has already failed the Off Variation check) and the `UnreachableException` message.
Re-run after changing the engine or its tests, and update this table when the score moves.

---

## Next tasks

1. **Build Phase 3 — Two Security Planes** (spec #122, ADR-0007, ADR-0008, ADR-0011, ADR-0012):
   #128, the docs sweep, is left (#123 to #127 are done). #117, #121 (the Archived-Flag rule in one place), #130 (one
   error-handling pipeline), #131 (OpenAPI snapshot test), #140 (auth's 401/403 as ProblemDetails)
   and #141 (the bearer scheme in OpenAPI, for Scalar) are done.
   Phase 3 changes the OpenAPI document: update the snapshot on purpose (`.claude/rules/testing.md`).
2. Small follow-ups left by Phase 2 (each worth a ticket):
   - a **Rollout** glossary entry (and its types `everyone`, `percentage`, `roles`) through
     `/domain-modeling`;
   - Health Analysis staleness ignores config edits (configs have no timestamp).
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

### KI-010 — Variation keys accept a trailing newline

- `Variation.KeyPattern` (`^[a-z0-9\-_]+$`) ends in `$`, which in .NET also matches before a final
  `\n`. `Variation` and `VariationMenuRules` both use it, so a key like `"on\n"` is accepted.
  `FlagTags.Pattern` already uses `\z`. Found in the #138 review.
- **Fix:** change `$` to `\z` and add a test that `"on\n"` is a 400. First check stored Variations
  for keys that end in a newline: `VariationListConverter` re-runs the `Variation` constructor on
  read, so such a row would throw once the rule is tightened.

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

---

## Guardrails — not now

- No per-Project roles, SDK Key expiry or distributed rate limits (after v1.0; #122 "Out of scope")
- No header-based or otherwise fake dev auth: Development uses `dotnet user-jwts` (#122)
- No targeting rules (Phase 4) until a targeting spec is approved
- No SDK, Ruleset or OFREP endpoints (Phase 5)
- No caching beyond the in-memory Ruleset planned for Phase 5; no Redis before v1.0
- No UI work (Phase 8)
- No AI action that changes a flag (ADR-0009)
