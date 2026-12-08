# Server SDKs evaluate locally; browsers and mobile use remote bulk evaluation

The Phase 7 plan was an SDK that called the server for each flag check. We chose **Local Evaluation** for server-side SDKs instead: the SDK downloads its Environment's **Ruleset**, polls for changes with ETags, keeps the last good copy if Banderas is unreachable, and evaluates in process. Clients that must not see the rules (browsers, mobile apps) use **Remote Evaluation** through a bulk endpoint that returns every flag's result for one user. This is the pattern used by established flag services: microsecond checks, no per-check network dependency, and rules never shipped to untrusted devices.

## Considered Options

- **Remote evaluation only.** Rejected: a network round trip per check, and every check fails when Banderas is down.
- **Local evaluation only.** Rejected: browser and mobile apps would expose targeting rules, such as lists of user IDs.
- **Streaming updates (SSE) in v1.0.** Deferred. Polling is simpler, and streaming can be added later without breaking anything, because each Ruleset carries an increasing version and the SDK keeps its update mechanism behind an internal data-source interface.

## Consequences

- Evaluation logic must run both on the server and inside the SDK, so it has to be reusable without EF Core or ASP.NET.
- The server no longer sees local evaluations. SDKs send **Evaluation Summaries** so staleness detection and AI health analysis keep their data.
- Rule changes reach apps within one polling interval, not instantly.
