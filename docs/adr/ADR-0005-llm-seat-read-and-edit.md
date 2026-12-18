# ADR-0005: The LLM is a seat with a two-method API

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gautam
- **Tags:** llm, api

## Context

The editor exists so a person and an LLM can edit one document together. An LLM reads, thinks for seconds or minutes,
then edits what it read; the person keeps typing meanwhile. The API should be the shape LLMs already use well.

## Decision

The LLM is a **seat**, like the person's, only slower. A seat is a `Session`; an LLM seat has no DOM. Its whole API is:

- `Read { format, at? } -> { text, selection, changed }` (`markdown` or `html`; `json` is the saved form for the host).
- `Edit { format, edits }` where each edit is an exact `{ find, replace }`; `Edit { undo: true }` takes back the seat's
  newest edit.

The seat holds the document as the LLM last read it plus its own edits; other seats' ops are held until the next
`Read`. An `Edit` is applied to that view, turned into `Insert`/`Set` ops by reading the text before and after back with
the same reader and comparing, then made current and sent. The LLM passes no version number.

**Errors are only about the quote** (`not_found` with the nearest text, `found_twice` with the block numbers). A merge
is never an error: between two Reads, nothing a person types can make an LLM edit fail. The editor knows nothing about
LLMs; the host turns the two methods into tools.

## Alternatives considered

- **Many tools** (insert, format, move, ...). Every co-editing case is already reachable by writing the text in
  `replace`.
- **Version numbers or locks in the API.** Pushes merge work onto the LLM.

## Consequences

- **Positive:** two methods cover bold, tables, equations, moves, accepting or keeping a struck piece (by deleting it or
  removing its `<del>`), and proposing a delete (wrapping text in `<del>`).
- **Negative:** `Read` and `Edit` were not tried with a real LLM when designed.
- **Follow-ups:** later parameters (`suggest`, `at` on one edit, an `outline` format) are possible without new methods.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) sections 4, 15.
