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
  and validated by the engine.
- #87 — Projects and Environments on `/api/v1`. The default Project and its three Environments
  are seeded through EF Core's `UseSeeding`, wherever migrations run.
- #88 — flag definitions with eager environment configs on `/api/v1/projects/{project}/flags`
  (create, list, get, archive). Creating a Flag or an Environment gives every pair an off config
  serving the first Variation.
- #89 — get and set a Flag's config in one Environment on
  `/api/v1/projects/{project}/flags/{key}/environments/{environment}`. Rollouts are validated
  with the engine and never sanitized.
- #91 — evaluation on `POST /api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate`.
  `IFlagEvaluationService` builds a Ruleset from the stored configs and calls the engine; the
  response is the Evaluation Detail. An unknown or archived Key is a 404 with
  `errorCode: FlagNotFound`. User IDs and roles that cleaning would change are rejected (400),
  not cleaned.
- #90 — update a flag definition on `PUT /api/v1/projects/{project}/flags/{key}`: Name (rename keeps
  the Key and salt, so no Bucket moves), description, tags and Variations. Removing a Variation a
  config uses is a 409 that lists each use in `variationsInUse`. Changing the kind while any config
  is on is a 409.
- #93 — `DatabaseSeeder` also seeds the four demo Flags as flag definitions in the `default`
  Project, with configs in `development` and `staging` that cover `everyone`, `percentage`,
  `roles` and an off config. `SEED_RESET=true` restores them (provenance: `IsSeeded` on
  `flag_definitions`). The old-model seed rows stay until #94.
- #92 — AI health analysis for one Project on `POST /api/v1/projects/{project}/health-analysis`.
  `IFlagHealthService` sends each non-archived Flag's definition and its config in every
  Environment to `IAiFlagAnalyzer.AnalyzeProjectAsync`, every operator-written field through
  `IPromptSanitizer` first (rollout JSON included, never `InputSanitizer`). Assessments name the
  Flag by Key. A Project with no Flags gets no assessments, without calling the AI.
- #95 — Stryker.NET mutation testing for `Banderas.Evaluation` (see the baseline below). On demand
  only: the `Mutation Testing` workflow (`workflow_dispatch`) or `dotnet stryker` in `Banderas.Tests/`.

The old `/api/flags`, `/api/flags/health` and `/api/evaluate` routes, the old
`IAiFlagAnalyzer.AnalyzeAsync` and the `Flag` model still serve traffic until #94 removes them
(expand–contract).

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

Ordered by the sub-issues' "blocked by" links. Check them on GitHub before starting.

1. **#94** — remove the old model and routes (now unblocked), then **#96** (docs and rules for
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
- No rename on the old `/api/flags` routes: there `Flag.Name` is still the key. Rename only through
  `/api/v1` (#90)
