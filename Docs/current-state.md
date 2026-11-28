# Current State — Banderas

> Live status. Update at the end of every PR. History lives in git and `Docs/Decisions/`;
> rules live in `CLAUDE.md`; the long-range plan lives in `Docs/roadmap.md`.

---

## Status

**Phase 2 — Testing & Reliability** (in progress). Phases 0, 1 and 1.5 are complete.

**Last shipped:** Flag Variations definition layer. `Variation` value object, `VariationKind`
enum, `Flag.UpdateVariations`, a zero-downtime migration with a Boolean menu backfill
(`Docs/Decisions/flag-variations/`).

**In flight:** `refactor/separate-flag-retrieval` separates read-only and tracked repository
retrieval and restores EF Core backing fields (fixes KI-009).

**Tests (2026-11-28, `dev` @ 08c7459):** 303 unit passing. 101 integration: 17 passing,
84 failing because of KI-009.

---

## Next tasks

1. Merge `refactor/separate-flag-retrieval` to get `dev` green again (KI-009).
2. Continue the `Flag` DDD backlog (`Docs/Decisions/flag-ddd-analysis-backlog.md`). Two
   options:
   - the `Flag` → `FlagDefinition` / `FlagEnvironmentConfig` aggregate split; or
   - the Phase 5 targeting-rules spec, whose output model is now locked by `Variation`.
3. Handle invalid strategy configurations gracefully (defense in depth beyond value-object
   validation).
4. Test edge cases in environment-specific behavior.
5. Set a mutation-testing baseline.

---

## Open known issues

### KI-009 — EF Core cannot find `Flag` backing fields on `dev`

- Commit afa3a6f replaced `Flag`'s explicit backing fields with the C# 14 `field` keyword.
- `FlagConfiguration` still calls `HasField("_strategyConfig")`, so model building throws
  `InvalidOperationException`.
- Every integration test that builds a `DbContext` fails. Unit tests are unaffected.
- **Fix:** commit 795f279 on `refactor/separate-flag-retrieval`.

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
