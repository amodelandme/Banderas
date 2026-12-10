# Current State — Banderas

> Update this file in any PR that changes the phase, next tasks, known issues or guardrails.
> What shipped: `git log` and merged PRs. Test results: CI. Feature history: GitHub issues
> and `Docs/Decisions/` (archive and ADRs). Rules: `CLAUDE.md` and `.claude/rules/`. Plan:
> `Docs/roadmap.md`.

---

## Status

**Phase 2 — Model Reset & Shared Evaluation Engine is complete.** Phases 0, 1, 1.5 and 2 are
done; **Phase 3 — Two Security Planes** is next and not yet specified. The roadmap was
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

1. **Specify Phase 3 — Two Security Planes** (`Docs/roadmap.md`, ADR-0007, ADR-0008): OIDC/JWT
   for people, per-Environment Server and Client Keys for applications, rate limits, audit log.
2. Small follow-ups left by Phase 2 (each worth a ticket):
   - a **Rollout** glossary entry (and its types `everyone`, `percentage`, `roles`) through
     `/domain-modeling`;
   - archive of an already-archived Flag gives 404 while other changes to it give 409 (#121,
     before Phase 3);
   - Health Analysis staleness ignores config edits (configs have no timestamp);
   - `RouteParameterGuard.ValidateName` is unused since #94 (#117);
   - `Infrastructure/Http` references two features (`GlobalExceptionMiddleware` →
     `AiAnalysisUnavailableException`, `RolloutSchemaTransformer` → Flags DTOs), and no
     architecture rule checks references from `Infrastructure` to features (#117, before
     Phase 3).
3. Code review follow-ups (10 December 2026): #118 before the Phase 4 spec, #119 any time.
   The deferred candidates and their triggers are in `Docs/roadmap.md`.

---

## Open known issues

### KI-007 — devcontainer network requires `Host=postgres`

- The connection string must use the Docker Compose service name, not `localhost`. This is
  correct for the devcontainer. Don't change it.
- **Long-term fix:** a full docker-compose devcontainer (Phase 7).

---

## Guardrails — not now

- No authentication or authorization (Phase 3)
- No targeting rules (Phase 4) until a targeting spec is approved
- No SDK, Ruleset or OFREP endpoints (Phase 5)
- No caching beyond the in-memory Ruleset planned for Phase 5; no Redis before v1.0
- No UI work (Phase 8)
- No AI action that changes a flag (ADR-0009)
