# Rules rollout format

This is the `rules` **Rollout**: how a **Flag** that is on picks a **Variation** for one user. The server's engine (`Banderas.Evaluation`) and every SDK must give the same result for the same Flag, Rollout and context. [`rules-golden-vectors.json`](rules-golden-vectors.json) in this folder checks that.

The format is being built in steps (spec #154). This page describes what exists today: **Rules on `userId` and `roles` with `in` / `notIn`, each serving one Variation**. Other Attributes, the other operators and **Splits** come in later tickets; until then they are unknown to the format and give `ParseError`.

## Document

```json
{
  "type": "rules",
  "rules": [
    { "conditions": [ { "attribute": "userId", "operator": "in", "values": ["qa-1", "qa-2"] } ],
      "serve": { "variation": "vip" } },
    { "conditions": [ { "attribute": "roles", "operator": "in", "values": ["staff"] },
                      { "attribute": "userId", "operator": "notIn", "values": ["u-13"] } ],
      "serve": { "variation": "treatment" } }
  ],
  "fallthrough": { "variation": "control" }
}
```

| Field | Rule |
|---|---|
| `type` | `"rules"`. |
| `rules` | An array of Rules, tested in order. May be empty. |
| `rules[i].conditions` | At least one Condition. All must hold (AND). |
| `rules[i].serve` | `{ "variation": key }`: the Variation served when the Rule applies. |
| `fallthrough` | `{ "variation": key }`: the Variation served when no Rule applies. |
| `conditions[j].attribute` | `userId` or `roles`. |
| `conditions[j].operator` | `in` or `notIn`. |
| `conditions[j].values` | At least one string, none empty. |

Field names are case-sensitive, and so are Attribute names, operator names and Variation keys. Every Variation key a serve names must be in the Flag's menu.

There is no OR and no NOT: "A or B" is two Rules that serve the same Variation, and "not A" is `notIn`.

## Strict reading (ADR-0013)

A reader that meets something it doesn't understand must not guess. Each of these makes the whole Flag evaluate to Reason `Error` with error code `ParseError`, so the application serves its own Default Value:

- a field the format doesn't define, **anywhere** in the document (at the root, in a Rule, in a Condition, in a serve, in the Fallthrough);
- an unknown `type`, Attribute or operator, or a serve of an unknown shape (such as `split`, until Splits exist);
- a missing, `null` or wrongly typed field; an empty `conditions` or `values` list; an empty string value; a `null` Rule or Condition;
- a serve naming a Variation that isn't in the menu.

An invalid Rule fails the whole Flag, even when an earlier Rule would have decided. Read and validate the whole document before evaluating any of it.

## Attributes

| Attribute | Resolves to | Missing when | Comparison |
|---|---|---|---|
| `userId` | the context's user ID (the OpenFeature targeting key) | it is absent or the empty string | ordinal, case-sensitive, exactly as given: no trimming, no Unicode normalization |
| `roles` | the context's roles | the list is absent or empty | ASCII case-insensitive (below) |

**A Condition on a missing Attribute is false, `notIn` included.** A user with no roles never meets `roles notIn ["staff"]`. A missing Attribute is never an error.

### Role folding

Roles compare ordinally, except that each ASCII letter `A`–`Z` equals its lowercase `a`–`z`. **Nothing else folds**: `É` doesn't equal `é`, and the Kelvin sign `K` (U+212A) doesn't equal `k`. Don't use a language's general case-insensitive comparison: most fold non-ASCII letters too. Compare the two strings character by character (UTF-16 code units in .NET and JavaScript; code points elsewhere give the same result for this rule), lowering only `A`–`Z` on both sides.

## Operators

| Operator | `userId` | `roles` |
|---|---|---|
| `in` | the user ID equals any value | any of the user's roles equals any value |
| `notIn` | the user ID equals none of the values | none of the user's roles equals any value |

Both are false when the Attribute is missing.

## Evaluation order

1. The Flag Key isn't known → `FlagNotFound`.
2. The Off Variation isn't in the menu → `ParseError` (whether the Flag is on or off).
3. The Flag is off → the Off Variation, Reason `Disabled`.
4. The Rollout is missing or fails strict reading → `ParseError`.
5. Test the Rules top to bottom. **The first Rule whose Conditions all hold decides**: its Variation, Reason `TargetingMatch`, `ruleIndex` = its 0-based position.
6. No Rule applies → the Fallthrough's Variation, Reason `Default`, `ruleIndex` = `null`.

A Rule may serve the same Variation as the Fallthrough; it still reports `TargetingMatch` and its index.

On every error there is no Variation, no value and no `ruleIndex`.

## Limits

The engine enforces **no size or count limits**: a reader must accept any document that is well-formed. The server enforces limits when a config is written (32 KB of JSON, 50 Rules, 10 Conditions per Rule, 500 values per Condition, 256 characters per value) and may raise them later without breaking installed SDKs.

## Golden vectors

[`rules-golden-vectors.json`](rules-golden-vectors.json) holds `vectors`, a list of:

```json
{
  "description": "…",
  "flag": { "key": "…", "salt": "…", "isOn": true, "offVariation": "…",
            "variations": [ { "key": "…", "kind": "boolean", "value": true } ] },
  "rollout": { "type": "rules", … },
  "context": { "userId": "…", "roles": ["…"] },
  "expected": { "variationKey": "…", "reason": "TargetingMatch", "ruleIndex": 0, "errorCode": null }
}
```

`context.userId` and `context.roles` may be absent. `expected.variationKey`, `ruleIndex` and `errorCode` may be `null`. Evaluate `rollout` (as JSON text) for `context` and compare all four expected fields. Error messages are never part of a vector: their wording is the implementation's own.

The file is UTF-8 and stores non-ASCII characters literally. Add rows freely; never change an existing row's expectation without a spec change.
