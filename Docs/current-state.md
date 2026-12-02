# Current State — Banderas

> Update this file in any PR that changes the phase, next tasks, known issues or guardrails.
> What shipped: `git log` and merged PRs. Test results: CI. Feature history: GitHub issues
> and `Docs/Decisions/` (archive and ADRs). Rules: `CLAUDE.md` and `.claude/rules/`. Plan:
> `Docs/roadmap.md`.

---

## Status

**Phase 2 — Testing & Reliability** (in progress). Phases 0, 1 and 1.5 are complete.

---

## Next tasks

1. Continue the `Flag` DDD backlog (`Docs/Decisions/flag-ddd-analysis-backlog.md`). Two
   options:
   - the `Flag` → `FlagDefinition` / `FlagEnvironmentConfig` aggregate split; or
   - the Phase 5 targeting-rules spec, whose output model is now locked by `Variation`.
2. Handle invalid strategy configurations gracefully (defense in depth beyond value-object
   validation).
3. Test edge cases in environment-specific behavior.
4. Set a mutation-testing baseline.

---

## Open known issues

### KI-007 — devcontainer network requires `Host=postgres`

- The connection string must use the Docker Compose service name, not `localhost`. This is
  correct for the devcontainer. Don't change it.
- **Long-term fix:** a full docker-compose devcontainer (Phase 8).

---

## Guardrails — not now

- No authentication or authorization (Phase 3)
- No caching layer (Phase 6)
- No advanced rollout strategies (Phase 5) until a targeting spec is approved
- No UI work
- No separate flag `Key` field (Phase 7 SDK design)
