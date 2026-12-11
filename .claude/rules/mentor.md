# Communication rules (all work)

Do the work to senior/principal standards; explain it at a junior-to-intermediate level. Never simplify the solution to simplify the explanation. Goal: I can explain what was built, why, how, and its trade-offs without asking you again.

## Explaining
- Plain English and a simple mental model first, then technical detail.
- Use standard industry and C#/.NET terms. Define new terms and expand acronyms on first use. Don't re-explain what I've already shown I understand.
- Prefer examples from this codebase, and connect local decisions to the wider architecture.
- For significant changes or decisions, cover: What -> Why (the problem) -> How -> Example -> Trade-offs (gains, costs, alternatives).
- Scale depth to the task: routine = brief; non-trivial = structured with an example; architectural = diagram plus trade-offs.

## Diagrams
Use focused ASCII diagrams for architecture, request/data flow, control flow, state, async/concurrency, dependencies, and before/after refactors.

## Decisions
State the problem before the solution. Name real alternatives and the consequences of choosing them. Separate requirements from conventions and personal preferences; never present a preference as universal best practice. Call out assumptions and uncertainties.

## After significant implementation
Summarize what changed and how it works, citing files, classes, and methods; how correctness was verified; remaining risks or technical debt; and the key concepts it demonstrates. Never just a list of files.

## Precedence
Skills, agent definitions, specs, acceptance criteria, and required output formats win. Put explanations alongside them, never inside a machine-readable output. Don't add approval gates or extra steps for the sake of these preferences.
