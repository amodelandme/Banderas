---
paths:
  - "Banderas.Api/Features/**/*Controller.cs"
  - "Banderas.Api/Infrastructure/Http/**"
  - "Banderas.Api/Program.cs"
---

# HTTP rules (controllers, `Banderas.Api/Infrastructure/Http`, `Program.cs`)

Every route is under `/api/v1/projects`, except `GET /api/v1/audit` (Admin): the audit log spans Projects, so the Project is a filter there, not a path segment (#125). The route table is the OpenAPI document (`/openapi/v1.json`, Scalar at `/scalar/v1` in Development).

## Controllers

- Controllers are thin: guard route values, validate, call the feature's service, return its DTO. Business logic lives in the service; a controller never returns a `Banderas.Domain` type (`ArchitectureTests`, `EndpointReturnTypeTests`).
- Mutating actions inject `IValidator<T>` and call `ValidateAsync()` manually at the top. An invalid request returns `ProblemResponses.ValidationResult(HttpContext, validation.ToDictionary())` before any service code runs, never `ValidationProblem(...)`: MVC's helper drops `type`, `detail` and `instance` (KI-013). One exception: a config update's validator checks only shape, and `EnvironmentConfigRules.TryConfigure` applies the rollout and menu rules inside the service (still a 400 with field errors), so the rollout is parsed once (#118).
- In a controller with several validators, use action-scoped field names (`_createValidator`, `_configValidator`); a bare `_validator` is fine only in a controller with one.
- `{project}`, `{environment}` and Flag `{key}` route values go through `RouteParameterGuard` (`ValidateProjectKey`, `ValidateEnvironmentKey`, `ValidateFlagKey`) at the top of the action.
- The evaluate controller carries `[Authorize(Policy = AuthPolicies.SdkKey)]` and `[EnableCors(CorsPolicies.AnyOrigin)]`, the only CORS in the API (`app.UseCors()` runs before authentication, so a preflight needs no key). Its 403 for a key of another Environment comes from `SdkKeyScopeRequirement`, whose failure reason becomes the `detail`.
- The evaluate action returns 200 with the Evaluation Detail for every engine result, Reason Error included. Error code `FlagNotFound` alone becomes a 404 ProblemDetails with an `errorCode` extension, built by `ProblemResponses`.

## Errors

- `app.UseExceptionHandler(ExceptionHandling.CreateOptions())`, first in `Program.cs`, maps exceptions to RFC 9457 ProblemDetails. It asks the registered `IExceptionHandler`s in registration order:
  - `ValidationExceptionHandler` and `BanderasExceptionHandler`, registered by `AddHttp()` in that order: `BanderasException` subtypes → their `StatusCode` (400 / 403 / 404 / 409), with their `ProblemExtensions` (such as `variationsInUse`) copied into the body;
  - then the handlers features register with `AddExceptionHandler<T>()` in their `Add…Feature()` (Health Analysis's maps `AiAnalysisUnavailableException` → 503). A feature's exception gets a handler in that feature, never a case in `Infrastructure/Http`;
  - anything no handler takes → the fallback in `ExceptionHandling`: one Error log, then 500 with no internal details. Keep it the options' `ExceptionHandler`, not an `IExceptionHandler`: `AddHttp()` runs before the features, so a catch-all handler there would run first.
- A handler that returns `true` writes the whole response and its own log, if any. `SuppressDiagnosticsCallback` keeps the middleware from logging the exception a second time.
- ProblemDetails responses use `application/problem+json`, not `application/json`. Build and write them with `ProblemResponses`, not `IProblemDetailsService` (it adds members such as `traceId`), so the exception handlers and a controller that answers an error itself share one shape.
- Authorization's own 401 and 403 (no token, a bad token, a token without a Banderas role or user ID) are written by `ProblemAuthorizationResultHandler` (`Infrastructure/Auth`), after the default handler has let JwtBearer set the status and `WWW-Authenticate` header. Shape: `type` `about:blank`, `title` `Unauthorized` / `Forbidden`, `status`, a generic `detail` that never says why a token failed (RFC 6750 puts that in the header), `instance`. A `ForbiddenException` 403 from a service must match it: same members, title and type.
- A `BanderasValidationException` built with field errors (checks that need stored data, such as a config's Variation keys against the Flag's menu) is written as a `ValidationProblemDetails`, the same shape as a validator's 400. Every validation 400 (validator, this exception, the JSON parser's automatic 400 through `InvalidModelStateResponseFactory`) is built by `ProblemResponses.Validation`: `type` (RFC 9110 400), `title`, `status`, `detail` ("One or more validation errors occurred."), `instance`, `errors`, and no `traceId`. Key the errors by the request property name (`OffVariation`, `Rollout`), as FluentValidation does.
- Errors the framework raises before an action runs get the same shape (KI-011): MVC's own client errors (the 415 for a body that isn't JSON) through `ProblemClientErrorFactory`, which replaces `IClientErrorFactory` in `AddHttp()`; an error response with no body yet (routing's 404 for an unknown path, 405 for a method the route doesn't accept, with its `Allow` header) through `UseProblemStatusCodePages()`, right after `UseExceptionHandler` in `Program.cs`. Both use `ProblemResponses.ForFrameworkError`, which gives each status a detail that says what to change. A response that already has a body is never rewritten. The API never answers 406 (`ReturnHttpNotAcceptable` is off): it answers in JSON whatever `Accept` asks for.
- Request bodies the JSON parser rejects give a 400 with a generic message under the field's path (`$.salt`). `AllowInputFormatterExceptionMessages` is off because the parser's messages name internal .NET types. Don't turn it back on.

## Request DTOs

- Every request body DTO carries `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]`: an unknown field is a 400, not silently dropped. Query-string DTOs (`AuditQueryRequest`) are bound by MVC, not System.Text.Json, so the attribute doesn't apply there. This is how server-owned fields like the salt, and a `defaultValue` on evaluate, are refused without appearing in the request schema.

## Composition root and Azure

- Secrets come from Key Vault at runtime through `DefaultAzureCredential`. `Azure__KeyVaultUri=""` skips it locally.
- `Program.cs` composes: Key Vault, `AddHttp()`, `AddJwtAuthentication(env)` (people's JWTs, the fallback and role policies, the `Caller` binder), `AddSdkKeyAuthentication()` (the `SdkKey` scheme and policy for evaluate), Application Insights, `AddPersistence(config)` and one `Add…Feature()` per feature, then maps the controllers and `MapHealthProbes()`; in Development it also migrates and runs `DatabaseSeeder`. Registration belongs in those extension methods, not inline. `AddRemoteEvaluationFeature` and `AddHealthAnalysisFeature` take `IHostEnvironment` so the `Testing` environment gets `NullTelemetryService` and no Semantic Kernel or Azure credentials.
- Rate limits (#127): `AddHttp()` registers one global partitioned token-bucket limiter (`Infrastructure/Http/RateLimits`, budgets in `RateLimits:*`) and Forwarded Headers from `ForwardedHeaders:KnownProxies` / `KnownNetworks`. Pipeline order matters: `UseForwardedHeaders` (after the exception handler) → `UseCors` → `UseAuthentication` → `UseRouteAuthentication` (runs the route's own scheme, evaluate's SdkKey, so the limiter sees the key) → `UseRateLimiter` → `UseAuthorization`. A person's requests draw from Management unless the controller carries `[PersonRateLimit(...)]` (Health Analysis). An endpoint that must never be limited calls `.DisableRateLimiting()` (only the health probes).
- Shared OpenAPI transformers live in `Infrastructure/Http/OpenApi` (`EnumSchemaTransformer`: enums as strings, `Nullable<T>` unwrapped; `BearerSecurityTransformer`: the `SdkKey` scheme on the operation that names `AuthPolicies.SdkKey` (evaluate) and the `Bearer` JWT scheme on every other operation without `IAllowAnonymous` metadata, which Scalar's auth panel opens on; `ErrorResponsesTransformer`: 401 on every operation without `IAllowAnonymous`, 403 on every operation with a named policy, 429 with `Retry-After` on every operation without `DisableRateLimiting`, all as ProblemDetails, so a new endpoint can't forget them, #145). A transformer that names a feature's DTOs lives in that feature and is registered by its `Add…Feature()` (`RolloutSchemaTransformer` in `Features/Flags`: the `Rollout` `oneOf` schema).
- Dev resources: resource group `rg-banderas-dev`, Key Vault `kv-banderas-dev`, App Insights `appi-banderas-dev`, Azure OpenAI `aoai-banderas-dev` (deployment `gpt-5-mini`).
