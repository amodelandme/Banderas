# Banderas

Banderas is a feature flag service: teams define flags, and applications ask whether a feature is on for a given user.

## Language

### Scope

**Project**:
The container for one application's **Flags** and **Environments**. Every installation starts with one default Project.
_Avoid_: App, workspace, tenant, organization

**Environment**:
A deployment target within a **Project**, such as Development, Staging or Production-EU, where each **Flag** has its own settings. An Environment may be marked as production.
_Avoid_: Stage, tier

### Flags

**Flag**:
A named switch that decides whether, and for whom, a feature is turned on.
_Avoid_: Toggle, feature toggle, switch

**Flag Key**:
The permanent identifier of a **Flag**, fixed when the flag is created and unique within its **Project**, and never reused, even after the flag is archived. Code looks flags up by it, and **Splits** use it to decide which users get which **Variation**.
_Avoid_: Flag ID (that is the database identity), slug

**Flag Name**:
The display label of a **Flag**, which can be changed at any time without changing who sees the feature.
_Avoid_: Title, label

**Variation**:
One of the possible results a **Flag** can give, identified by a key and carrying a value (boolean, number, string or JSON).
_Avoid_: Option, variant, treatment

**Archived Flag**:
A **Flag** retired permanently, in every **Environment**. It can't be changed or restored, and its **Flag Key** stays taken.
_Avoid_: Deleted flag, disabled flag (a flag turned off in one Environment is not archived)

**Stale Flag**:
A **Flag** that has stopped doing useful work, for example no longer evaluated, or serving one **Variation** to everyone, but whose code paths remain.
_Avoid_: Dead flag, zombie flag, unused flag

**Health Analysis**:
An AI review of the **Flags** in one **Project** that reports which ones look like **Stale Flags** or carry risk. It changes nothing.
_Avoid_: Health check, flag audit, AI analysis

**Off Variation**:
The **Variation** a **Flag** serves in an **Environment** where it is turned off.
_Avoid_: Disabled value, fallback

### Accountability

**Audit Entry**:
A record of one management action, such as creating a **Flag** or changing its settings in an **Environment**: who did it, when, and the before and after of what changed. Never changed or deleted.
_Avoid_: Event, history item, log line

**Actor**:
Whoever made a change recorded in an **Audit Entry**: a person, or the system itself when Banderas seeds data.
_Avoid_: User (also means the person an Evaluation is for), author

### Evaluation

**Evaluation**:
Deciding which result a **Flag** gives for one user in one **Environment**.
_Avoid_: Check, lookup, resolution

**Ruleset**:
Everything needed to evaluate every **Flag** in one **Environment**, with a version number that increases on every change.
_Avoid_: Config dump, snapshot, payload

**Local Evaluation**:
**Evaluation** performed inside the application, against a **Ruleset** it has downloaded.
_Avoid_: Client-side evaluation (ambiguous with browsers)

**Remote Evaluation**:
**Evaluation** performed by the Banderas server, for clients that must never see a **Ruleset**, such as browsers and mobile apps.
_Avoid_: Server-side evaluation

**Evaluation Summary**:
A periodic count, sent by an application, of how often each **Flag** gave each result during **Local Evaluation**.
_Avoid_: Telemetry, analytics events

**Evaluation Detail**:
The full outcome of an **Evaluation**: the **Variation** served, its value, and the **Reason**.
_Avoid_: Evaluation result, response

**Reason**:
Why an **Evaluation** gave the result it did, such as Disabled, Split, Targeting Match, Default or Error.
_Avoid_: Cause, explanation

**Default Value**:
The value the calling code supplies when it asks for a **Flag**, served when an **Evaluation** ends in an Error.
_Avoid_: Fallback value, safe value

**Bucket**:
The fixed slot, one of 10,000, that a user is assigned to for a given **Flag**. A **Split** gives each of its **Variations** a run of consecutive Buckets.
_Avoid_: Slot, partition, cohort

### Targeting

**Rollout**:
How a **Flag** that is turned on picks a **Variation** in one **Environment**: an ordered list of **Rules**, then a **Fallthrough**.
_Avoid_: Strategy, targeting config, rule set (the **Ruleset** holds every Flag's Rollout)

**Rule**:
One entry in a **Rollout**: **Conditions** that must all hold, and the **Variation** or **Split** served to users who meet them. The first Rule a user meets decides.
_Avoid_: Targeting rule, clause, filter

**Condition**:
A test on one **Attribute** of the user, such as "country is NL or BE". A Condition on an Attribute the user doesn't have is never met.
_Avoid_: Clause, constraint, predicate

**Attribute**:
A named fact about the user that an application sends with an **Evaluation**, such as country or plan. The user ID and the user's roles are built-in Attributes.
_Avoid_: Property, trait, context field

**Fallthrough**:
What a **Rollout** serves to users who meet no **Rule**: a **Variation** or a **Split**.
_Avoid_: Default rule, otherwise, catch-all (the **Default Value** is the caller's, served on Error)

**Split**:
A division of users across **Variations** by weight, using each user's **Bucket**, so a user keeps getting the same Variation while the weights stay the same.
_Avoid_: Experiment, A/B test (Banderas doesn't analyse results), percentage rollout

### Access

**SDK Key**:
A long-lived credential that lets an application, rather than a person, call Banderas for one **Environment**. It comes in two kinds: **Server Key** and **Client Key**.
_Avoid_: API key, token, secret

**Server Key**:
A secret **SDK Key** for backend applications. It can download the **Ruleset** and send **Evaluation Summaries**.
_Avoid_: Private key, backend key

**Client Key**:
A public **SDK Key** for browser and mobile apps. It can only request **Remote Evaluation**, and never sees a **Ruleset**.
_Avoid_: Public key, frontend key, browser key

**Allowance**:
How many requests one caller may still send before Banderas refuses them for a while. The caller is a person, an **SDK Key** or, with no valid credential, a client IP address. Each request uses one; it refills over time.
_Avoid_: Bucket (a Split slot), quota, partition

**Admin**:
A person who can change anything in every **Project**, including **Environments** marked as production. Roles apply to the whole installation, not to one Project.

**Editor**:
A person who can create and edit **Flags** in every **Project**, and change their settings in **Environments** not marked as production. An Editor can't change the value of a **Variation** that an Environment marked as production uses, or archive a **Flag**, because both affect production too.

**Viewer**:
A person who can read **Flags** and their settings but change nothing.
