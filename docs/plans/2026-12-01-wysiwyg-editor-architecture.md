# Plan: a small C#/NScript WYSIWYG editor that you and an LLM edit together

Status: revision 7. Slices 1 to 7 are built. Two checks wait on you: paste from Word (needs a real Word sample) and a
Japanese IME on desktop. No decision is open. Slice 7's known limits are listed under its status in section 16.

A **seat** is one editing party: you, another person, or an LLM.

**Done when:** a demo page with two editors, an LLM seat and a delay slider shows all of this.

- Both editors show the same document after typing, formatting and an offline spell.
- The LLM seat reads Markdown, waits a minute while you type, then edits what it read. Both edits are in.
- A sentence deleted while another seat types in it stays, struck through.
- Each seat undoes only its own edits.
- Every edit is a short list of three kinds of op, in a live log.
- Markdown and HTML round-trip. The server gets JSON for Word. CI prints the code size against its targets.

## Key dots

1. **You and an LLM edit one document at once.** You edit on screen. The LLM edits through tool calls, seconds or minutes late. Its edit is made on the version it read, then made current. It is never refused for being late.
2. **Small on purpose: a flat document and three ops.** A flow is a sequence of characters, paragraph breaks and objects. `Insert` adds items. `Set` changes one property over a range. `Move` moves whole paragraphs. Every other feature is a composition of those, plus a row in a spec table. (Your constraint, and your "backing DOM".)
3. **A delete hides. Your strikethrough rule is one spec entry.** Nothing is removed during a session. A delete that meets someone else's new content is shown struck. Accept or Keep settles it.
4. **Everyone types on a surface, and one routine reads the change back.** You type in the browser; it changes the characters and we own everything else (W--'s rule). The LLM types in Markdown or HTML. Both become the same ops.
5. **The LLM's whole API is two methods: `Read` and `Edit`.** Read gives Markdown, or HTML with all the formatting. Edit is exact find and replace on what it read.
6. **Undo is the inverse, one chain per seat.** Applying an op returns its inverse. You undo only your own edits; the LLM only its own. An undo never changes another seat's part.
7. **One law: two streams, any order, same DOM.** A late op is first made current. Fuzz tests prove it.

## Proof

- **Order law:** random document, two random streams, many random orderings. One stream is a slow seat that holds what it receives. Two seats of one user count as two streams. Same document and same DOM every time.
- **Op laws:** apply then inverse gives the same visible document, for each op.
- **Patch law:** the patched DOM always equals a fresh render of the model, for local, remote and typed changes.
- **Any sequence is valid:** random flows render and round-trip through JSON without an error.
- **Merge table:** each row of section 10 is one scripted test.
- **Undo table:** each row of section 9 is one scripted test. Each also runs with a 2 s delay and from a seat that is holding.
- **LLM lane:** Read, a human types, then Edit: both land. A wrong quote is refused with the nearest text. A red word rewritten through Markdown stays red. Writing a document and reading it back gives the same items, for each format.
- **Three seats:** one deletes a sentence, two others type in it late. It is struck once, with both texts.
- **Tightness:** CI prints line counts per folder and the bundle size. A test fails if `Model/` or `Ops/` names a property. (Object type names are checked by review only; the gate does not scan for them yet.)
- **By hand:** the demo page, with delay and offline.

## Material risks

- **This core is new on paper.** The independent check found one wrong merge rule in revision 4 and one undo gap in revision 5. Both are fixed here. The last fixes were not checked again. The fuzz in slice 1 is the real proof.
- **The LLM lane leans on the formats.** If a format reads back differently from how it was written, an edit can land in the wrong place. One test per format guards it.
- **Core must compile for .NET too.** The LLM seat runs beside the authority, so this is now on the main path. Not verified. Slice 1 tests it; the fallback is in section 15.
- **Hidden text stays until the session ends.** A very long session grows. Each LLM seat also holds its own copy of the document.
- **The strikethrough rule is new.** No editor we studied merges a delete this way.
- **A move is one `Move` op, whole paragraphs only (your ruling, 2026-12-02).** An edit inside a moved paragraph follows it.
  - Two seats move the same paragraph at once: the first committed move wins. The other seat sees its own move taken back.
  - Its price is 9 rebase pair cases instead of 4, and the end of "positions only move right". Paths still never change.
- **Reading typed text back** differs by browser (IME, Android, autocorrect). It is still the method the most robust editors use.
- **Redrawing a whole paragraph** on a remote change may flicker spell-check marks. Slice 1 measures it; a finer redraw fits behind the same routine.

**Now / next:** slices 1 to 7 are built. The editor runs in the file preview's Edit mode (`Editor:Enabled`, off by
default) and on the demo page (`/editor-demo.html` on a Debug LocalHost). Next: the slice 7 limits in section 16.

---

## Reference

### 1. What you said, and what changed

| You said | Change |
|---|---|
| Word can run on the server | Word leaves the client. The server converts from and to the document JSON. |
| Use W--'s co-editing patterns | Rebase is an ability of every op. Sections 7, 8. |
| Let the browser manage characters | Typing is not cancelled. It is read back. Section 5. |
| Formatting must stay open for later | Every kind of formatting is one op, `Set`, plus a spec row. Section 6. |
| Destructive against constructive edits | No op is destructive. A delete hides. Section 10. |
| Two streams, any order, same DOM | The order law, and its fuzz test. Section 8. |
| A transformed delete adds a strikethrough | A delete, made current over content it did not see, gains `struck`. Section 7. |
| Carry who added or deleted, later | One more property on items. Section 6. |
| Only new content brings a delete back | Formatting is a Set. Only an Insert counts. Section 10. |
| Tight: small code, few special cases, composition | Three ops; everything else is composed. Sections 6, 7, 15. |
| Co-editing is for you and an LLM using tool calls | The LLM is a seat like yours, only slower. Section 4. |
| The LLM reads Markdown or the DOM | `Read` in `markdown` or `html`. Section 4. |
| Few methods, but every co-editing case | Two: `Read` and `Edit`. Section 4. |
| Undo by the inverse; only your own parts | One chain of inverses per seat. Section 9. |
| A real move, not copy and hide (2026-12-02) | A `Move` op moves whole paragraphs. Two moves of one paragraph: the first committed wins. Sections 7, 10. |

**How I read "tight".** Fewer kinds of thing, not shorter lines. Each rule should hold without
"except when". Correct me if wrong.

**What revision 5 changed**

- The purpose is stated: you and an LLM. Its API is two methods (section 4).
- One routine reads every edit back from text: your typing and the LLM's (section 5).
- Undo has its own section, with your rule (section 9).
- From the independent check: each delete has its own key; every flow is born with a paragraph break; a move's real costs are stated.

**What the tight core removed (revision 4)**

- Eight ops became two (three since `Move`, 2026-12-02). Split, join, remove and replace are compositions.
- The graveyard, the purge entry and the "comeback" bookkeeping. Hidden items never left, so nothing comes back.
- The normalizer and the authority's repairs. Any sequence of items is a valid document.
- Six of seven patch kinds. One routine redraws the touched paragraphs.
- The node tree. Nesting is only an object that owns flows.

