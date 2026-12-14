# Rules rollout format

This is the `rules` **Rollout**: how a **Flag** that is on picks a **Variation** for one user. The server's engine (`Banderas.Evaluation`) and every SDK must give the same result for the same Flag, Rollout and context. [`rules-golden-vectors.json`](rules-golden-vectors.json) in this folder checks that.

The format is being built in steps (spec #154). This page describes what exists today: **Rules on `userId` and `roles` with `in` / `notIn`, each serving one Variation or a weighted Split**. Other Attributes and the other operators come in later tickets; until then they are unknown to the format and give `ParseError`.

## Document

```json
{
  "type": "rules",
  "rules": [
    { "conditions": [ { "attribute": "userId", "operator": "in", "values": ["qa-1", "qa-2"] } ],
      "serve": { "variation": "vip" } },
    { "conditions": [ { "attribute": "roles", "operator": "in", "values": ["staff"] },
                      { "attribute": "userId", "operator": "notIn", "values": ["u-13"] } ],
      "serve": { "split": [ { "variation": "treatment", "weight": 50 },
                            { "variation": "control", "weight": 50 } ] } }
  ],
  "fallthrough": { "variation": "control" }
}
```

| Field | Rule |
|---|---|
| `type` | `"rules"`. |
| `rules` | An array of Rules, tested in order. May be empty. |
| `rules[i].conditions` | At least one Condition. All must hold (AND). |
| `rules[i].serve` | What the Rule serves when it applies: a serve (below). |
| `fallthrough` | What is served when no Rule applies: a serve (below). |
| serve | Exactly one of `{ "variation": key }` (one Variation) or `{ "split": [ … ] }` (a weighted Split). Both, or neither, is invalid. These two fields are the only optional fields in the format: a `null` `variation` or `split` counts as absent, so `{ "variation": "on", "split": null }` serves `on`. |
| `split` | At least 2 entries `{ "variation": key, "weight": number }`, in order. No Variation twice. |
| `split[k].weight` | A JSON number from 0 to 100 whose value has at most two decimal places (`12.5`, `0.01`, `50.00`; trailing zeros don't count, so `50.000` is 50 and valid, while `50.005` is not). The weights add up to exactly 100. 0 is allowed. |
| `conditions[j].attribute` | `userId` or `roles`. |
| `conditions[j].operator` | `in` or `notIn`. |
| `conditions[j].values` | At least one string, none empty. |

Field names are case-sensitive, and so are Attribute names, operator names and Variation keys. Every Variation key a serve names must be in the Flag's menu.

There is no OR and no NOT: "A or B" is two Rules that serve the same Variation, and "not A" is `notIn`.

## Strict reading (ADR-0013)

A reader that meets something it doesn't understand must not guess. Each of these makes the whole Flag evaluate to Reason `Error` with error code `ParseError`, so the application serves its own Default Value:

- a field the format doesn't define, **anywhere** in the document (at the root, in a Rule, in a Condition, in a serve, in the Fallthrough);
- an unknown `type`, Attribute or operator, or a serve with both or neither of `variation` and `split`;
- a Split with fewer than 2 entries, a Variation twice, a weight below 0, above 100 or with more than two decimal places, or weights that don't add up to exactly 100;
- a missing, `null` or wrongly typed required field (every field but a serve's `variation` and `split`); an empty `conditions` or `values` list; an empty string value; a `null` Rule or Condition;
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

## Splits

A Split divides users between its entries by their **Bucket**, the number from 0 to 9,999 that [`bucketing-formula.md`](bucketing-formula.md) computes from the Flag Key, the Flag's salt and the user ID. The formula is unchanged: Splits reuse it.

Walk the entries in order, keeping a **running total** of their weights. The user gets **the first entry where `Bucket < runningTotal × 100`**. Compare exactly: as decimals or integers (`runningTotal × 100` is a whole number, because each weight has at most two decimal places), never as binary floating point.

```
split: [ { blue, 20 }, { green, 0 }, { red, 30 }, { yellow, 50 } ]
running totals × 100:   2000       2000        5000        10000
Buckets:              0–1999       none     2000–4999   5000–9999
```

- A Bucket exactly on a running total goes to the **next** entry: with `[ {blue, 90.28}, {green, 9.72} ]` Bucket 9028 gets `green`.
- An entry of weight 0 is never served. Keep it in the Split to ramp a Variation down and back up without moving anyone else.
- The last running total is 100, so every Bucket finds an entry.
- Changing weights moves only users near the boundaries between neighbouring entries. **Reordering entries moves users**, even with the same weights: don't reorder a running experiment.
- **Every Split on a Flag uses the same Bucket for a user.** Two Splits on one Flag (in two Rules, or a Rule and the Fallthrough) are not independent experiments: a user in the bottom 10% of one is in the bottom 10% of the other.
- `{ "split": [ { v, p }, { o, 100 − p } ] }` serves exactly the users that a `percentage` rollout `{ p, v, o }` did.

A Split needs the Flag's salt and the user's ID. They are checked **only when a Split is reached**: a user an earlier Rule serves a Variation never needs them.

## Evaluation order

1. The Flag Key isn't known → `FlagNotFound`.
2. The Off Variation isn't in the menu → `ParseError` (whether the Flag is on or off).
3. The Flag is off → the Off Variation, Reason `Disabled`.
4. The Rollout is missing or fails strict reading → `ParseError`.
5. Test the Rules top to bottom. **The first Rule whose Conditions all hold decides**, with `ruleIndex` = its 0-based position. When none does, the Fallthrough decides, with `ruleIndex` = `null`.
6. What decided serves one Variation → that Variation, Reason `TargetingMatch` from a Rule or `Default` from the Fallthrough.
7. What decided serves a Split → the Flag has no salt: `ParseError`; else the context has no user ID (absent or empty): `TargetingKeyMissing`; else the Split's entry for the user's Bucket, Reason `Split` (from a Rule or the Fallthrough alike).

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
