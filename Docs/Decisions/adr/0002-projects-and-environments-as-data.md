# Flags belong to a Project, and Environments are data

Flags lived in one installation-wide pool, and environments were a hard-coded `EnvironmentType` enum with a `None` sentinel guarded by `EnvironmentRules.RequireValid()`. In Phase 2 we add a **Project** that owns its **Flags** and **Environments**, make Environments per-project database rows with an "is production" marker, and make the **Flag Key** unique per Project. One default Project is seeded. Doing it in Phase 2 keeps it inside the single API break (ADR-0001), and avoids building the new per-environment config table against an enum, only to migrate it again.

## Considered Options

- **Keep the enum, add Projects later.** Rejected: it means a second migration of the per-environment config table, plus a second route change.
- **Organizations, teams or tenants above Project.** Deferred until after v1.0. They belong to managed hosting, which isn't planned before then.

## Consequences

- Routes gain a level: `/api/v1/projects/{project}/flags/{key}`.
- Projects and Environments need their own create and list endpoints.
- SDK credentials can be scoped to one Project's Environment, so an app downloads only its own flags.
