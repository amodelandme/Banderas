# Services receive the caller; the production rule is checked in the service

Two Phase 3 rules need to know who is making a request after the data is loaded. Only an Admin may change a Flag's config in an **Environment** marked as production, and the JWT doesn't say which Environments are production: the service loads the Environment inside the Project lock, so the controller never sees it. The audit log records who made each change, in the same transaction as the change, which also happens in the service. So controllers build a `Caller` (user ID, display name, role) from the JWT and pass it to every mutating service method. The service checks the production rule after loading the Environment and throws `ForbiddenException`, which `BanderasExceptionHandler` (`Infrastructure/Http`) maps to 403. Rules that need only the role stay as named authorization policies on the controllers.

## Considered Options

- **Resource-based authorization with `IAuthorizationService` in the service.** The idiomatic ASP.NET Core route, rejected because the service would depend on `ClaimsPrincipal` and the HTTP pipeline, and the audit log would still need the caller passed in.
- **The controller loads the Environment, authorizes, then calls the service.** Rejected: two reads of the same row, and the check is easy to forget on the next endpoint.

## Consequences

- Authorization lives in two places: role-only rules in named policies, data-dependent rules in services. A new data-dependent rule goes in the service.
- Service tests pass a `Caller` directly, with no HTTP context.
- Non-HTTP callers (seeding, future jobs) need a `Caller` of their own, such as a system caller, to write audit entries.
