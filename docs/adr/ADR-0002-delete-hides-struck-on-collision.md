# ADR-0002: A delete hides, and a delete that meets new content is struck

- **Status:** Accepted
- **Date:** 2026-12-02
- **Deciders:** Gautam
- **Tags:** merge, delete

## Context

Two seats edit at once. One deletes a sentence; the other types inside it. Removing the sentence loses text its author
never saw; keeping it silently hides that a delete happened. Removing items also shifts positions left, which makes
rebase much harder.

## Decision

**Nothing is removed during a session.** A delete is `Set deleted:<id>` on the items; the view and the writers skip
them. Each delete has its own key, so two deletes over the same text stack.

When a delete is made current over content it did not see (an `Insert` landing strictly inside its range, typed text,
a pasted text, a paragraph break, an object), the delete gains a partner, `struck:<id>`. The piece is shown again,
struck through and tinted, with the new content in it. **Accept** deletes it again; **Keep** clears the struck
deletes. Only an `Insert` counts: formatting is a `Set` and does not bring a delete back (decided 2026-12-02).

The partner is one spec-table entry (`deleted` names `struck`); no code of its own.

## Alternatives considered

- **Real removal** (graveyard or tombstone elsewhere, as CKEditor 5 does). Needs a second place and fix-ups.
- **One shared `deleted` key.** An independent check found two wrong results (an older deleted word comes back after
  Keep; undoing my delete shows what you deleted). One key per delete fixes both.
- **The new content wins silently.** Loses the fact that someone meant to delete.

## Consequences

- **Positive:** a delete never moves a position left; no op destroys content; inverses are simple.
- **Negative:** hidden items stay for the life of a session, so a very long session grows (a new session starts from
  the saved document without them).
- **Neutral:** no editor we studied does the strikethrough this way; it is vouched for only by our fuzz laws.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) sections 6, 7, 10.
- Prior art: Yjs and TTF keep deleted elements hidden.
