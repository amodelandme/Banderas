# Domain Docs

How the engineering skills should consume this repo's domain documentation when exploring the codebase.

Banderas keeps its docs in `Docs/` (capital D). Wherever a skill says `docs/adr/`, read and write `Docs/Decisions/adr/` instead. Never create a lowercase `docs/` folder: it collides with `Docs/` on case-insensitive filesystems.

## Before exploring, read these

- **`GLOSSARY.md`** at the repo root.
- **`Docs/Decisions/adr/`**: read ADRs that touch the area you're about to work in.
- **`Docs/architecture.md`**: layer boundaries, design decisions and tradeoffs. Treat its decisions like ADRs.
- **`Docs/Security/adr-input-security-model-v1.1.md`**: the input security model, when touching validation, sanitization or the AI prompt path.
- **The feature's GitHub spec issue** (see `Docs/agents/issue-tracker.md`), for current feature work.
- **`Docs/Decisions/<feature>/`**: the archive of specs and implementation notes from features built before docs moved to GitHub issues. Read it for history on an older feature; never add to it.

If any of these files don't exist, **proceed silently**. Don't flag their absence; don't suggest creating them upfront. The `/domain-modeling` skill (reached via `/grill-with-docs` and `/improve-codebase-architecture`) creates `GLOSSARY.md` and `Docs/Decisions/adr/` lazily when terms or decisions actually get resolved.

## Where new decisions go

- **A hard-to-reverse, cross-cutting decision**: a numbered ADR, `Docs/Decisions/adr/NNNN-slug.md`.
- **A resolved domain term**: `GLOSSARY.md`.
- **Feature-level detail** (specs, tasks, implementation notes): GitHub issues. Never a new `Docs/Decisions/<feature>/` folder.

## File structure

Single-context repo:

```
/
├── GLOSSARY.md
├── Docs/
│   ├── architecture.md
│   ├── Decisions/
│   │   ├── adr/
│   │   │   ├── 0001-….md
│   │   │   └── 0002-….md
│   │   └── <feature>/          ← archive, read-only
│   └── Security/
└── Banderas.*/
```

## Use the glossary's vocabulary

When your output names a domain concept (in an issue title, a refactor proposal, a hypothesis, a test name), use the term as defined in `GLOSSARY.md`. Don't drift to synonyms the glossary explicitly avoids.

If the concept you need isn't in the glossary yet, that's a signal: either you're inventing language the project doesn't use (reconsider) or there's a real gap (note it for `/domain-modeling`).

One standing rule: until Phase 2 adds the immutable **Flag Key** (ADR-0001), `Flag.Name` is both the display label and the programmatic key.

## Flag ADR conflicts

If your output contradicts an existing ADR or a decision in `Docs/architecture.md`, surface it explicitly rather than silently overriding:

> _Contradicts ADR-0007 (event-sourced orders), but worth reopening because…_
