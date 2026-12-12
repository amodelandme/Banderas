# Current State — Banderas

> Update this file in any PR that changes the phase, next tasks, known issues or guardrails.
> What shipped: `git log` and merged PRs. Test results: CI. Feature history: GitHub issues
> and `Docs/Decisions/` (archive and ADRs). Rules: `CLAUDE.md` and `.claude/rules/`. Plan:
> `Docs/roadmap.md`.

---

## Status

**Phase 2 — Model Reset & Shared Evaluation Engine is complete.** Phases 0, 1, 1.5 and 2 are
done; **Phase 3 — Two Security Planes** is in progress, specified in #122 (sub-issues #123–#128): #123
(JWT login, `/health/live` and `/health/ready`) is done. The roadmap was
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
| `ae52c45` (#95's new engine tests) | **98.44%** | 126 | 1 | 1 |

The two mutants left are equivalent, so no test can kill them: `Evaluator.cs` `flag.Variations ?? []`
(a null menu has already failed the Off Variation check) and the `UnreachableException` message.
Re-run after changing the engine or its tests, and update this table when the score moves.

---

## Next tasks

1. **Build Phase 3 — Two Security Planes** (spec #122, ADR-0007, ADR-0008, ADR-0011, ADR-0012):
   #124 → #128 in order (#123 is done). #117, #121 (the Archived-Flag rule in one place), #130 (one
   error-handling pipeline), #131 (OpenAPI snapshot test), #140 (auth's 401/403 as ProblemDetails)
   and #141 (the bearer scheme in OpenAPI, for Scalar) are done.
   Phase 3 changes the OpenAPI document: update the snapshot on purpose (`.claude/rules/testing.md`).
2. Small follow-ups left by Phase 2 (each worth a ticket):
   - a **Rollout** glossary entry (and its types `everyone`, `percentage`, `roles`) through
     `/domain-modeling`;
   - Health Analysis staleness ignores config edits (configs have no timestamp).
3. Code review follow-ups (10 December 2026): #118 before the Phase 4 spec. #119 and its
   follow-up #138 (the published limits are checked against the Domain constants) are done.
   The deferred candidates and their triggers are in `Docs/roadmap.md`.

---

## Open known issues

### KI-007 — devcontainer network requires `Host=postgres`

- The connection string must use the Docker Compose service name, not `localhost`. This is
  correct for the devcontainer. Don't change it.
- **Long-term fix:** a full docker-compose devcontainer (Phase 7).

### KI-009 — `variationsInUse` order follows the database

- A 409 `VariationInUseException` lists its uses in the order the Flag's configs load, which
  Postgres doesn't fix. The set is right; the order can change between calls. Found by #130.
- **Fix:** order the uses (for example by Environment, then field) in
  `FlagDefinition.UpdateDefinition`, with a test.

### KI-010 — Variation keys accept a trailing newline

- `Variation.KeyPattern` (`^[a-z0-9\-_]+$`) ends in `$`, which in .NET also matches before a final
  `\n`. `Variation` and `VariationMenuRules` both use it, so a key like `"on\n"` is accepted.
  `FlagTags.Pattern` already uses `\z`. Found in the #138 review.
- **Fix:** change `$` to `\z` and add a test that `"on\n"` is a 400. First check stored Variations
  for keys that end in a newline: `VariationListConverter` re-runs the `Variation` constructor on
  read, so such a row would throw once the rule is tightened.

---

## Guardrails — not now

- No per-Project roles, SDK Key expiry or distributed rate limits (after v1.0; #122 "Out of scope")
- No header-based or otherwise fake dev auth: Development uses `dotnet user-jwts` (#122)
- No targeting rules (Phase 4) until a targeting spec is approved
- No SDK, Ruleset or OFREP endpoints (Phase 5)
- No caching beyond the in-memory Ruleset planned for Phase 5; no Redis before v1.0
- No UI work (Phase 8)
- No AI action that changes a flag (ADR-0009)
