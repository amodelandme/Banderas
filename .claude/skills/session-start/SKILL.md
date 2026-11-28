---
name: session-start
description: >
  Orient at the start of a work session: read the live project status and git state, then
  summarize where things stand and what's next. Use when the user says "session start",
  "let's get started", "what are we working on", "orient yourself", or starts a session
  without a specific task.
---

# Session Start

`CLAUDE.md` is already loaded and holds the rules. This skill adds the live status.

## Step 1 — Gather

1. Read `Docs/current-state.md`.
2. Run `git branch --show-current`, `git status --short` and `git log --oneline -5`.

If you need the phase plan or design rationale, read `Docs/roadmap.md` or
`Docs/architecture.md`. Don't read them by default.

## Step 2 — Summarize

Output exactly these four sections, kept short:

### Where we are
One or two sentences: the phase, what shipped last, and health (green, has blockers, or
needs attention). Include the current branch, and mention uncommitted changes if there are
any.

### Next task
The first item under "Next tasks" in `current-state.md`, naming the files or behavior
involved. If the branch is clearly mid-feature, say so and suggest continuing it.

### Open known issues
One line per KI: its ID and the issue. Write "None." if there are none.

### Guardrails
The "Guardrails — not now" list from `current-state.md`, word for word.

## Step 3 — Hand off

End with: "Does this match what you want to work on, or should we do something else?"

Don't write code or a spec until the user confirms or redirects.