**Behaviour that changed with it**

- Pressing Enter inside a deleted sentence counts as new content. So does pasted content. A moved paragraph does not.
- A delete across several paragraphs is one piece. If someone types in any of it, all of it stays struck.
- Formatting applied to text while it is hidden is kept.
- Two indents at the same time give one level, not two.
- Replacing an image's source is a Set, so it does not bring a delete back.
- A join whose upper paragraph was deleted lands on the paragraph above that.

Settled: Word on the server; rebase built now; all formatting shapes represented now, richness
later; a delete that collides becomes a strikethrough; only new content makes it collide; small
code built by composition; the LLM is a co-editor with a very small API; undo covers only your own
parts; a move is one `Move` op of whole paragraphs (your ruling, 2026-12-02). Still my defaults, not contested: code lives in AWB at `src/Client/Editor/` with no AWB
references; first product use is AWB's file preview.

Assumptions: "Similes" means SMILES chemical structures; "DOM" means the document model with its
formatting, shown to the LLM as HTML; desktop browsers first; our own C# Markdown parser, so the
LLM seat can run without a browser; local C# facades for missing browser APIs.

### 2. What W-- gives us

**Typing and control**

| W-- pattern | In W-- | Here |
|---|---|---|
| Browser types; editor reads it back by diff | `HandleTextTyped`, `String.Diff` | Native lane. The same routine reads the LLM's text |
| Catch up before acting | `FixSelection` calls `PickTextChanges` first | Same rule |
| Editor takes the keys that format or restructure | handlers with `ShouldPreventDefault` | Managed lane |
| Typing over a selection is taken over | `HandleDeleteSelectionOnTextInput` | Same |
| A typed transform leaves the caret alone | `skipFixingPoints` | Same |

**Deltas and rebase**

| W-- pattern | In W-- | Here |
|---|---|---|
| Apply, and record the inverse | `TransformDocument`, `ComplementoryTransform` | `Apply` returns the inverse |
| Move a point through a transform | `TransfromPointModel` | `MapPoint` |
| Re-point queued transforms | `FixReferencePoints` in `FlushPendingTransforms` | `Rebase` |
| Transform one transform against another | `TransformTransformModel` | `Rebase`, finished |
| Version counters | `ServerDocumentVersion`, `LoalDocumentVersion` | base version on each batch |
| Edge flag at offset zero | `ZeroOffsetSpecial` | bias on every mapped point |
| Flat list of blocks | block list | flows of items |
| Only dirty nodes redraw | `FlushDirties`, `Update()` | touched paragraphs redraw |

W-- has this skeleton but did not finish it. `TransformTransformModel` throws in all 15 transforms.
The version counters are never compared. Finishing it is the core work here.

**What we change**

| W-- | Here | Why |
|---|---|---|
| 15 transforms | 3 ops | 9 pair cases to get right, not 225 |
| A delete removes | A delete hides | No op destroys content; a delete never moves a position left |
| A paragraph is an object in a list | A paragraph is a break item in a sequence | Split is an Insert; join is a Set |
| One point per transform | A range maps both ends | A range can grow |
| Transform edits model and DOM | Op edits the model; one routine redraws | Runs without a browser, so an LLM seat can use it |
| Empty styled run for "bold, then type" | Pending marks | No zero-width space |
| Inverse saved, no undo chain | One undo chain per seat | Your rule: only your own parts |
| Relative property change (`IncrementValue`) | Left out of version 1 | One less merge case. It can return as a mode of Set |

### 3. Who does what

```mermaid
flowchart TB
  Host["Host app (AWB)<br/>renderers, load and save, transport"]
  Chrome["Chrome<br/>toolbar and popovers"]
  Input["Input<br/>reads typed text, runs commands"]
  Core["Core<br/>model, three ops, rebase, undo"]
  View["View<br/>redraws touched paragraphs"]
  Sync["Sync<br/>my stream and the authority's stream"]
  Formats["Formats<br/>JSON, HTML, Markdown"]
  Host -->|"document JSON"| Formats
  Formats -->|"document model"| Core
  Chrome -->|"commands"| Core
  Input -->|"ops"| Core
  Core -->|"touched ranges"| View
  View -->|"DOM events"| Input
  Core <-->|"ops"| Sync
  Sync <-->|"ops and versions"| Host
```

- **Core** owns the document. Nothing else may change it.
- **View** owns the editing surface's DOM. Only it and the browser's own typing write there.
- **Input** decides who handles an event: the browser, or us.
- **Sync** keeps my uncommitted ops and the authority's committed ones in step.
- **Host** carries messages. It never needs to understand an op.
- An LLM seat is Core, Sync and Formats with no View, Input or Chrome.

### 4. The API: Read and Edit

You edit on screen. An LLM edits through tool calls. Both are **seats** on one document. A seat is
one editing party: it has its own view of the document and its own undo chain.

```mermaid
flowchart TB
  H["You<br/>type in the browser"] --> D1["Paragraph text in the DOM"]
  L["LLM<br/>Read, then Edit"] --> D2["Markdown or HTML text"]
  D1 --> X["Reconcile<br/>the text was A, now it is B"]
  D2 --> X
  X --> O["Insert and Set ops<br/>made on the version that seat saw"]
  O --> A["Authority<br/>makes them current, orders, sends to all"]
```

**The LLM is a slow typist**

- It reads, thinks for seconds or minutes, then edits what it read.
- Its seat keeps the document as the LLM last read it, plus the LLM's own edits since. Ops from other seats are held, not applied, until the next Read.
- An Edit is made on that view. Then it is made current over the held ops and sent, like any late batch (section 8). This is your W-- lesson 2, applied to tool calls.
- So the LLM passes no version number. Its seat remembers what it saw.

**The two methods**

```text
Read  { format, at? }     ->  { text, selection, changed }
Edit  { format, edits }   ->  { changed, unseen }
Edit  { undo: true }      ->  { changed, unseen }

format:  "markdown" or "html"   (Read also takes "json", the saved form)
at:      block numbers, such as "12-20"
edits:   [ { find, replace } ]
```

- **`Read`** brings the seat's view up to date and returns it as text.
  - Each block (paragraph, table, figure) has a number in the margin. The numbers are not part of the text.
  - `selection` is what you have selected, so "rewrite this" works.
  - `changed` lists the blocks other seats changed since this seat's last Read. The LLM then knows which parts of its memory are stale.
  - `at` returns only those blocks, for a long document.
  - A Read moves the whole view, also with `at`. So after a partial Read, the LLM reads a block named in `changed` again before it quotes from it.
- **`Edit`** changes the document by exact find and replace.
  - `find` is a quote from the text the LLM was shown. It must match exactly once. `replace` is the new text. An empty `replace` deletes.
  - An empty `find` means the whole document. That fills an empty document.
  - Edits apply in order, each to the text the one before it left. All edits of one call are one batch, so one undo step.
  - `unseen` lists the blocks where changes by others are waiting that the LLM has not seen. It can Read them.
  - `undo: true` takes back this seat's newest edit (section 9).
- This is the shape of the file tools LLMs already use well: read, then exact find and replace.

**Markdown, or the DOM**

