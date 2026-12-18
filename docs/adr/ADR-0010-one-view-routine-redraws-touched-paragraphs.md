# ADR-0010: One view routine redraws the touched paragraphs

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gautam
- **Tags:** view, dom

## Context

W-- had seven patch kinds and a node tree for the view. Local edits, remote edits, undo and redo must all end with the
same DOM, and a seat with no DOM (an LLM) must run the same core.

## Decision

- **One routine: redraw the touched paragraphs.** A paragraph is one block element from one visible break to the next;
  a flow is a flat list of them. The routine builds the element from the model and swaps it in. Local, remote, undo and
  redo all use it.
- **Typed text is the exception:** the DOM already matches, so the view only checks and redraws if it does not.
- One element and one text node per run of equal properties, so a DOM offset maps to a model offset by a short walk.
- Lists and quotes are flat in the editing DOM (a block with a level; CSS draws the marker and indent). Nested `<ul>`
  exists only in exported HTML.
- Hidden items are not in the DOM; one function maps visible offsets to model offsets. After a redraw the selection is
  set again from the model.
- **The editing surface is not a Razor skin:** NScript bindings add marker spans and `<template>` anchors that would
  corrupt it. The patch law: a patched DOM always equals a fresh render of the model.

## Alternatives considered

- **Fine-grained DOM patches per op kind.** More code, more places to disagree with the model.
- **A virtual DOM.** Not needed for paragraph-sized redraws.

## Consequences

- **Positive:** small view (about 1,100 lines in `Editor.Control` at slice 7); the patch law is testable.
- **Negative:** redrawing a paragraph can flicker spell-check marks; a finer redraw can sit behind the same routine.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) section 12.
