# One dependency-free evaluation engine, returning an Evaluation Detail

Local Evaluation (ADR-0003) means the same logic must run on the server and inside customers' apps. But strategies took the EF Core `Flag` entity and returned only a bool, which also ignored the stored **Variations**. In Phase 2 we extract `Banderas.Evaluation`, a package with no EF Core, ASP.NET or Azure dependencies. It evaluates a **Ruleset** and returns an **Evaluation Detail** (variation key, value, **Reason**, error code), matching OpenFeature's resolution shape (ADR-0004). The server and the SDK both use it.

## Considered Options

- **Keep evaluation in `Banderas.Application` and reimplement it in the SDK.** Rejected: two implementations of rollout logic will drift, and users would be bucketed differently on server and SDK.
- **Keep the bool result.** Rejected: Variations would stay unused, and "off" could not be told apart from "broken".

## Consequences

- "Fail closed" becomes precise. A flag turned off serves its **Off Variation** with Reason Disabled. A missing or invalid config gives Reason Error, and the caller's **Default Value** is served.
- The engine checks the on/off state itself. It is no longer a precondition left to callers, since the SDK is a second caller.
- `/api/evaluate` changes shape within the Phase 2 API break.
- Strategies are rewritten against the engine's own input types, so the `FeatureEvaluationContext` exception to the DTO boundary rule can be retired.
- Server-only extension points for evaluation, such as dynamic registration of custom strategies through DI, are ruled out: they couldn't run in the SDK. New evaluation behaviour comes from rules as data in the **Ruleset**.
