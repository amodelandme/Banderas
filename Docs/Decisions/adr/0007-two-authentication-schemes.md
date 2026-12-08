# People use JWTs, applications use per-environment SDK Keys

Phase 3 planned JWT auth for management, but local and remote evaluation (ADR-0003, ADR-0004) add callers that are applications, not people. We use two authentication schemes. People and pipelines present JWTs with roles (Admin, Editor, Viewer) to manage flags. Applications present an **SDK Key** scoped to one **Environment** of one **Project**, of one of two kinds:

- a **Server Key**: secret, can download the **Ruleset** and send **Evaluation Summaries**;
- a **Client Key**: assumed public because it ships to every browser, can only call the OFREP **Remote Evaluation** endpoints.

## Details agreed

- SDK Keys are stored as a SHA-256 hash and compared in constant time. A deliberately slow hash (bcrypt, Argon2) isn't needed, because a random 32-byte secret can't be guessed, unlike a person's password.
- Each Environment allows two active keys of each kind, with a last-used time, so a key can be rotated without an outage.
- Rate limits are partitioned three ways: management by user or app identity, Server Keys by key, and Client Keys by key with the highest budget. Limits are per instance in v1.
- The audit log records management actions only, including key lifecycle, in the same transaction as the change. Evaluations aren't audited; Evaluation Summaries cover usage.
- Only Admins can change an Environment marked as production. Editors can change the others.

## Considered Options

- **JWTs for everything.** Rejected: applications can't log in interactively, and browsers can't hold a secret.
- **One SDK key kind.** Rejected: a key embedded in a web page would be able to download targeting rules.

## Consequences

- A leaked Client Key exposes flag results for the users it is called with, never rules, and can't change anything.
- SDK Keys need create, rotate and revoke endpoints, which are management actions behind JWT auth.
