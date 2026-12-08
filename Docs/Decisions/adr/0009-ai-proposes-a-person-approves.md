# AI proposes, a person approves

The roadmap planned agentic AI that would disable or archive flags in production by itself, with guardrails. We cut it. AI in Banderas may analyse, rank, explain and draft changes (config changes, cleanup pull requests, rules), but it never holds write access. Every change is made by a person, under their own identity, through the normal role-checked API, so every audit entry names someone accountable who had the right role.

## Considered Options

- **Agentic auto-disable with guardrails.** Rejected for v1.0: a misjudged "stale" flag changes production for real users with no human involved, and "the AI can change production" is a hard sell to buyers. It can be reconsidered after v1.0, only as an explicit opt-in.
- **An approve button that lets the AI apply its own proposal.** Rejected: the AI would then need write credentials, and the audit trail would blur.
