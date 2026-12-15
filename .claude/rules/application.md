---
paths:
  - "Banderas.Api/Features/**"
  - "Banderas.Api/Shared/**"
---

# Feature rules (`Banderas.Api/Features`, `Banderas.Api/Shared`)

Layout and reasons: ADR-0010.

## Placement

- A class one feature uses lives in that feature's folder (`Projects`, `Flags`, `RemoteEvaluation`, `HealthAnalysis`, `Audit`, `SdkKeys`), even when it talks to an outside system. When a second feature needs it, move it to `Shared/`. A feature never references another feature, and `Infrastructure/` and `Shared/` never reference a feature; `ArchitectureTests` fails the build otherwise. When shared plumbing needs a feature's piece (an exception handler, an OpenAPI transformer), the feature registers it.
- Each feature registers its own services in one extension method (`AddFlagsFeature()`, `AddHealthAnalysisFeature(config, env)`…), called from `Program.cs`.
- Services and repositories are concrete classes. Add an interface only for two or more implementations (`IAiFlagAnalyzer`, `ITelemetryService`) or a test seam a real implementation can't give (`IPromptSanitizer`).
- One service per feature area: `ProjectService` (Projects and Environments), `FlagService` (flag definitions), `FlagConfigService` (a Flag's config in one Environment), `FlagEvaluationService`, `FlagHealthService`, `AuditService` (reads the audit log), `SdkKeyService` (an Environment's SDK Keys: create under the Project lock so the two-per-kind limit holds, list, revoke). Add a method to the area's service rather than a handler per use case.

## Service boundary

- Public service methods take route keys and request DTOs (or the engine's `EvaluationContext`) and return response DTOs. Entities are loaded, changed and mapped inside the service (`FlagDefinitionMappings`, `FlagMappings`, private `ToResponse` overloads), so a controller never sees one.
- Use the repositories' "find or throw" lookups: `ProjectRepository.GetRequiredAsync` / `GetRequiredEnvironmentAsync` (404) and `FlagDefinitionRepository.GetRequiredAsync` (404) or `GetRequiredForUpdateAsync` (404 only for an unknown Key: it returns an Archived Flag, and the Flag's mutation answers 409). A service that checks the change against the stored Flag before mutating calls `flag.EnsureNotArchived()` first (for configs, `EnvironmentConfigRules.TryConfigure` does), so an Archived Flag is 409 whatever the body.
- Work that decides which configs exist, or checks a config against the menu, runs inside `ProjectRepository.InProjectLockAsync` (see `persistence.md`).

## Evaluation

- `FlagEvaluationService` builds a `Ruleset` holding only the requested Flag's config for the Environment and calls `Evaluator.Evaluate`. The engine checks on/off, Off Variation, rollout and user ID itself; the service adds no evaluation logic of its own. An unknown or archived Key is Reason Error / `FlagNotFound`, which the controller maps to 404.
- New evaluation behaviour comes from rules as data in the Ruleset, evaluated by `Banderas.Evaluation`, so the SDK gets it too. Server-only evaluation logic is out.
- Evaluation inputs are rejected, never cleaned: `EvaluateFlagRequestValidator` returns 400 for a user ID, role or string Attribute that `InputSanitizer.Clean()` would change, and the service passes the context to the engine unchanged, so the server and the SDK hash identical bytes. It also checks each Attribute's name (`Shared/AttributeNameRules`, shared with the config writer), type (string, number that fits `decimal`, boolean) and the `userId` / `roles` reserved names (#159). Log the user ID only through `UserIdFingerprint.Of()`.
- Telemetry goes through `ITelemetryService.TrackFlagEvaluation(projectKey, environmentKey, detail)` (`flag.evaluated.v1`).

## Validation

- Controllers call `IValidator<T>.ValidateAsync()` manually; validators are registered explicitly in the feature's `Add…Feature()`.
- FluentValidation v12 has no `.Transform()`. Validate cleaned values inside `Must()` lambdas, then clean again in the service before persisting (Names, descriptions, tags, new keys).
- Reuse the shared rule sets: `ScopeRequestRules` (Project and Environment key and Name), `FlagMetadataRules` (Name, description, tags; the limits and tag pattern are the Domain's `FlagName`, `FlagDescription` and `FlagTags`), `VariationMenuRules`.
- A config is written only through `Shared/EnvironmentConfigRules.TryConfigure` (HTTP path and seeder alike): it rejects an Archived Flag, parses the rollout once with the engine, adds the 32 KB size limit (UTF-8 bytes) and the rejection of fields the format doesn't define anywhere, then the `rules` count and length limits and the Attribute-name rule (the writer's, never the engine's; errors keyed by path such as `Rollout.rules[2].conditions[0].values`), checks the Off Variation and served Variations against the menu, then calls `FlagDefinition.Configure` with `Rollout.ToJson()`. It returns field errors; `FlagConfigService` throws them as `BanderasValidationException`. `UpdateEnvironmentConfigRequestValidator` checks only that the fields are present and the rollout is a JSON object. The rollout is never sanitized.
- Variation keys that refer to the menu (Off Variation, every `variation` in a rollout serve or Split) match exactly and case-sensitively, uncleaned.

## DTOs

- DTOs are `sealed record`s. Request body DTOs carry `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]`.
- To evolve a positional record DTO, add init-only properties with body-level defaults. Don't add positional parameters. Collection defaults like `[]` and existing call sites keep working.

## Audit log

- Every management change writes exactly one audit entry (#125): build it with `Shared/AuditTrail` from the `Caller`, take any "before" snapshot before mutating, and `AuditRepository.Add` it only after the domain mutation succeeded, so a 400/409 leaves none. The repository that saves the change saves the entry in the same `SaveChangesAsync`. Non-HTTP writers (seeding) act as `Caller.System`.
