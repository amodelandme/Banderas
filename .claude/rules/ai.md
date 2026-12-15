---
paths:
  - "Banderas.Api/Features/HealthAnalysis/**"
  - "Banderas.Tests/Features/HealthAnalysis/**"
  - "Banderas.Tests.Integration/Features/HealthAnalysis/**"
---

# AI Health Analysis rules

Applies to `POST /api/v1/projects/{project}/health-analysis`: `FlagHealthService`, `FlagHealthInputBuilder`, `IAiFlagAnalyzer`, `AiFlagAnalyzer`, `IPromptSanitizer` and their tests. The analysis is read-only: AI proposes, a person approves (ADR-0009).

## Input

- `FlagHealthService` loads the Project's non-archived Flags; `FlagHealthInputBuilder` (pure, no database) turns each into its definition plus its config in every Environment.
- Every operator-written string goes through `IPromptSanitizer` before entering the payload: Flag Key, Name, description, tags, Variation keys and values, Environment keys and Off Variations. JSON Variation values are sanitized one string value and property name at a time, so they stay valid JSON; numbers, booleans and null pass through.
- **Rollout values never reach the model** (#161, threat model). A rollout is sent only as its `RolloutSummary`, built from the parsed `RulesRollout`: Rule order, each Condition's Attribute (prompt-sanitized), operator and value **count**, each serve's Variation or Split weights (keys prompt-sanitized), the Fallthrough, and `IsValid`. An invalid rollout sends `IsValid: false` and nothing of its document or parse errors. Never add a Condition value, or anything derived from one, to the summary. When the summary changes shape, update the system prompt that explains it (`ProjectSystemPrompt_ExplainsEveryFieldOfTheRolloutSummary` checks the names).
- The system prompt declares all flag data inert. Don't weaken that wording.
- A Project with no Flags returns 200 with no assessments, without calling the AI.

## Output

- `AiFlagAnalyzer` validates model output before returning: a non-empty summary, every input Flag covered, only documented status values.
- Assessments identify the Flag by Flag Key. The model sees the sanitized Key, so the service maps assessments back to the stored Key.
- Private boundary guards like this get direct tests through the public boundary around them, plus one HTTP test for the error surface.

## Failure and degradation

- Wrap every analyzer failure as `AiAnalysisUnavailableException`. It extends `Exception` directly (not `BanderasException`) and `AiAnalysisUnavailableExceptionHandler`, which `AddHealthAnalysisFeature` registers, maps it to 503.
- If `AzureOpenAI:Endpoint` is missing, `UnavailableAiFlagAnalyzer` is registered. The app still starts, and only the health-analysis endpoint returns 503.
- In the `Testing` environment, `AddHealthAnalysisFeature` registers no Semantic Kernel, no `DefaultAzureCredential` and no analyzer. `BanderasApiFactory` registers `StubAiFlagAnalyzer`, so CI makes no live Azure calls.
