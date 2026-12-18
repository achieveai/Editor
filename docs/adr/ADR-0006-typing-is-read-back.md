# ADR-0006: Typing is read back, not cancelled

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gautam
- **Tags:** input, browser

## Context

Cancelling every key and redrawing breaks IME, spell-check, autocorrect and dictation. Letting the browser type without
a plan breaks the model. W-- solved this by letting the browser type and reading the text back by diff.

## Decision

Two lanes over one routine, `Reconcile(before, after)`:

- **Native lane:** the browser inserts or deletes characters inside one paragraph and we do not cancel it. We read the
  paragraph's DOM text back, find the changed middle by a scan from both ends, and produce an `Insert` or a hide. This
  covers typing, IME, autocorrect, spell-check and dictation with one path.
- **Managed lane:** everything else (formatting keys, Enter/Tab/Backspace at edges or beside objects, paste, cut, drop,
  undo, typing over a selection that is more than one paragraph's text, typing with pending marks): the event is
  cancelled and a command runs.

The invariant: **the model and the DOM differ only by typed text not yet read back.** Before any command, remote op or
selection read, unread text is read back first. The browser may change characters in one paragraph only; a
MutationObserver redraws anything else. A seat holds remote ops during IME composition. The LLM's `Edit` uses the same
`Reconcile`.

## Alternatives considered

- **Cancel and manage everything.** Breaks IME and native spell-check.
- **Trust the browser's DOM as the model.** Gives up the model's guarantees.

## Consequences

- **Positive:** one routine for typing and LLM edits; native typing feel.
- **Negative:** what the browser does differs by engine (IME, Android, autocorrect); desktop browsers first. Redrawing a
  whole paragraph on a remote change may flicker spell-check marks.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) sections 5, 12.
- Prior art: ProseMirror, CKEditor 5 (read the DOM back).
