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

---

## Next tasks

1. Migrate FluentAssertions to Shouldly, in its own PR, before any model work (#78).
2. Cleanup PR: telemetry strategy label for disabled evaluations (`BanderasService.cs`),
   `[GeneratedRegex]` in `Variation.cs` and `CreateFlagRequestValidator.cs`, README phase
   and contract-test lines, keep one solution file.
3. Write the Phase 2 spec issue and split it into sub-issues: Projects and Environments,
   definition/config split with the Flag Key, `Banderas.Evaluation` with frozen bucketing,
   service split, `/api/v1` routes.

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
