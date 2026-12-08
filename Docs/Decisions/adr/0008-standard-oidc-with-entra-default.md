# Management auth accepts any OIDC provider, with Entra ID as the default

Banderas is Azure-native, so `Microsoft.Identity.Web` was the obvious choice for people's JWTs. But that library centres on Entra ID, and a self-hoster without an Entra tenant could not log in at all. We use ASP.NET Core's standard JWT bearer handler, configured by an issuer URL and an audience, so any OIDC provider works: Entra ID, Auth0, Okta, Keycloak and others. Entra ID is the documented default, with its app roles (Admin, Editor, Viewer) read from a configurable token claim.

## Considered Options

- **`Microsoft.Identity.Web`, Entra only.** Rejected: it contradicts the self-hostable, open-core positioning, for slightly less setup.
