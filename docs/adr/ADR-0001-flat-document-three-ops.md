# ADR-0001: A flat document and three ops

- **Status:** Accepted
- **Date:** 2026-12-02 (the third op, `Move`); the core 2026-12-01
- **Deciders:** Gautam
- **Tags:** model, ops

## Context

The editor is co-edited by a person and an LLM. Every extra kind of node or op multiplies the merge cases: with 15 ops a
rebase has 225 pair cases, and the W-- editor we studied never finished them (its transform-against-transform throws
for all 15). The goal was a core that is "tight": few kinds of thing, no "except when" in a rule.

## Decision

A document is a set of **flows**. A flow is a flat sequence of **items**: characters, paragraph **breaks** (which hold
the paragraph's properties) and **objects** (which may own flows, such as table cells). There are three ops:

| Op | Does |
|---|---|
| `Insert(flow, at, items)` | adds items |
| `Set(flow, from, to, key, value)` | sets one property over a range |
| `Move(flow, start, end, target)` | moves whole paragraphs |

Every other action is a composition of these plus a row in a spec table (Enter is an `Insert` of a break; joining
paragraphs is a `Set` on the break; a row or column is one item). `Model/` and `Ops/` never name a property or an
object type: they ask the spec. Any sequence of items is a valid document, so there is no normalizer.

## Alternatives considered

- **Many ops (split, join, remove, replace, ...).** 225 pair cases to get right, and W-- shows it does not get finished.
- **A node tree.** Nesting makes merge and offsets harder; a flat sequence with owned flows gives the same reach.
- **Two ops, with a move as copy-and-hide.** It duplicates content when two seats move the same paragraph. A real
  `Move` costs 9 rebase pair cases instead of 4, and ends "positions only move right", but was ruled worth it
  (2026-12-02): the first committed move wins, so nothing is duplicated.

## Consequences

- **Positive:** 9 pair cases; a feature is rows plus commands; no class per mark or block type.
- **Negative:** `Move` moves whole paragraphs only; a fourth op needs a decision of this weight.
- **Follow-ups:** the size gate `scripts/line-counts.ps1` (run by `scripts/ci.ps1`) checks that `Model/` and `Ops/` name no
  property key.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) sections 6, 7, 15.
- Prior art: Quill's flat model, the TTF paper's kept deletes.
