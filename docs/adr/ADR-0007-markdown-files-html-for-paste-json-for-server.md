# ADR-0007: Plain Markdown files; HTML for paste and copy; JSON for the server

- **Status:** Accepted
- **Date:** 2026-12-01 (formats); refined in AWB PRs #273 and #284
- **Deciders:** Gautam
- **Tags:** formats, markdown

## Context

Users keep their documents as Markdown files in a project, edited by people and by agents, and open them elsewhere. A
save must not rewrite what the user did not touch. Word and other formats live on the server.

## Decision

- **Markdown is the file format.** Every form we write is valid CommonMark (our extensions are comments or inline HTML:
  `$x$` equations, a `smiles` fence, `<!-- list: restart -->`, a table-size comment line, a `<!-- resources -->` block
  for images). The reader also takes every common spelling (`***`, `_x_`, `1)`).
- **A save keeps the file's layout.** A block you did not edit keeps its bytes and its line ending. A block whose Markdown
  does not come back exactly is **locked** (first Backspace or Delete picks it; typing, paste and cut over it are
  refused). A save whose text does not read back as the editor's Markdown is refused, never rewritten.
- **HTML** is for the clipboard and for Word's paste; **JSON** is the lossless saved form and the server's input for
  Word (a JSON hand-off; no converter yet).
- Every reader and writer returns a diagnostics list: **the loss report** (for example `table span`). A format rule may
  decline; the next one tries. Fallback: native form, degraded form, raw HTML, then drop and report.
- Core has no DOM types: readers walk a small `IMarkupNode` tree. Pasted HTML is never put in the page, so the editor
  needs no sanitizer.

## Alternatives considered

- **Own binary or JSON file format.** Not diffable, not editable by agents' file tools.
- **Rewrite files on save.** Churns user files and hides the diff.

## Consequences

- **Positive:** files stay plain Markdown; older editor builds read newer files (they may show a newer form as its text).
- **Negative:** each new feature must find a Markdown spelling that a CommonMark reader tolerates; the "mixed builds"
  note in `CLAUDE.md` lists what older builds do not know.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) section 13 and slice 7.
- AWB PRs achieveai/AgentWorkBench#273 (lists, tables, images) and #284 (multilevel lists, table styles).
