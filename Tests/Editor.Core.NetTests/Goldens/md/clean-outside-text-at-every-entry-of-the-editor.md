---
title: "Editor: every entry of outside text must store the reader's normal form, or one character breaks every later Edit"
date: 2026-12-04
type: bug
component: src/Client/Editor (Core Commands, Surface/Reconcile, Formats)
tags: [editor, text-cleaning, read-back, markdown, llm-edit, fuzz]
applies_when:
  - adding a new way for text to reach the editor model (a command, a paste path, a server or chat-agent tool, a JSON load)
  - changing ParaText.Clean / ParaText.Plain or what a format reader normalizes
  - an LLM Edit starts throwing NotSupportedException "holds text its markdown does not read back as"
skip_when:
  - text that the editor itself produced from the model (a read-back of its own write)
source: "slices 1-6 close-out: defects D6-3, D6-3f, F-001, N1 (one uncommitted build, single commit)"
status: applied
revalidate_when: the Markdown or HTML reader changes what it normalizes, or entries move behind one shared cleaner
---

## Problem

`TextEdit.Plan` refuses an Edit when the document's text does not read back the way it was written.
That guard is right, but it is document-wide: one stored character that the Markdown reader turns into
something else (U+FFFC becomes U+FFFD; a no-break space, tab or line feed becomes a space; CR and NUL
are dropped) makes **every** later Markdown Edit of the document throw, not just edits near it.

The same defect was found four times, each through a different entry:
- D6-3: typing, a table cell, an equation source, an image alt (`Commands.Type`, `Retext`, `Prop`, `Html` alt).
- D6-3f: the prop box showed the raw text after a commit (the stored value was clean).
- F-001: equation, note and SMILES sources arriving by paste or Html Edit (`Reconcile.Adopt`, `Replay`).
- N1: a multi-pair Html Edit compared a cleaned stored source with the previous pair's raw one.

## What didn't work

- Fixing each entry when a tester hit it: the next entry was found a day later by review, not by tests.
- The fuzz laws: they draw ops and tables, not outside text with hostile characters, so all of them stayed green.

## Solution

- Every entry of outside text stores `ParaText.Plain(ParaText.Clean(text))`, the reader's normal form.
  Today that is `Commands.Type`, `Retext`, `Object`, `Prop` (alt), `Html` alt, `Reconcile.Adopt` and `Replay`.
  `DocJson.Read` is the known exception (an exact dump format; a residual).
- Comparisons inside Reconcile clean both sides the same way.
- Each entry has a test that feeds `U+FFFC`, a no-break space, a tab, a line feed and a CR, then makes a
  valid Markdown Edit elsewhere and expects it to apply.

## Why it works

The guard compares the model with a write-then-read of it. Text that is already in the reader's normal
form reads back unchanged, so the guard only fires on a real format loss. A new entry that skips the
cleaner reopens the hole for the whole document, so the test belongs to the entry, not to the guard.
