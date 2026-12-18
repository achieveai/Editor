# ADR-0003: One order law, by rebase at an authority

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gautam
- **Tags:** sync, merge

## Context

Seats edit with delays: a browser tab is seconds behind, an LLM is minutes behind. Refusing a late edit starves the slow
seat, and the LLM is always the slow one. Peer-to-peer designs need a three-way law that has broken many editors.

## Decision

- One **authority** puts all committed batches in one order and gives each a version number. A batch made on version
  10 that arrives at version 12 is rebased over 11 and 12 (as the later op) and committed as 13. It is **never refused
  for being late**.
- A **seat** keeps the last version it has plus its uncommitted batches, with one batch in flight. An incoming committed
  batch is rebased over the seat's uncommitted ones (as the earlier op); the seat's ones are rebased over it.
- Ties go by stream, never by arrival: the committed stream ranks first. "Author" means the seat, not the user.
- Every op has three abilities: `Apply` (returns its inverse), `MapPoint`, and `Rebase(over, first)`. Rebase never looks
  at the document.

**The order law:** two streams made on one document, applied in any order that keeps each stream's own order, give the
same document and the same DOM. Only Insert and Move shift positions; a Set never does.

## Alternatives considered

- **Reject stale batches** (prosemirror-collab-commit style). Starves slow clients.
- **Peer-to-peer CRDT.** A three-way law; larger model.

## Consequences

- **Positive:** two streams at each place (mine, and what the authority committed), however many seats; testable by fuzz.
- **Negative:** the proof is the fuzz, not a paper proof; an earlier independent check found one wrong rule and one undo gap.
- **Follow-ups:** `Editor.Core.NetTests` holds the fuzz laws (`EDITOR_FUZZ_SEEDS=3000` for a long run) and a scripted
  fact per merge-table row.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) sections 7, 8, 10, 11.
- Prior art: Google Wave OT paper, ot.js, json1 fuzzer.
