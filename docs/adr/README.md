# Architecture Decision Records

Decisions behind the editor, in a lightweight [MADR](https://adr.github.io/madr/)-style format (see [template.md](template.md)).
Most were made while the editor lived inside AgentWorkBench and are written up from its architecture plan and pull request
history; the plan is [docs/plans/2026-12-01-wysiwyg-editor-architecture.md](../plans/2026-12-01-wysiwyg-editor-architecture.md).

## Process

1. Copy `template.md` to `ADR-NNNN-short-slug.md` (zero-padded, next number).
2. Open as **Proposed**, discuss, then set **Accepted**, **Rejected** or **Superseded**.
3. Never edit an Accepted ADR's decision in place: write a new ADR that supersedes it and point the old one at it.

## Index

| ID | Title | Status |
| --- | --- | --- |
| [0001](ADR-0001-flat-document-three-ops.md) | A flat document and three ops | Accepted |
| [0002](ADR-0002-delete-hides-struck-on-collision.md) | A delete hides, and a delete that meets new content is struck | Accepted |
| [0003](ADR-0003-order-law-by-rebase.md) | One order law, by rebase at an authority | Accepted |
| [0004](ADR-0004-undo-inverse-per-seat.md) | Undo is the inverse, one chain per seat | Accepted |
| [0005](ADR-0005-llm-seat-read-and-edit.md) | The LLM is a seat with a two-method API | Accepted |
| [0006](ADR-0006-typing-is-read-back.md) | Typing is read back, not cancelled | Accepted |
| [0007](ADR-0007-markdown-files-html-for-paste-json-for-server.md) | Plain Markdown files; HTML for paste and copy; JSON for the server | Accepted |
| [0008](ADR-0008-one-core-source-nscript-and-dotnet.md) | One Core source for NScript and .NET, NScript pinned exactly | Accepted |
| [0009](ADR-0009-objects-own-flows-islands-render.md) | Objects own flows; the host draws islands; a cell holds what the body holds | Accepted |
| [0010](ADR-0010-one-view-routine-redraws-touched-paragraphs.md) | One view routine redraws the touched paragraphs | Accepted |
| [0011](ADR-0011-component-with-host-page-contract.md) | The editor is a component with a host-page contract | Accepted |
| [0012](ADR-0012-own-repository-submodule-of-awb.md) | The editor is its own repository, a submodule of AWB | Accepted |
