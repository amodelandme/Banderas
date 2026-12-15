# Rules rollout format

This is the `rules` **Rollout**: how a **Flag** that is on picks a **Variation** for one user. The server's engine (`Banderas.Evaluation`) and every SDK must give the same result for the same Flag, Rollout and context. [`rules-golden-vectors.json`](rules-golden-vectors.json) in this folder checks that.

This is the complete format of Phase 4 (spec #154): an ordered list of **Rules** on the built-in `userId` and `roles` and on any **Attribute** the application sends, then a **Fallthrough**, each serving one Variation or a weighted **Split**. It is the only Rollout format; Phase 5's SDKs read exactly this.

## Document

```json
{
  "type": "rules",
  "rules": [
    { "conditions": [ { "attribute": "userId", "operator": "in", "values": ["qa-1", "qa-2"] } ],
      "serve": { "variation": "vip" } },
    { "conditions": [ { "attribute": "country", "operator": "in", "values": ["NL", "BE"] },
                      { "attribute": "seats", "operator": "greaterThanOrEqual", "values": [50] } ],
      "serve": { "split": [ { "variation": "treatment", "weight": 50 },
                            { "variation": "control", "weight": 50 } ] } }
  ],
  "fallthrough": { "variation": "control" }
}
```

| Field | Rule |
|---|---|
| `type` | `"rules"`, the only Rollout type. The older `everyone`, `percentage` and `roles` types were converted to `rules` and removed (#160): a document of those types is an unknown `type`. |
| `rules` | An array of Rules, tested in order. May be empty. |
| `rules[i].conditions` | At least one Condition. All must hold (AND). |
| `rules[i].serve` | What the Rule serves when it applies: a serve (below). |
| `fallthrough` | What is served when no Rule applies: a serve (below). |
| serve | Exactly one of `{ "variation": key }` (one Variation) or `{ "split": [ … ] }` (a weighted Split). Both, or neither, is invalid. These two fields are the only optional fields in the format: a `null` `variation` or `split` counts as absent, so `{ "variation": "on", "split": null }` serves `on`. |
| `split` | At least 2 entries `{ "variation": key, "weight": number }`, in order. No Variation twice. |
| `split[k].weight` | A JSON number from 0 to 100 whose value has at most two decimal places (`12.5`, `0.01`, `50.00`; trailing zeros don't count, so `50.000` is 50 and valid, while `50.005` is not). The weights add up to exactly 100. 0 is allowed. |
| `conditions[j].attribute` | A non-empty Attribute name: `userId`, `roles` or any other name (below). |
| `conditions[j].operator` | One of the operators below. |
| `conditions[j].values` | At least one value: JSON strings (none empty), numbers or booleans, as the operator requires. Never `null`, an array or an object. |

Field names are case-sensitive, and so are Attribute names, operator names and Variation keys. Every Variation key a serve names must be in the Flag's menu.

There is no OR and no NOT: "A or B" is two Rules that serve the same Variation, and "not A" is `notIn`.

## Strict reading (ADR-0013)

A reader that meets something it doesn't understand must not guess. Each of these makes the whole Flag evaluate to Reason `Error` with error code `ParseError`, so the application serves its own Default Value:

- a field the format doesn't define, **anywhere** in the document (at the root, in a Rule, in a Condition, in a serve, in the Fallthrough);
- an unknown `type` (anything but `rules`, including the removed `everyone`, `percentage` and `roles`) or operator (operators are case-sensitive: `In` is unknown), an empty Attribute name, or a serve with both or neither of `variation` and `split`;
- values that don't suit the operator: mixed types in `in` / `notIn`; anything but strings for `startsWith`, `endsWith` or `contains`; other than exactly one number for a comparison; anything but `in` / `notIn` with strings on `roles`;
- a value that is `null`, an array or an object, or a number that doesn't fit the decimal range below;
- a Split with fewer than 2 entries, a Variation twice, a weight below 0, above 100 or with more than two decimal places, or weights that don't add up to exactly 100;
- a missing, `null` or wrongly typed required field (every field but a serve's `variation` and `split`); an empty `conditions` or `values` list; an empty string value; a `null` Rule or Condition;
- a serve naming a Variation that isn't in the menu.

An invalid Rule fails the whole Flag, even when an earlier Rule would have decided. Read and validate the whole document before evaluating any of it.

## Attributes

The context carries a user ID, a list of roles, and a map of other **Attributes**, each a string, a number or a boolean.

| Attribute | Resolves to | Type | Missing when |
|---|---|---|---|
| `userId` | the context's user ID (the OpenFeature targeting key) | string | it is absent or the empty string |
| `roles` | the context's roles | list of strings | the list is absent or empty |
| any other name | the context's Attribute of that name, matched exactly and case-sensitively (`Country` isn't `country`) | string, number or boolean | the map doesn't hold the name, or holds `null` for it |

An Attribute named `userId` or `roles` in the map is ignored: those names always mean the built-ins. A string Attribute that is the empty string is present (unlike the user ID), so it meets `country notIn ["NL"]`.

**A Condition on a missing Attribute is false, `notIn` included.** A user with no roles never meets `roles notIn ["staff"]`, and a user without `country` never meets `country notIn ["NL"]`. A missing Attribute is never an error.

**A Condition on an Attribute of another type than its values is false, `notIn` included.** There is no coercion: the string `"40"` never equals the number `40`, the string `"true"` never equals `true`, and `1` never equals `true`. A wrong type is never an error.

### Comparing values

- **Strings** compare ordinally and case-sensitively, exactly as given: no trimming, no Unicode normalization, code unit by code unit. `"NL"` isn't `"nl"`.
- **Numbers** compare as exact decimals, never as binary floating point: `0.3` equals `0.30`, `10` equals `10.0`, and `0.1 + 0.2` problems can't occur. A value must be one a 128-bit decimal (.NET `decimal`) holds **exactly**: magnitude below 7.9 × 10²⁸, and no more significant digits than it keeps (28–29). Never round: `50.00000000000000000000000000001` and `1e-30` are not 50 and 0, they are invalid. Trailing zeros and exponents don't matter (`50.000` and `5e1` are 50). A document with a number a decimal can't hold exactly fails strict reading; the server rejects such an Attribute in an evaluate request.
- **Booleans** equal only booleans.

### Role folding

Roles compare ordinally, except that each ASCII letter `A`–`Z` equals its lowercase `a`–`z`. **Nothing else folds**: `É` doesn't equal `é`, and the Kelvin sign `K` (U+212A) doesn't equal `k`. Don't use a language's general case-insensitive comparison: most fold non-ASCII letters too. Compare the two strings character by character (UTF-16 code units in .NET and JavaScript; code points elsewhere give the same result for this rule), lowering only `A`–`Z` on both sides.

## Operators

| Operator | Values | Matches when the Attribute… |
|---|---|---|
| `in` | strings, numbers or booleans, all of one type | has the values' type and equals any of them |
| `notIn` | strings, numbers or booleans, all of one type | has the values' type and equals none of them |
| `startsWith` | strings | is a string that starts with any value |
| `endsWith` | strings | is a string that ends with any value |
| `contains` | strings | is a string that contains any value |
| `greaterThan` | exactly one number | is a number `>` the value |
| `greaterThanOrEqual` | exactly one number | is a number `>=` the value |
| `lessThan` | exactly one number | is a number `<` the value |
| `lessThanOrEqual` | exactly one number | is a number `<=` the value |

Every operator is false when the Attribute is missing or of another type than the values.

- `userId` takes every operator. It is a string, so a number or boolean in `in` / `notIn`, or a comparison, never matches it.
- `roles` takes only `in` (any of the user's roles equals any value) and `notIn` (none does), with strings, compared with role folding.

Examples: `country in ["NL","BE"]`, `isBeta in [true]`, `email endsWith ["@a.com","@b.com"]`, `seats greaterThanOrEqual [50]` (50 and 50.00 match, 49.99 doesn't).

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
- `{ "split": [ { v, p }, { o, 100 − p } ] }` serves exactly the users that the removed `percentage` rollout `{ p, v, o }` did: #160 converted every stored one that way, and the `equals percentage p` vectors pin it.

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

## Results

| What decided | Reason | `ruleIndex` | Error code |
|---|---|---|---|
| A Rule serving one Variation | `TargetingMatch` | the Rule's 0-based position | `null` |
| A Rule serving a Split | `Split` | the Rule's 0-based position | `null` |
| The Fallthrough serving one Variation | `Default` | `null` | `null` |
| The Fallthrough serving a Split | `Split` | `null` | `null` |
| The Flag is off | `Disabled` | `null` | `null` |
| Any error above | `Error` | `null` | `FlagNotFound`, `ParseError` or `TargetingKeyMissing` |

On every error there is no Variation, no value and no `ruleIndex`: the application serves its own Default Value. There are no other Reasons or error codes. `ruleIndex` is a position, not an identity: adding, removing or reordering Rules changes it.

## Limits

The engine enforces **no size or count limits**: a reader must accept any document that is well-formed. The server enforces limits when a config is written (32 KB of JSON, 50 Rules, 10 Conditions per Rule, 500 values per Condition, 256 characters per string value, Attribute names of 1–100 characters matching `^[A-Za-z_][A-Za-z0-9_.-]*\z`) and may raise them later without breaking installed SDKs. A reader accepts any non-empty Attribute name.

## Golden vectors

[`rules-golden-vectors.json`](rules-golden-vectors.json) holds `vectors`, a list of:

```json
{
  "description": "…",
  "flag": { "key": "…", "salt": "…", "isOn": true, "offVariation": "…",
            "variations": [ { "key": "…", "kind": "boolean", "value": true } ] },
  "rollout": { "type": "rules", … },
  "context": { "userId": "…", "roles": ["…"], "attributes": { "country": "NL", "seats": 50, "isBeta": true } },
  "expected": { "variationKey": "…", "reason": "TargetingMatch", "ruleIndex": 0, "errorCode": null }
}
```

Two optional fields widen a vector: `evaluatedKey`, the Flag Key the application asks for when it isn't `flag.key` (the `FlagNotFound` vector), and a `rollout` of `null`, a Flag stored without a Rollout. `context.userId`, `context.roles` and `context.attributes` may be absent; an Attribute's value may be `null` (missing). Read numbers in `rollout` and `attributes` as decimals: some vectors depend on `0.30` equalling `0.3`. `expected.variationKey`, `ruleIndex` and `errorCode` may be `null`. Evaluate `rollout` (as JSON text) for `context` and compare all four expected fields. Error messages are never part of a vector: their wording is the implementation's own.

The file is UTF-8 and stores non-ASCII characters literally. Add rows freely; never change an existing row's expectation without a spec change.
