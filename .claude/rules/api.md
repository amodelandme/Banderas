---
paths:
  - "Banderas.Api/**"
---

# API rules (`Banderas.Api`)

## Controllers

- Controllers are thin: validate, call the application service, return. No business logic and no domain types. The old `/api/flags` routes call `IBanderasService`; `/api/v1` routes call the Phase 2 services (`IFlagManagementService`).
- Mutating actions inject `IValidator<T>` and call `ValidateAsync()` manually at the top. An invalid request returns `400 ValidationProblemDetails` before any service code runs.
- In a controller with several validators, use action-scoped field names (`_createValidator`, `_healthValidator`), never a bare `_validator`.
- Don't add `EnvironmentType.None` checks to controllers. The service owns that guard.
- `{name}`, `{project}`, `{environment}` and Flag `{key}` route parameters go through `RouteParameterGuard`.

## Errors

- `GlobalExceptionMiddleware` maps exceptions to RFC 9457 ProblemDetails:
  - `BanderasException` subtypes → 400 / 404 / 409;
  - `AiAnalysisUnavailableException` → 503;
  - anything else → 500 with no internal details.
- ProblemDetails responses use `application/problem+json`, not `application/json`.

## Composition root and Azure

- Secrets come from Key Vault at runtime through `DefaultAzureCredential`. `Azure__KeyVaultUri=""` skips it locally.
- `AddInfrastructure()` takes `IHostEnvironment` so the `Testing` environment can skip Semantic Kernel and Azure credentials.
- Dev resources: resource group `rg-banderas-dev`, Key Vault `kv-banderas-dev`, App Insights `appi-banderas-dev`, Azure OpenAI `aoai-banderas-dev` (deployment `gpt-5-mini`).
