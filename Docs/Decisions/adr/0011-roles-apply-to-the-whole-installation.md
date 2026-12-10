# Roles apply to the whole installation in v1

ADR-0008 reads a person's role (Admin, Editor, Viewer) from a claim in their JWT, which in Entra ID means app roles. An app role is assigned once per installation, so a token can't say "Admin of Project A, Viewer of Project B". We accept that: in v1 a person's role applies in every **Project**. Who holds which role is managed in the identity provider, not in Banderas, so there's no first-Admin bootstrap and no membership data to build. Per-Project roles join organizations and teams after v1.0 (ADR-0002), as a membership table that narrows the token's role.

## Considered Options

- **Per-Project roles stored in Banderas** (a membership table and endpoints to manage it). Rejected for v1: it needs a bootstrap for the first Admin, management endpoints and their audit actions, for an installation that starts with one default Project.
- **One app role per Project in the identity provider** (`Admin.checkout`, `Editor.checkout`…). Rejected: every new Project would need an identity-provider change, which Banderas can't make.

## Consequences

- A role change takes effect when the person's next token is issued, not at once.
- An Editor of one team's Project is an Editor of every Project. Self-hosters who need separation run separate installations until per-Project roles exist.
