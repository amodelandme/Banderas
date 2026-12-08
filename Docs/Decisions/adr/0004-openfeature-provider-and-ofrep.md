# The SDK is an OpenFeature provider, and remote evaluation speaks OFREP

The Phase 7 plan was a bespoke `IBanderasClient`. Instead, the .NET SDK is a provider for OpenFeature, the CNCF vendor-neutral flag API, so apps code against a standard and can adopt or leave Banderas without rewriting flag checks. Banderas-specific helpers (such as `[RequireFlag]`) sit on top of it. **Remote Evaluation** endpoints implement OFREP (`POST /ofrep/v1/evaluate/flags/{key}` and the bulk `POST /ofrep/v1/evaluate/flags`), so any OFREP client in any language works without a client from us.

## Considered Options

- **Bespoke SDK and endpoints.** Rejected: it locks users in, which is a barrier for a new product, and means designing an SDK API from scratch.

## Consequences

- OFREP was at 0.4.0 with no stability label when this was decided (December 2026). The OFREP endpoints are a thin adapter over Banderas's own evaluation result, so a spec change touches only the adapter, never the engine or the SDK.
- The server SDK uses the Ruleset endpoint, not OFREP. A .NET OFREP provider, if one exists, isn't required.
- Recheck the OFREP spec version and the ecosystem when Phase 4 is specified.
