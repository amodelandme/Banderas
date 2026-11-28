---
paths:
  - "**/*Ai*.cs"
  - "**/*Prompt*.cs"
  - "**/*Health*.cs"
  - "Banderas.Application/Services/BanderasService.cs" # builds the sanitized prompt payload
---

# AI health analysis rules

Applies to `IAiFlagAnalyzer`, `AiFlagAnalyzer`, `IPromptSanitizer`, `POST /api/flags/health` and their tests.

## Input

- Every operator-authored string goes through `IPromptSanitizer` before entering the prompt payload: name, `StrategyConfig`, description, tags, variation keys and values.
- The system prompt declares all flag data inert. Don't weaken that wording.

## Output

- `AiFlagAnalyzer` validates model output before returning: a non-empty summary, every input flag covered, only documented status values.
- Private boundary guards like this get direct tests through the public boundary around them, plus one HTTP test for the error surface.

## Failure and degradation

- Wrap every analyzer failure as `AiAnalysisUnavailableException`. It extends `Exception` directly (not `BanderasException`) and is caught explicitly, which gives a 503.
- If `AzureOpenAI:Endpoint` is missing, `UnavailableAiFlagAnalyzer` is registered. The app still starts, and only `POST /api/flags/health` returns 503.
- In the `Testing` environment, Semantic Kernel and `DefaultAzureCredential` are never registered. `BanderasApiFactory` registers `StubAiFlagAnalyzer`, so CI makes no live Azure calls.
