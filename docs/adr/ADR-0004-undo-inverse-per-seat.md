# ADR-0004: Undo is the inverse, one chain per seat

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gautam
- **Tags:** undo

## Context

In a co-edited document, "undo" must not take back someone else's work. An LLM edits too, and a person must not undo
the LLM by accident.

## Decision

- Applying an op returns its **inverse**. An `Insert`'s inverse is a `Set` that hides those items; a `Set`'s inverse
  `Set`s the old values back. An inverse never inserts and never removes.
- Each seat has **one chain** of inverses of its own batches only, and a redo chain.
- Undo is the newest inverse, made current, sent as a new batch marked as an undo. Typing in a row is one step; one
  `Edit` call is one step.
- **An undo gives way:** where another seat set the same property since, the undo's `Set` goes underneath it, in every
  place it is rebased (over what the seat saw, over what it holds, at the authority).
- You cannot undo the LLM's edit and it cannot undo yours; to take back an LLM edit, ask it (`Edit` with `undo`).

## Alternatives considered

- **A shared linear history.** Undoes other seats' work.
- **Snapshot-based undo.** Reverts everyone to a past state.

## Consequences

- **Positive:** every undo-table row is a scripted test, and also runs with a 2 s delay and from a holding seat.
- **Negative:** two known corners: B undoes a colour that had covered A's colour, so A's returns as B's doing; A deletes,
  B presses Keep, A undoes, B undoes the Keep, and the text ends struck.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) section 9.
- Prior art: ProseMirror history.