- `markdown`: clean Markdown with our extensions (equations, SMILES, tables). It shows what Markdown can say, plus `<del>` around a struck piece.
- `html`: everything. Every property has an HTML form in its spec row. I read your "DOM" as the document model with all its formatting, and this is how the LLM sees it. Correct me if you meant something else.
- `json`: the saved form, for the host. A `Session` is opened on it, and `Read` in `json` saves it and feeds the Word converter. It is not an edit format, and it is not offered to the LLM.

**Every co-editing case, with two methods**

| The LLM wants to | It does |
|---|---|
| Read the text | `Read` in `markdown` |
| Read the formatting too | `Read` in `html` |
| Insert, delete or rewrite text | `Edit`: quote the old text, give the new |
| Bold, heading, list, link | Writes it that way in `replace` |
| Colour, alignment, a merged cell | The same, in `html` |
| Change one table cell or one formula | Edits that part of the text. Only the changed cell or characters become ops |
| Add an equation, a structure, an image, a table | Writes it in `replace` |
| Move a block | Removes it in one edit and adds it in another, in one call |
| Accept a struck piece | Deletes it |
| Keep a struck piece | Removes the `<del>` around it |
| Propose a delete instead of doing it | Wraps the text in `<del>`. It lands struck, for you to settle |
| Take back its own edit | `Edit` with `undo` |
| See what you changed | `Read`: `changed` names the blocks |
| Work on what you selected | `Read`: `selection` |
| Edit while you are typing | Nothing special. Its edit is made current |
| Retry after a lost answer | The host repeats the call with the same id. The seat answers again without editing twice |

**How an Edit becomes ops**

1. Write the seat's view as text in that format. Call it A.
2. Apply the find and replace pairs to A. Call it B.
3. Read A and B back with the same reader, and compare the two lists of items.
4. Replay the differences on the view as `Insert` and `Set` ops. That is one batch.
5. Make the batch current over the held ops, and send it.

- **Why read A back, instead of using the model:** what the format cannot show is missing from both A and B, so it cancels out. A Markdown edit cannot wipe a colour it never saw.
- **New text continues what the format cannot show.** In a replacement it takes those properties from the text it replaces. In a plain insertion, from the text before it. So a red word rewritten through Markdown stays red. A colour another seat puts on the replaced words at the same time is dropped.
- **Objects that stay are compared inside.** A table is matched to the table. Its columns are compared as a list, then its rows, then the cells that remain. So a removed row or column is one hide. A formula is compared by characters.
- **The comparison:** trim what is equal at both ends, then compare the middle word by word. Typing stays exact to the character. A rewrite becomes clean word-sized ops.
- **A replacement** inserts the new text first, then hides the old text after it.
- If A does not read back as exactly the view's items, the two are lined up by the same comparison first. A test per format keeps that an identity.

**Errors are only about the quote**

- `not_found`: the answer carries the nearest text and its block number.
- `found_twice`: the answer carries the block numbers. The LLM quotes more.
- A merge is never an error. Between two Reads, nothing you type can make an LLM edit fail.

**Worked example.** Version 10 is one paragraph, "Hello big world". Its break is item 0. "big" is
items 7 to 9, and "world" is 11 to 15.

```mermaid
sequenceDiagram
  participant Y as You
  participant S as Authority
  participant T as LLM seat
  participant L as LLM
  L->>T: Read markdown
  T-->>L: text of v10
  Y->>S: type "very ", then bold "world"
  S-->>T: v11 and v12, held
  L->>T: Edit, find "big", replace "small"
  Note over T: ops made on v10, then made current
  T->>S: batch, base v12
  S-->>Y: v13, "small" is in and "big" is hidden
  T-->>L: changed block 1, unseen block 1
```

- The seat makes the ops on its view, version 10: `Insert` "small" at 7, then `Set deleted:e1` from 12 up to 15.
- You typed "very " before "big": v11 is `Insert` at 7. You bolded "world": v12 is `Set` bold from 16 up to 21.
- Over v11: two inserts at 7. The committed one sits first, so "small" moves to 12. The hide moves to 17 up to 20.
- Over v12: 12 is not inside the bold range, so "small" is not bold. Nothing else changes.
- Committed as v13. Everyone has "Hello very small **world**". The LLM never saw "very " or the bold, and nothing was lost or refused.
- Had you deleted the sentence instead, "small" would land inside your delete. The sentence would come back struck, with the fix in it.

**Where the seat runs**

- The editor offers `Read` and `Edit` on a `Session`. It knows nothing about LLMs. The host turns the two methods into LLM tools.
- **Main path:** the seat is a `Session` with no DOM, beside the authority on .NET. So Core must compile for .NET (section 15).
- **Fallback:** the seat runs in the owner's browser tab, and the host calls it over its socket. AWB drives Mini Apps this way today. Cost: the LLM can edit only while that tab is open.
- One seat per LLM conversation. A sub-agent gets a seat of its own.
- The host closes an LLM seat when its conversation ends, or after it has been idle for a while. A seat opened again starts from the current document.

**Later, as parameters, not methods**

- `suggest` on Edit: its inserts and deletes arrive as proposals, for you to Accept or Keep.
- `at` on one edit: replace a whole block without quoting it.
- An `outline` format, for very long documents.
- Who wrote what, shown in the Read text.

### 5. Input: one routine, two lanes

**A surface is two functions:** write the document as text, and read text back as items. There are
three surfaces: a paragraph's text in the DOM, Markdown, and HTML.

