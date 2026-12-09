# Current State — Banderas

> Update this file in any PR that changes the phase, next tasks, known issues or guardrails.
> What shipped: `git log` and merged PRs. Test results: CI. Feature history: GitHub issues
> and `Docs/Decisions/` (archive and ADRs). Rules: `CLAUDE.md` and `.claude/rules/`. Plan:
> `Docs/roadmap.md`.

---

## Status

**Phase 2 — Model Reset & Shared Evaluation Engine** (in progress). Phases 0, 1 and 1.5 are
complete. The roadmap was re-sequenced after the December 2026 architecture review
(ADR-0001 to ADR-0009).

Phase 2 is specified in #84 and split into sub-issues #85–#96. Done so far:

- #85 — frozen bucketing and golden test vectors in `Banderas.Evaluation`.
- #86 — the engine's evaluate call returns an Evaluation Detail; rollout documents are parsed
  and validated by the engine. Not yet called by the server (#91).
- #87 — Projects and Environments on `/api/v1`. The default Project and its three Environments
  are seeded through EF Core's `UseSeeding`, wherever migrations run.
- #88 — flag definitions with eager environment configs on `/api/v1/projects/{project}/flags`
  (create, list, get, archive). Creating a Flag or an Environment gives every pair an off config
  serving the first Variation.

The old `/api/flags` and `/api/evaluate` routes and the `Flag` model still serve traffic until
#94 removes them (expand–contract).

---

## Next tasks

Ordered by the sub-issues' "blocked by" links. Check them on GitHub before starting.

1. **#89** — set a Flag's config in one Environment. Unblocked; gates #90, #91 and #93.
2. **#92** — AI health analysis for one Project. Unblocked.
3. **#95** — Stryker.NET mutation baseline for the engine. Unblocked.
4. Then #90, #91 and #93, then #94 (remove the old model and routes) and #96 (docs and rules for
   the new model).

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
- No flag rename endpoint until the Flag Key lands (ADR-0001)
