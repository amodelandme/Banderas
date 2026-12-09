---
paths:
  - "Banderas.Application/**"
---

# Application rules (`Banderas.Application`)

## Service boundary

- `IBanderasService` speaks only in DTOs. `Flag` is constructed, mutated and mapped inside `BanderasService` and never leaves it.
- Only the services map entities to response DTOs (`BanderasService` through `FlagMappings.ToResponse()`, `FlagManagementService` through its private `ToResponse` overloads). Controllers never see an entity.
- `EnvironmentRules.RequireValid()` is the canonical `EnvironmentType.None` guard. Every service method that takes an `EnvironmentType` calls it.
- Sanitize again in the service before evaluating or persisting, even though validators already checked the cleaned value. Rebuild `FeatureEvaluationContext` from sanitized values so hashing and role lookups stay consistent.
- Check `Flag.IsEnabled` before calling `FeatureEvaluator`. The evaluator doesn't check it (KI-002).

## Strategies

A new strategy needs exactly three things:

1. an `IRolloutStrategy` implementation;
2. an `IStrategyConfigValidator` implementation;
3. DI registration for both in `AddApplication()`.

Nothing in `FeatureEvaluator`, `Flag`, `StrategyConfigFactory` or the EF converter changes. Strategies are stateless and fail closed: null, malformed or out-of-range config returns `false`.

## Validation

- FluentValidation v12 has no `.Transform()`. Validate cleaned values inside `Must()` lambdas.
- Don't use the `FluentValidation.AspNetCore` auto-validation package (deprecated).
- Shared rule sets: `StrategyConfigRules` (delegates to `StrategyConfigFactory`) and `VariationMenuRules`. Reuse them rather than duplicating checks.
- `StrategyConfig` is validated for length and structure only, never sanitized.
- A Phase 2 rollout is validated with the engine (`Banderas.Evaluation.Rollout.Parse`), never with rules of its own: `RolloutRules` adds only the write-time rejection of fields the type doesn't define. The menu check needs the stored Flag, so the service runs `Rollout.Parse(json, menuKeys)` and throws `BanderasValidationException` with field errors. The rollout is stored in the engine's canonical form (`Rollout.ToJson()`) and never sanitized.
- Variation keys (Off Variation, rollout `variation`/`otherwise`) match the menu exactly and case-sensitively. They aren't cleaned.

## DTOs

- DTOs are `sealed record`s.
- To evolve a positional record DTO, add init-only properties with body-level defaults. Don't add positional parameters. Collection defaults like `[]` and existing call sites keep working.