**`Reconcile(before, after)`** turns "the text was A, now it is B" into ops (section 4, "How an
Edit becomes ops"). Your typing and the LLM's edits both go through it.

```mermaid
flowchart TB
  E["Key, input or paste event"] --> C["Catch up first<br/>read back any typed text"]
  C --> Q{"Only characters<br/>in one paragraph?"}
  Q -->|"yes"| N["Native lane<br/>the browser changes the text"]
  N --> R["Reconcile<br/>the paragraph's text, before and now"]
  R --> O["Insert and hide ops<br/>the DOM already matches"]
  Q -->|"no"| M["Managed lane<br/>cancel the event, run a command"]
  M --> P["Ops applied<br/>touched paragraphs redrawn"]
```

**Native lane (characters).**

- The browser inserts or deletes characters inside one paragraph. We do not cancel it.
- Then we reconcile the paragraph's DOM text with the model's visible text. A scan from both ends finds the changed middle. This is W--'s `String.Diff`.
- Added text becomes an `Insert`. Removed text becomes a hide. The DOM already matches, so the view only checks.
- The ops leave the local caret alone. The browser already moved it.
- It covers typing, IME, autocorrect, spell-check replacement and dictation with one path.
- Typing in a row is joined into one `Insert`, so batches stay small.

**Managed lane (everything else).** We cancel the event and run a command:

- Formatting keys and toolbar actions.
- Enter, Tab, Backspace or Delete at a paragraph edge or next to an object.
- Paste, cut, drop, undo, redo.
- Typing over a selection that is more than text in one paragraph.
- Typing when pending marks are set. We insert the styled text ourselves.

**Rules that keep the two lanes safe**

- **One invariant: the model and the DOM differ only by typed text not yet read back.**
- **Catch up before acting.** Before any command, any remote op or any selection read, unread typed text is read back first. (W--: every handler starts with `FixSelection`.)
- **The browser may only change characters in one paragraph.** A MutationObserver sees anything else and redraws that paragraph from the model.
- **The seat holds remote ops during IME composition.** Neither the model nor the DOM changes. When composition ends we read back, then apply what was held. It is the same hold the LLM seat uses between Reads.
- **Spaces are real spaces.** The surface uses `white-space: pre-wrap`.
- **Input rules run after the character lands.** `* ` then becomes a bullet as a second, managed batch.
- Browser-made formatting (its own bold, its own drag of rich content) is always cancelled.

### 6. The document model

```mermaid
flowchart TB
  D["Document"] --> F["Body flow<br/>a sequence of items"]
  F --> C["Characters<br/>each with properties"]
  F --> B["Breaks<br/>start a paragraph, hold its properties"]
  F --> O["Objects<br/>equation, image, table"]
  O --> F2["Flows the object owns<br/>table cells, equation source"]
```

- **Flow:** a sequence of items. It has a path, such as `b` for the body.
- **Item:** a character, a break or an object. Every item has a property bag.
- **Break:** starts a paragraph and holds its properties: type, alignment, list, level, quote.
- **Every flow is born with one break.** Nobody inserts it, so two seats cannot add it twice. No command hides it. So a paragraph property always has a home, even in an empty cell.
- **Object:** has an id and a type. It may own flows. A table owns its rows and columns. An equation owns its source text.
- **Path:** an owned flow is named through its owners: `b/t1/r3/c2` is the cell of row `r3` and column `c2` in table `t1`. A flow is **inside** every object named in its path. Paths never change: an object keeps its id when it moves.
- **Position:** `(flow path, offset)`. Offsets count every item, hidden ones too. A bias says which side it sticks to.
- **Selection:** one range, anchor and head, in one flow. An object is selected as a range of one item.
- **Hidden items:** each delete has its own key, `deleted:<id>`. An item with one stays in its flow; the view and the writers skip it. Two deletes over the same text are two keys.
- **Struck items:** `struck:<id>` beside `deleted:<id>` shows the item again, struck through and tinted. **Accept** deletes the piece again. **Keep** clears the `deleted` keys that are struck. This is not the Strikethrough button.
- **Any sequence is a valid document.** A renderer skips what it does not know. If a first break is ever hidden, the text before the next break draws as a plain paragraph. So there is no normalizer and nothing to repair.
- **Pending marks:** Bold with no text selected changes nothing in the document. The editor remembers it; the next typed text takes it.
- **Who did it:** every batch names its seat, and the user behind it. Stamping items with who added or deleted them is one more property, later.
- **Unknown content survives:** unknown properties are kept. A `raw` object keeps a fragment in its source format.
- **Saved form:** versioned JSON: each flow as runs of items with their properties. It is the only lossless format, and what the server reads.

**Specs are data, not classes**

| Spec | One row says |
|---|---|
| Property | its key; which items take it; whether typing at its end continues it; whether it hides the item; which partner it gains when it meets new content; its HTML and Markdown form |
| Object | its type; the flows it owns; who draws it; its HTML and Markdown form |
| Command | a name, and a function from (document, selection) to a list of ops |

`Model/` and `Ops/` never name a property or an object type. They ask the spec. An Insert's inverse
asks it for "the property that hides".

**The six formatting shapes are all one op, `Set`**

| Shape | Lives on | In version 1 | Later, one more row |
|---|---|---|---|
| Toggle mark | characters | bold, italic, underline, strike, code, sub, super | small caps |
| Value mark | characters | colour, highlight | font, size, language |
| Object mark | any item | link, `deleted:<id>`, `struck:<id>` | comment, suggested change, who added what |
| Item property | a break or an object | paragraph type, alignment, list, level, quote, image width | spacing, borders, shading |
| Named style | a break or characters | slot only: `style` names a style record | themes, custom styles |
| Document record | the document | style records, list definitions | page setup, numbering |

- The document is itself one object in a root flow. So a document record is a `Set` like any other.
- An object mark carries its own key (`comment:17`). Two comments on the same text are two keys, so they stack. Two deletes stack the same way.
- What you see is layered, as in Word: document defaults, then named style, then item properties, then marks.
- Version 1 ships at least one of each shape end to end, with co-editing tests.

### 7. The three ops

| Op | Does | Its inverse |
|---|---|---|
| `Insert(flow, at, items)` | Adds items at a position | A `Set` that hides those items |
| `Set(flow, from, to, key, value)` | Sets one property on a range of items | `Set`s that put the old values back |
| `Move(flow, start, end, target)` | Moves whole paragraphs to just before `target` | A `Move` that puts them back |

All are plain JSON. Each has three abilities:

- **`Apply`**: change the model, return the inverse.
- **`MapPoint(point, bias)`**: where a position lands after this op. Insert moves a point only to the right. Move takes the points in its paragraphs along, and shifts those between, either way.
- **`Rebase(over, first)`**: this op, made current against an op it had not seen. `first` says whether this op comes first in the final order. It returns one or more ops.

**What rebase is given:** the two ops, the seat of each, which one comes first, and whether either
is an undo. A `Set` that hides also lists the objects in its range. So rebase never looks at the
document.

**Author always means the seat, not the user.** Two seats of one user, such as you and your LLM,
are two authors.

**All of rebase**

| This op | Over an Insert | Over a Set | Over a Move |
|---|---|---|---|
| Insert | Moves right if the other is before it. Same spot: the first one sits first. | Strictly inside the range: the new items take the value. | Goes where the move took its spot. |
| Set | Its ends move right. An insert strictly inside makes the range grow. | Same key and overlapping: the later one stays on top. The earlier one goes underneath there. Otherwise no change. | Follows its items; it may become two Sets. |
| Move | Its ends and target move right. An insert inside the paragraphs moves with them. | No change. | Same paragraph: the first committed wins; the other is taken back. Otherwise it follows the paragraphs it names. |

**Underneath** means: it does not show on the overlap, and the later Set's inverse puts it back.

- At the authority this needs no work. The later op is applied later, and its inverse records what was there.
- At a seat, a committed Set can arrive under my uncommitted one. Its value on the overlap goes into my inverse, not into the document.
- An undo's Set always goes underneath another seat's Set (section 9).

**The one extra rule: a property may say what it gains when it meets new content.**

- A `Set` and an `Insert` from different seats "meet" when the insert lands strictly inside the Set's range, or in a flow inside an object in that range.
- The spec of the Set's property may then name a partner to set over the same range. For `deleted:<id>` the partner is `struck:<id>`. No other property has one.
- Both sides do it, so both end the same. Each rebased result gains `Set struck:<id>` over the grown range. The new items are in that range, so they are struck too.
- `struck` only ever turns on. So a third seat typing late cannot double anything. It also never fights with Keep, Accept or undo, because those change `deleted`.
- **Objects.** A range that grows over an inserted object adds it to the Set's list.

That is your rule. A delete, made current over content it did not see, gains a strikethrough.

**Hidden, struck, live**

- **Hidden:** the item has a `deleted:<id>` with no `struck:<id>` beside it.
- **Struck:** it is not hidden, and it has a `deleted:<id>` with `struck:<id>`.
- **Live:** it has no `deleted` key.

**Why one key per delete.** With one shared key, a delete could not tell its own hidden items from
older ones. The independent check found two wrong results. With a key each:

- An older deleted word inside a struck sentence stays hidden. Keep does not bring it back.
- Undoing my delete never shows what you deleted.

**Everything else is composition**

| Action | Composed of |
|---|---|
| Type text | `Insert` |
| Delete, Backspace | `Set deleted:<id>` |
| Type over a selection | `Insert`, then `Set deleted:<id>` |
| Enter | `Insert` a break. It continues a list, not a heading or bold |
| Join two paragraphs | `Set deleted:<id>` on the break |
| Bold, colour, link | `Set` |
| Heading, alignment, list, indent | `Set` on the paragraph's break |
| Insert an equation, image or table | `Insert` an object, with its flows |
| Add a row or column | `Insert` one item in the table's rows or columns |
| Delete a row or column | `Set deleted:<id>` on that item |
| Move a block | One `Move`, whole paragraphs only (not a composition) |
| Paste | `Insert` what the HTML reader produced |
| Accept a struck piece | An ordinary delete of it |
| Keep a struck piece | Clear the `deleted` keys that are struck |
| Undo | The inverse, made current, sent as a new batch |

- **Batch:** an id, its seat, the user behind it, the base version, ops, selection before and after, and origin (typed, command, edit, undo).
- **A batch is rebased op by op.** The other op is carried across each of my ops in turn, so my next op meets it in the right shape. The authority and the seat do this the same way.

### 8. Making an op current

W-- re-points each queued transform through the transforms applied before it. Co-editing is the
same idea with a second stream.

- **Authority:** one place that puts all committed batches in one order. Each gets a version number.
- **Seat:** holds the last version it has, and its own uncommitted batches. One batch is in flight at a time. Later edits wait in a buffer.

Three rules:

1. **At the authority.** A batch made on version 10 arrives when the document is at 12. It is rebased over 11, then over 12, as the later op. It is committed as 13 and sent to everyone. It is never refused for being late.
2. **At a seat.** An incoming committed batch is rebased over my uncommitted ones, as the earlier op. Then it is applied, or held if the seat is holding. My uncommitted ones are rebased over it, so they stay current.
3. **Ties go by stream, never by arrival.** The committed stream ranks first.

**The ack carries no content.** The seat has already rebased its own batch over the same
committed batches, the same way.

```mermaid
sequenceDiagram
  participant A as Editor A
  participant S as Authority
  participant B as Editor B, offline
  A->>S: bold "big world", base v10
  S-->>A: committed as v11
  A->>S: Enter after "Hello", base v11
  S-->>A: committed as v12
  B->>S: type "blue " at 11, base v10
  Note over S: rebase over v11, then over v12
  S-->>B: v11 and v12, then ack as v13
  S-->>A: v13 is bold "blue " at 12
```

**The same example, step by step.** At version 10 the body is one paragraph, "Hello big world".
Its break is item 0. So "Hello" is items 1 to 5, and "world" starts at 11.

- v11: A bolds "big world": `Set` bold from 7 up to 16.
- v12: A presses Enter after "Hello": `Insert` a break at 6.
- B was offline since v10 and typed "blue " before "world": `Insert` at 11.

Making B's op current:

1. Over v11: 11 is strictly inside 7 to 16, so the new text takes bold. Still at 11.
2. Over v12: a break went in at 6, before 11. The insert moves to 12.
3. Committed as v13: `Insert` bold "blue " at 12.

On B's screen the same thing happens from the other side. v11's range grows to 7 up to 21, around
B's text. v12's break goes in at 6 as sent. Both editors end with two paragraphs: "Hello" and
" **big blue world**".

**The order law.** Take a document and two streams made on it. Apply them in any order that keeps
each stream's own order, rebasing each op over the other stream's ops already applied. The result
is always the same document, and the redrawn DOM equals a fresh render of it.

- More than two seats still means two streams at each place: mine, and what the authority has committed.
- So we need only the two-stream law. We avoid the three-way law that broke many peer-to-peer designs.
- An LLM seat is the same law with a long delay. It holds what it receives, then catches up.
- It is tested by fuzz: random documents, random streams up to 500 ops, random orderings.

Why this is tractable: only Insert and Move shift positions, and a Move only whole paragraphs. A Set never shifts a
position. Nothing is ever removed.

### 9. Undo

W-- saves a `ComplementoryTransform` with each transform but never chains them. Here the chain is
built, with your rule: a seat undoes only its own parts.

- **Applying an op returns its inverse.** For an `Insert`: a `Set` that hides those items, under a new delete id. For a `Set`: `Set`s that put the old values back. An inverse never inserts and never removes.
- **The inverse holds what is underneath.** That includes a committed Set that arrived under my uncommitted one (section 7). So undoing my colour shows the colour it covered.
- **One chain per seat.** It holds the inverses of that seat's own batches only. Other seats' batches never enter it. You have a chain. The LLM has its own.
- **Undo is the newest inverse, made current, sent as a new batch marked as an undo.** Its own inverse goes on the redo chain.
- **An undo gives way.** Where another seat has set the same property since, the undo's Set goes underneath it. This holds everywhere the undo is rebased: over what the seat has seen, over what it is holding, and at the authority. So it also holds inside the delay.
- Over the seat's own later ops, only positions move.
- Typing in a row is one undo step. One `Edit` call is one step.

| I undo | Another seat, since then | Result |
|---|---|---|
| my typing | nothing | My text is hidden. Redo shows the same items again. |
| my typing | typed inside my text | The piece is left struck, with their text in it. Accept or Keep. |
| my typing | bolded my text | My text is hidden. |
| my bold | coloured the same text | Bold goes. Their colour stays. |
| my colour | set another colour on part of it | Mine goes where theirs is not. Theirs stays. |
| my colour | had coloured part of it just before; mine went on top | Mine goes. Theirs shows again. |
| my delete | typed inside it, so it is struck | It comes back live, with their text. The same as Keep. |
| my delete | deleted part of it too | My part comes back. Their part stays hidden. |
| my Enter | typed in the new paragraph | The paragraphs join again. Their text stays. |

- **You cannot undo the LLM's edit, and it cannot undo yours.** To take back an LLM edit, ask it: it calls `Edit` with `undo`. A host may also offer a button that calls the LLM seat's own undo.
- Known corner: if B undoes a colour that had covered A's colour, A's colour returns there as B's doing. A's own undo then leaves it.
- Known corner: A deletes, B presses Keep, A undoes (it gives way), then B undoes the Keep. The text ends struck.

### 10. Merge rules

Four rules. They are the whole merge.

1. **A delete never removes content its author did not see.** If someone inserted content inside what is being deleted, all of it stays, struck through, with the new content in it. Anyone can then accept the delete or keep the content.
   - New content is anything an Insert adds: typed or pasted text, a paragraph break, an object.
   - Formatting is a Set. It does not count; the delete goes through. (Your decision, 2026-12-02.)
2. **A format covers what its author selected, plus what others insert inside it at the same time.**
3. **Same property, two values: the later one wins on the overlap.** Different properties never conflict.
4. **Same spot, two inserts: both stay.** The committed one sits first.

"Later" always means later in the authority's order. Every row below follows from these four.
None has code of its own.

**Text**

| One seat | Another, at the same time | Result |
|---|---|---|
| Types inside a sentence | Deletes that sentence | Sentence stays, struck through, with the typed text in it. |
| Types at the edge of a sentence | Deletes that sentence | Sentence goes. Typed text stays. |
| Presses Enter inside a sentence | Deletes that sentence | It stays, struck through, in two paragraphs. |
| Deletes a range | Deletes an overlapping range | Both ranges are hidden. |
| Deletes a sentence | Deletes a word in it and types there | Sentence stays struck, with the typed text. The deleted word stays hidden. |
| Deletes a sentence that holds an older deleted word | Types in the sentence | Sentence stays struck. The older word stays hidden, also after Keep. |
| Types at a spot | Types at the same spot | Both stay. Committed one first. |

**Formatting**

| One seat | Another, at the same time | Result |
|---|---|---|
| Bolds a range | Types inside it | New text is bold. |
| Bolds a range | Types at its edge | New text keeps the look it was typed with. |
| Bolds a range | Deletes part of it | The rest is bold. The hidden part is too, if it ever returns. |
| Bold | Italic, overlapping | Both. |
| Bold on | Bold off, overlapping | Later wins on the overlap only. |
| Comment 1 | Comment 2, overlapping | Both. Two keys. |
| Align left | Align right | Later wins. |
| Indent | Indent | One level. Later wins. |
| Makes it a heading | Edits its text | Both. |
| Centres an empty cell | Makes the same cell a bullet | One paragraph, centred and bulleted. |

**Structure**

| One seat | Another, at the same time | Result |
|---|---|---|
| Splits a paragraph | Formats across the split | The format covers both halves. |
| Joins two paragraphs | Types in the second | Text is in the joined paragraph. |
| Joins two paragraphs | Inserts a paragraph between them | The second joins onto the new one. |
| Deletes a paragraph, row, column or table | Types or pastes inside it | It stays, struck through, with the new content. |
| Deletes a paragraph | Only formats it | It goes. |
| Deletes an equation | Edits its formula | It stays, struck through, with the new formula. |
| Deletes across several paragraphs | Types in one of them | All of what was deleted stays, struck through. |
| Accepts a struck piece | Keeps it | It is hidden. If the accept is undone, it is live. |
| Accepts a struck piece | Types inside it | It stays struck. |
| Deletes a paragraph | Joins the next one into it | The next one's text joins the paragraph above. |
| Moves a paragraph | Types in it | The text moves with the paragraph. |
| Moves a paragraph | Formats or deletes inside it | It moves with the paragraph. |
| Moves a paragraph | Moves the same paragraph | The first committed move wins. The other seat's move is taken back. |
| Inserts a table row | Deletes a column | That column is hidden in the new row too. |
| Inserts a table row and types in it | Deletes that cell's column | The column stays, struck through, with the text. |
| Inserts a table row | Inserts a column | The crossing cell is simply there. |

How this compares. Insert inside a formatted range: ProseMirror, CKEditor and Peritext format it,
as we do; Quill and Etherpad do not. Keeping deleted items as hidden markers is the TTF approach,
and Yjs hides rather than removes. Paragraph properties on a break item is Quill's model. Showing
a collided delete as a strikethrough is your rule. No editor we studied does it.

### 11. Long delays

The LLM is the long-delay case every time: it reads, thinks for a minute, then edits.

- **Join before sending.** A minute of typing is a few ops, not hundreds.
- **Cost.** Rebasing L local ops over R remote ops is L times R pair checks. Each is a few number compares.
- **Safe resend.** Every batch has an id. The authority ignores a batch it already committed and repeats the ack.
- **A session** lasts while any seat is open. The host closes an idle LLM seat, so a session does end. The authority keeps every batch of the session. So a seat of this session can always be made current, however late.
- **Hidden items** stay for the life of a session. A new session starts from the saved document without them. So version 1 has no purge protocol.
- **Back after the session ended.** No silent merge. The seat's unsent edits are kept as a local copy, it reloads, and the user brings them over.
- **Snapshots.** The authority saves the document plus the tail of batches after it.

### 12. The view: redrawing the browser DOM

- **A paragraph is one block element.** It runs from one visible break to the next. A flow is a flat list of them.
- **One routine: redraw the touched paragraphs.** Local, remote, undo and redo all use it. It builds the element from the model and swaps it in.
- **Typed text is the exception.** The DOM already matches. The view checks it and redraws only if it does not.
- **One element and one text node per run of equal properties.** So DOM offset to model offset is a short walk, as in W--.
- **Lists and quotes are flat in the editing DOM.** A list item is a block with a level; CSS draws the marker and the indent. Nested `<ul>` exists only in exported HTML.
- **Objects are islands:** `contenteditable=false`, drawn by their spec. Their element is kept by id across redraws. An object that owns flows draws them with the same routine.
- **Hidden items are not in the DOM.** One function maps visible offsets to model offsets.
- **After a redraw the selection is set again from the model.** If your caret was in text someone else hid, it moves to the nearest visible spot.
- **Decorations** are drawn by the view and are not in the document: cell selection, other seats' carets. A struck piece is not one: it is in the document, so everyone sees the same strike.
- **The editing surface is not a Razor skin.** NScript bindings add marker spans and `<template>` anchors, which would corrupt it.

### 13. Formats

```mermaid
flowchart TB
  JSON["Editor JSON<br/>lossless, the saved form"] <--> M["Document model"]
  M <--> HTML["HTML and clipboard"]
  M <--> MD["Markdown + extensions"]
  JSON <--> SRV["Server<br/>Word and other formats"]
```

- **In Core:** JSON, HTML and Markdown. Paste reuses the HTML reader. `Read` and `Edit` use the same readers and writers.
- **On the server:** Word, both ways, through the JSON. Your existing assets do the conversion.
- The JSON keeps what Word needs: lists as id plus level, table spans, named styles, LaTeX for equations, SMILES strings, struck pieces.
- **A flat model is close to both targets.** Markdown is lines with prefixes. Word is paragraphs with list properties.
- **Reader and writer** each return a diagnostics list. That list is the loss report.
- **Each spec row brings its own format rule.** A rule may decline; the next one tries.
- **Fallback when a format cannot say something:** native form, then a degraded form, then raw HTML, then drop and report.
- **Core has no DOM types.** Readers walk a small `IMarkupNode` tree. The browser adapter wraps `DOMParser`. A .NET host supplies its own HTML parser behind the same interface.
- **The HTML reader only builds known items.** Pasted HTML is never put in the page, so the editor needs no sanitizer library.

| Content | Markdown | HTML |
|---|---|---|
| Equation | `$x$`, `$$x$$` | MathML + source |
| SMILES | ` ```smiles ` fence | figure + `data-smiles` |
| Table, simple | pipe table | `<table>` |
| Table, merged cells | HTML table | `<table>` |
| Underline, colour | not shown to the LLM; inline HTML in an exported file | tags and style |
| Struck piece | `<del>` | `<del>` |
| List | markers, indent | nested `<ul>`/`<ol>` |

### 14. Plug-ins: equations, SMILES, tables

A plug-in registers rows: property specs, object specs, commands, key bindings, input rules and
toolbar items. W-- did this with three dictionaries and an event-handler list.

- **Equation** (object, inline or alone in its paragraph). It owns one flow: its LaTeX source. Drawn by the host's `IIslandRenderer` for its type (KaTeX on the demo page). Click or Enter opens a popover with a source box and live preview. Edits to the source are ordinary `Insert` and `Set` ops, so they merge like text. The LLM edits the same source through `$…$`.
- **SMILES** (object). It owns its source flow the same way. Drawn the same way (smiles-drawer on the demo page).
- **Image** (object). Properties: `src`, `alt`, `width`. `src` takes a data URL or a same-origin path. Upload (an image store) is slice 7.
- **Table** (object, always alone in its paragraph). It owns one flow, `b/<t>`, which holds one small object per row
  and per column.
  - **A cell is the flow named by its row and its column:** `b/<t>/<row>/<col>`. It is made by the first edit in it;
    until then it reads as empty. So the grid is always a rectangle, and nothing needs repair.
  - A cell is inside its table, its row and its column. So typing in it meets a delete of any of the three.
  - Adding a row or a column is one `Insert`. Deleting one is one `Set deleted:<id>`.
  - Cell properties (span, shading) live on the row, keyed by column. Merge and split are slice 7.
  - Commands: insert and delete row or column, Tab to the next cell. Deleting the last visible row or column deletes
    the table.
  - Cell selection is the plug-in's own state, drawn as a decoration.
  - This is still the least proven part. Merged cells under co-editing need their own scripted tests.

Renderers are services the host passes in (`EditorControl.Mount(host, session, renderers)`). The editor never
references KaTeX or smiles-drawer.

### 15. Projects, and how it stays small

```text
src/Client/Editor/
  Editor.Core/      no DOM, no Sunlight UI; also compiled for .NET
    Model/ Ops/ Specs/ Commands/ Surface/ Sync/ Formats/
  Editor.Control/   DOM only
    Dom/ (facades)  View/  Input/
  Tests/Editor.UnitTests (+ Runner)      NScript, in the browser
  Tests/Editor.Core.NetTests             same Core sources on .NET
  Editor.Demo/       demo page: two editors, an LLM seat console and an in-page authority
                    (src/Server/StaticContent/editor-demo.html; left out of a Release publish)
```

**Rules that keep it small**

- **Three ops.** `Move` was the third, with your sign-off (2026-12-02). A fourth needs it too.
- **Two methods to read or change a document.** Save, export and the LLM all go through `Read` and `Edit`.
- **One routine from text to ops.** Your typing and the LLM's edits share `Reconcile`.
- **No names in the core.** `Model/` and `Ops/` never test for a property or an object type. A difference in behaviour is a field in a spec row.
- **A feature is rows plus commands.** No class per mark, per block type or per command.
- **No normalizer.** If a state can be reached, it must render.
- **One redraw routine.**
- **No third-party JS in the editor.** Renderers and the toolbar come from the host. The demo has a plain toolbar of its own.
- **When a rule needs "except when", change the model, not the rule.**

**Targets.** These were my estimates from the design. The measured columns are code lines (no blanks or `//`
comments), as `scripts/editor/line-counts.ps1` prints them. Core's stop line was 4,344 after slice 6 and 4,950 for
slice 7 (merge and split, and the layout-keeping save; the final review's fixes went to 4,970). Core is 4,961 after slice 7.

| Part | Target, lines of C# | After slice 6 | After slice 7 |
|---|---|---|---|
| `Model/` + `Ops/` (flows, the three ops, rebase) | 600 | 728 | 737 |
| `Surface/` (reconcile and its comparison) | 300 | 431 | 533 |
| Rest of Core without `Formats/` (specs, commands, undo, sync) | 900 | 1,573 | 1,645 |
| `Editor.Control` (view, input; facades not counted) | 1,500 | 1,098 | 1,161 |
| `Formats/` (JSON, HTML, Markdown, layout) | 1,500 | 1,565 | 2,046 |

The demo bundle is 444.6 KiB after slice 7.

- **Layering:** Control references Core. Core references nothing of ours. Neither references AWB.
- **`Sync/` has no transport.** `Session` and `Authority` take and return messages. The demo wires them in one page. A server wires them to a socket.
- **A seat is a `Session`.** `EditorControl` mounts one on an element: that is your seat. An LLM seat is a `Session` with no DOM and the hold switched on.
- **Public surface:** `Session` (`Read`, `Edit`, `Execute(command)`, `Receive` and `Ack` for the wire, `Changed`) and
  `EditorControl` (`Mount` with the host's island renderers). A `Session` is opened on a JSON document. Save and
  export are a `Read`.
- **Why Core also targets .NET:** the authority, the LLM seats and the Word converter then use the same model and rebase code. It also gives fast tests without a browser.
- **If that does not work:** the authority only orders batches and still never refuses a late one. Every seat rebases a late batch the same way, from the same history. LLM seats run in the owner's browser tab. The first seat of a new session strips the hidden items. Cost: the server holds no document, so a seat uploads the JSON for snapshots and Word, and the LLM can edit only while that tab is open.
- **Facades to write** in `Dom/` with `[ImportedType]`: Selection, Range, InputEvent, CompositionEvent, MutationObserver, DOMParser, `Intl.Segmenter`, clipboard events. NScript's `Selection` is an empty class today.
- **No `yield`:** the caret iterator is a cursor class. **No generic `Dictionary<K,V>`:** flow and spec maps sit behind one small type with an NScript and a .NET body.
- **Structs act like classes:** positions are immutable classes. **C# 8 only.**

### 16. Build order

Each slice ends on the demo page, tested by hand before tests are written.

1. **Type in two editors.** Flows, both ops, rebase. Paragraphs, bold, delete, struck pieces. Native and managed lanes over the one reconcile routine. The redraw routine. Undo chains. `Session` and `Authority` in one page, with a delay slider and an offline switch. Core compiled for .NET.
   **Done:** by hand, both editors agree after typing with a 2 s delay and after one is offline for a minute; a sentence deleted in one while the other types in it is struck in both, and Accept and Keep work; each editor undoes only its own edits; the order-law fuzz passes in the browser and on .NET; the patch law holds; CI prints the line counts.
2. **An LLM seat.** A third seat on the demo page with no editor: a console with a Read box, a find-and-replace form and an Undo button. Markdown for paragraphs, headings and bold. The hold switch.
   **Done:** by hand, Read on the console, type in an editor for a minute, then Edit from the console: both land; a wrong quote is refused with the nearest text; the console's Undo takes back only the console's edit; the LLM-lane tests pass on .NET.
3. **Every formatting shape.** One sample of each shape as spec rows. Lists, headings, quotes, links. Objects with owned flows (a note, an inline island). Move as one op, whole paragraphs.
   **Done:** every row of the merge table and the undo table passes as a scripted test, and by hand wherever the demo page can make it (rows for tables wait for slice 6, paste for slice 4); no new rule in `Model/` or `Ops/` beyond `Move` and one for owned flows: deleting an object while someone edits inside it shows the object struck.
4. **Formats and real-world input.** HTML reader and writer, clipboard, full Markdown, input rules, IME checks.
   **Done:** golden round trips pass; `Read` in `html` then an `Edit` changes a colour; paste from Word and from a web page lands clean; a Japanese IME composes correctly on desktop while a remote op arrives.
   **Status:** built. Two checks still wait on you: the Word half needs a real Word sample (golden G3), and the
   desktop IME rows need a real Japanese IME.
5. **Equation, SMILES, image.** Island carets: the caret beside and inside an object (a known limit until then).
   **Done:** insert and edit each, on screen and through `Edit`; one undo step each; `$…$` and the `smiles` fence round-trip.
6. **Tables.**
   **Done:** insert, Tab, add and delete rows and columns; an `Edit` that changes one cell touches only that cell; two seats editing one table always end with the same grid.
   **Status:** built. Merge and split moved to slice 7 (your Open decision 2: they were the first cut when the size
   stop came close). Markdown writes a table as a pipe table; HTML writes a loss line `table`.
7. **Server and AWB.** Authority and LLM seats behind AWB's socket. `Read` and `Edit` offered to the chat agent as two tools. JSON handed to the Word converter. Editor mounted in the file preview.
   Also table merge and split, moved from slice 6: one `Set` of `span:<col>` on the anchor's row, refused while a
   covered cell holds text; the view draws `colspan`/`rowspan`; Markdown writes covered cells empty with a loss line.
   **Done:** you and the chat agent co-edit a workspace file; two browsers co-edit it; a Word export opens in Word; two seats merging and splitting one table end with the same grid.
   **Status:** built. Your rulings: a save keeps the file's own layout; Word is a JSON hand-off only (no converter yet,
   so "opens in Word" is not shown).
   - **Server:** `EditorDocGrain` (one per workspace and path) holds the authority and the LLM seats. `/rpc`
     `Editor.Open` / `Submit` and the topic `conversation.editor` carry batches. The chat agent gets `ReadDocument` and
     `EditDocument`. `EditDocument` stays inside the project's agent working folder. The editor opens no path with a dot
     segment. A save is hash-checked: a temp file, then `os.replace`. Leaving Edit mode keeps unsent text as "Not saved".
   - **Keep the layout:** a block you did not edit keeps its bytes and its line ending. A block whose Markdown does not
     come back exactly is locked: the first Backspace or Delete picks it, the second deletes it; typing, paste and cut
     over it are refused; a selection that ends at a locked block (a triple-click on the paragraph above it) is
     trimmed off the block. A save whose text does not read back as the editor's Markdown is refused, never rewritten.
   - **Merge and split:** one `Set` of `span:<col>` each; refused while a covered cell holds text.
   - **Proof:** a two-tab E2E (`EditorCoEditE2ETests`), grain and RPC tests, the save script's Python test in CI, and
     the fuzz laws with merges and splits. Every fix found by hand has a test that fails without it.
   - **Known limits:**
     - Tables: a rows-first clip can turn a 2×2 merge wide (N1). An agent can write into a covered cell (N3). A copy
       of a merged table has no colspan in Markdown. Tables in a saved file lock.
     - Markdown: the reader has no CommonMark flanking check, so a hand-written `**word **` locks. `*em*`,
       `__bold__` and `_it_` read as plain text. A file with CR-only line endings opens fully locked. Copying a locked
       block gives nothing.
     - Server: a grain deactivated with unsaved versions is not tested. An agent's shell write from a stale copy, or an
       outside write that removes an empty paragraph, is taken as the file's new text. Outposts are traced in code only.
     - Tests: the E2E uses a fake files gateway (the Python test covers the real script); it proves convergence, not
       the push. The client JS has no coverage tool.
     - Not built: the HTML lane for the agent, delete during an IME composition. `EditDocument` is not gated by tool
       approvals (it runs no sandbox code). A call can wait up to 30 s on a conversation grain that is stopping a run.

### 17. What other editors taught us

| Lesson | Source | Here |
|---|---|---|
| One authority, one batch in flight, buffer joined | Google Wave OT paper; ot.js client | Same |
| Rebase late batches at the authority; refusing starves slow clients | prosemirror-collab-commit | Same. The LLM is always the slow client |
| Fuzz the transform; hand proofs have failed | json1 fuzzer; Imine et al. 2003 | Same |
| Keep deleted elements, and the transform gets simple | TTF paper; Yjs | A delete is a Set |
| Removal as a move to a graveyard keeps edits inside | CKEditor 5; Fluid SharedTree | Hidden items do the same with no second place |
| Name intent in ops (split, merge) | CKEditor 5 lessons post | In a flat sequence a break item is the intent |
| Formats: later wins on the overlap only; comments stack | Peritext | Same. Deletes stack the same way |
| Bold grows at its end; links do not | Peritext | A spec field |
| Properties merge one key at a time | Fluid, Yjs, Automerge, CKEditor | One key per Set |
| Merging keeps consistency, not validity; fixers repair | CKEditor 5 schema docs | No invalid state exists |
| One step per cell breaks tables under merge | prosemirror-tables forum | A row or column is one item |
| A moved folder was duplicated | Kleppmann et al., move paper | A `Move` op; the first committed move wins, so nothing is duplicated |
| Flat lines cannot nest tables | Quill table plug-ins | Objects own flows |
| Let the browser type; read the DOM back | ProseMirror; CKEditor 5 PR 16300 | Native lane |
| Undo your own changes by mapping the inverse | ProseMirror history | Same, one chain per seat |
| Read, then exact find and replace | File tools of coding agents | `Read` and `Edit` |
| Keep LaTeX as the math source | Tiptap math | The source flow |
| Give unknown content a raw node | Pandoc AST | `raw` object |

Links and digests: `.claude/scratchpad/conversation_memories/wysiwyg-html-editor-architecture/`
(`research-web.md`, `research-coediting.md`).

### Not verified

- The three-op core itself. Its nearest relatives are Quill's flat model and TTF's kept deletes. No editor we studied combines them this way.
- `Read` and `Edit` have not been tried with a real LLM.
- Reconciling an edit by reading both texts back and comparing them. It is my design; the research did not look for it elsewhere.
- That the two-stream law is enough with one authority and one batch in flight. It is the standard argument; no primary source states it in one line.
- The strikethrough rule. Nothing outside vouches for it.
- How Google Docs and Notion merge a delete with an edit. Not found.
- Paste from Word (no real Word sample yet) and a real Japanese IME on desktop.
- Opening the Word hand-off in Word: there is no converter yet.

Since built (slices 1 to 6): Core compiles for NScript and .NET from one set of sources; the fuzz laws pass with tables in
them (3,000 seeds on .NET for every law but the two long-stream ones, which run at their default seeds); every merge and undo table row has a scripted
test; and each slice was tested by hand on the demo page.
