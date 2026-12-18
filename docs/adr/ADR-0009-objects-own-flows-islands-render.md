# ADR-0009: Objects own flows; the host draws islands; a cell holds what the body holds

- **Status:** Accepted
- **Date:** 2026-12-01; tables extended in AWB PR #273
- **Deciders:** Gautam
- **Tags:** objects, tables, equations, plugins

## Context

Tables, equations, SMILES structures and images do not fit a flat line of characters. Flat-line editors (Quill) cannot
nest tables. The editor must not depend on a math or chemistry library.

## Decision

- An **object** has an id and a type and may **own flows**: an equation owns its LaTeX source; a table owns one flow with
  one small object per row and per column, and **a cell is the flow named by its row and column** (`b/t1/r3/c2`). A flow
  is *inside* every object named in its path, so typing in a cell meets a delete of the table, row or column.
- **A cell holds what the body holds:** paragraphs, a nested table (at most 5 deep), an image, an equation, with the same
  input, toolbar and paste. Deeper tables are refused or read as text.
- **Objects are islands:** `contenteditable=false`, drawn by the host's renderer for the object type
  (`EditorControl.Mount(host, session, renderers)`). The editor never references KaTeX or smiles-drawer. Edits to a
  source flow are ordinary `Insert` and `Set` ops, so they merge like text.
- Table design (Word's styles and options), merge/split (one `Set` of `span:<col>`, refused while a covered cell holds
  text) and sizes are props on the table object and its rows and columns.

## Alternatives considered

- **Tables as flat lines of cells.** One step per cell breaks tables under merge (the prosemirror-tables lesson); a row
  or column as one item avoids it.
- **Libraries bundled in the editor.** Couples the package to third-party JS.

## Consequences

- **Positive:** adding a row or column is one `Insert`; deleting is one `Set`; the grid is always a rectangle.
- **Negative:** tables are the least proven part under co-editing; known limits are in `CLAUDE.md`.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) sections 6, 14.
- AWB PR achieveai/AgentWorkBench#273 (rich cells, nested tables, images).
