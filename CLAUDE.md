# Editor: working conventions

The co-edited WYSIWYG editor, a component of its own (its [README](README.md)). Decisions are in
[docs/adr](docs/adr/README.md); the architecture is in
[docs/plans/2026-12-01-wysiwyg-editor-architecture.md](docs/plans/2026-12-01-wysiwyg-editor-architecture.md).
AgentWorkBench (AWB) takes this repository as a git submodule at `src/Client/Editor` (ADR-0012), so a few facts below
(the product's Edit mode, `Editor:Enabled`, `awb.css`, LocalHost) are about AWB as a host.
The user's global `CLAUDE.md` still applies.

## Component rules

- **Its own build root.** `Directory.Build.props/.targets`, `global.json`, `NuGet.config`,
  `.config/dotnet-tools.json` and `Editor.sln` import nothing from above, and nothing here may reach outside the
  repository. `scripts/ci.ps1` builds, tests and packs the way CI does, and checks what it made. NScript pins
  (Cs2Jsc, SDK, framework: one version) live in the three files above and must equal AWB's while AWB takes the editor
  as source; AWB's CI checks that.
- **Packages:** `AchieveAi.Editor.Core`, `.Control` (with its `wwwroot` as `staticassets/`) and `.Core.Net`, one
  version (`EditorVersion`), never pushed from here yet.
- **Web files** live beside their projects: `Editor.Control/wwwroot` (`css/editor.css`, the default look for other
  hosts; `js/awb-math.js`) and `Editor.Demo/wwwroot` (the dev pages and bundle). A host copies them (AWB's
  `src/Server/EditorStaticContent.targets` does).
- **Bundles.** Core and Control are shared client code: AWB compiles them into its own bundles and its silo links Core
  as `Editor.Core.Net`, so a Core or Control edit that does not compile breaks AWB's LocalHost build.
  `Editor.Demo` alone compiles into `Editor.Demo/wwwroot/js/Editor.Demo.js` (git-ignored). `Editor.Demo.Host` serves the
  demo pages (`dotnet run --project Editor.Demo.Host`; needs that bundle built first); `Tests/Editor.E2ETests` boots it in
  process and drives it with Playwright (real keys; `PLAYWRIGHT_SKIP_BROWSER_GC=1` keeps other tools' browsers). Third-party
  scripts the pages load are in `Editor.Demo.Host/wwwroot/js` (`THIRD-PARTY.md`).
- **Git.** No AI or Claude attribution in commits or PRs. `.gitattributes` pins LF (goldens are byte-exact) and
  `.editorconfig` the style.

## The editor
- **Toolbar.** `EditorToolbar.Mount(bar, editor, inserts[, mini])` (Control) builds Word-style labelled groups: Undo,
  Clipboard (Paste reads the clipboard; refused, a note says Ctrl+V), Font, Paragraph (Bullets with a ▾ for Word's Bullet Library, Numbering ▾ for its Numbering Library, Multilevel List ▾ for its list library), a
  Styles gallery (arrows step its rows, its ⋯ shows every style: Word's twelve, `StyleValues`; a paragraph style
  replaces the paragraph's, never toggles: `Commands.ParagraphStyle`; Normal takes the heading and quote off; Strong and Code
  toggle the bold and code marks; Title and Subtitle are `heading` values Markdown writes as `# x <!-- style: title -->`
  and `## x <!-- style: subtitle -->`, HTML as `h1 class=title` and `p class=subtitle`, reading Word's `MsoTitle` too) and Insert (Table opens Word's 10 × 8 size grid,
  `toolbar-table-menu`, arrows walk it: `ToolbarMenu.Columns`; Symbol, `toolbar-symbol`, a grid of 60 symbols that
  types one at the caret; Line, `toolbar-rule`, works without inserts too). Every group is two rows: Insert's small
  commands fill a two-row grid column by column, and Font and Paragraph sit on one 28 px grid (a ▾ command takes two
  cells). As the bar narrows, `EditorToolbar.Layout`
  runs fixed steps, each only while the bar still overflows (the gallery to 3 tiles, Insert's and Clipboard's names off,
  then commands into their group's ⋯, Cut and Copy into a Paste menu); past the last, the bar is one row (`ed-mini`:
  everyday commands, `+` inserts, `⋯` the rest). Spare width adds gallery tiles. Edit mode mounts it with Equation and Line as
  its only inserts (`Mount(..., equation: true)`, under `+` when one row) and starts one-row; `toolbar-mode` switches. Menus (`ToolbarMenu`) hang off `<body>` (z-index 150: over the narrow
  Files inspector, under dialogs); a command a step folded into a ⋯ or More that opens a menu of its own (Table,
  Symbol, Numbering, Bullet Library) opens it under that ⋯. Alt+F10 in the text focuses the bar's first shown command
  (in a cell, the table tools take it first); Esc in the bar goes back to the text.
  Selectors are `data-test=toolbar-*`; its default CSS lives in `Editor.Control/wwwroot/css/editor.css` (AWB draws its own in its `awb.css`) and the playground page.
- **Images.** Only with inserts: the toolbar's Image button (`toolbar-image`, a hidden `toolbar-image-file` input) and a
  pasted picture file. A paste takes the file only when its HTML reads to nothing (an Excel range stays a table).
  `ImageFile` fits the longest side to 1600 px, PNG if transparent, else JPEG, lowering quality before size, to the
  host's `SpecTable.ImageCap` (32,768 units in the product and silo, `PictureUnits` 524,288 on the demo pages). Markdown
  writes a data picture as `![alt][img-<hash>]` and its data in a resources block at the file's end (`<!-- resources -->`,
  then `[img-…]: data:…` lines); a save leaves an unchanged block's bytes where they are (order, unused definitions,
  lines after it), else writes it anew at the end with each definition the text still names. A marker inside a code
  fence is code. A plain-text paste is never read as Markdown: `![a][img-…]` goes in as its characters.
- **Horizontal lines.** A `rule` object alone in a plain paragraph (no flow, no popover; `Markdown.Rule`). Markdown
  writes `---`, or `***` as the first block (a file reader takes `---` there for front matter; a save keeps a
  file's leading `---` while it reads back as written, real front matter included, and writes that line `***` only
  when a reader would take it, and what follows, for front matter), and reads every
  CommonMark spelling (`***`, `___`, `- - -`); dashes under text stay a setext underline. A file keeps its own spelling.
  HTML is `<hr>`. Enter at the end of a plain paragraph that is only `---`, `***` or `___` turns it into a line, one undo
  step (`Commands.Line`). `RuleTests` pins it.
- **Lists.** `list` is a bullet style (`bullet`, Word's • ◦ ▪ by level, or one glyph at every level: `circle`
  `square` `diamond` `arrow` `check`, `SpecTable.Bullets`), `number`, or a counter (1 a A i I) and a suffix (`.` `)` or none), such as `a)`;
  `level` goes to 9 (`SpecTable.Levels`), for list items and plain paragraphs alike. Markdown writes `1)` itself and any
  other style as a comment that ends the item's line, after a `1)` marker for a `)` style and `1.` otherwise (`1) x <!-- list: a) -->`); HTML an `ol type`, plus `data-list`
  for a suffix but `.`. A bullet style but `bullet` is a comment too (`- x <!-- list: square -->`), and HTML a `ul`
  with its `data-list` (plus `list-style-type` for circle and square). CSS draws the markers from custom properties (`--ed-n`, `--ed-t`, `--ed-s`). The toolbar's Numbering
  button is `data-test=toolbar-list` (its `data-value` is the list value); its menu `toolbar-list-menu` (tiles `toolbar-list-item`, each
  drawing its first three markers); Bullets' ▾ is `toolbar-bullets-menu`, its tiles `toolbar-bullet-item`. A plain paragraph's level is a comment line right above it (`<!-- level: 2 -->`),
  read only when the next line is no list marker. Lists follow Word: a typed first marker (`1. ` `a) ` `A. ` `i. ` ...) starts a list and a later one (`2. ` `c) `) goes
  on from the same list right above (`Commands.Marker`); Backspace at an item's start takes the list off, then a level out;
  Tab and Shift+Tab give an item its new level's numbering (the item above at that level, else the list's outline,
  else the default 1. a. i., `Commands.LevelList`), and Tab takes a list item at most one level below the list item
  right above it, as Word does (`Commands.Indent`), and Shift+Tab takes the items below out with it as far as that
  needs, so Legal never paints a parent no item holds; the list menu on an item sets its whole level in that list (`Commands.ListStyle`).
  A list is a run of list items, cut where a first-level item has another value (bullets touching 1. are two lists,
  `Commands.ListRun`), or at a first-level item with `restart` (`SpecTable.Restart`, Word's Restart at 1); the view
  marks such an item `data-restart` and CSS counts it from 1 again. The Numbering and Multilevel menus set `restart`
  where the list they change would come to share its first-level value with the list right above or below, so the two
  never join (`Commands.Apart`); Enter does not carry it, and Tab on it hands it to the next first-level item of its
  own list, or, with none, leaves it on the item, unread while deeper (and unsaved), so Shift+Tab brings it back
  out still starting its list. A first-level item that started a list of its own keeps starting one when Tab would join it
  to the list above, and taking the list off (Numbering None, Backspace) takes its restart off too. Markdown writes a restart as a comment line right above the item
  (`<!-- list: restart -->`, an HTML block that ends a CommonMark list), HTML as two lists; a ul or ol right after a
  list of its value reads as `restart`, even when its first item is empty (`<li></li>` or `<li><br></li>`). Multilevel List
  (`toolbar-multilevel`, menu `toolbar-multilevel-menu`, tiles `toolbar-multilevel-item` whose `data-value` is the
  outline's values, such as `I. A. number a) i)`) is Word's list library: `SpecTable.Outlines` (1. a. i., 1) a) i), legal
  1. 1.1. 1.1.1., I. A. 1., A. 1. a), 1. ◦ ▪, • ◦ ▪), each the value per level, cycling. A
  tile puts its outline on the whole list (`Commands.Outline`) and marks each item with it (`SpecTable.ListOutline`,
  named by its values, `SpecTable.OutlineName`; Enter carries it, the Numbering menu takes it off the items it sets; only the live document holds
  it, the files write the values). The list's outline (`Commands.OutlineOf`, which Tab and Shift+Tab's moved items
  follow and the menu checks) is the marked one while every item fits it, else the first every item fits when the list
  has a first-level item (so on reopen a 1. ◦ ▪ list of first-level items alone reads as 1. a. i.); a list with no
  first-level item and no mark names none (a hand-picked `A.` or `1.` on a
  deeper item keeps its style on Tab; on reopen a deeper item alone has lost its pick). A style
  comment after a line break ends the item's last line, and reads back there; typed text that looks like one is
  written with its `<` escaped when the comment has one look (a mark inside it writes a tag there, and no reader takes
  it). No outline starts with a Bullet Library glyph, so those keep one glyph at every level.
  `legal` is its own value: CSS draws every level's counter down to the item's (`counter(n1) "." counter(n2) "."`),
  Markdown writes `1. x <!-- list: legal -->`, HTML `ol data-list="legal"`.
- **Marks.** `SpecTable.Marks`: bold, italic, underline, strike, sup, sub, highlight, code, each on or off on text (`strike` is a
  look; a tracked delete is still `deleted:`). Toggling sup takes sub off and the other way round; `Commands.Clear` takes
  the marks and the colour off, never a link. Keys: Ctrl+B I U, Ctrl+Shift+X (strike), Ctrl+. and Ctrl+, (sup, sub),
  Ctrl+Shift+H (highlight), Ctrl+E (code), Ctrl+\ (clear); buttons `data-test=toolbar-<key>` and `toolbar-clear`. Markdown writes
  `**` `*` `~~` and `<u>` `<sup>` `<sub>` `<mark>`; marks that start together nest longest run first, then tags outside
  emphasis, so a hand-written `<u>~~x~~</u>` writes back as itself and stays editable. A `~` is escaped only beside
  another `~` or a `~~`. It reads `_x_` and `__x__` as italic and bold by CommonMark's flanking rules (`snake_case` and
  `2_000` stay text) and writes `*` `**`; a typed `_` is escaped only where it could open or close emphasis, and a file
  block whose only change would be `_` to `*` stays editable. HTML writes `i u s sup sub mark` and reads Word's styles (font-style, text-decoration,
  vertical-align, `mso-highlight`) as the same marks. Code is a code span, always innermost, with one backtick more
  than its longest run (and a space inside each end for two or more); a look that changes inside code splits the span,
  and a typed `` ` `` is escaped only when a backtick follows it. HTML writes `code` and reads `code kbd samp tt pre` and a
  fixed-width first font (Consolas, Courier New, ...) as code. A look over a locked block goes around it (one Set per side).
- **Line breaks.** Shift+Enter puts a line break (U+2028, `ParaText.Line`) in a paragraph, a heading, a list item or a
  cell. Markdown writes a `\` that ends the line; in a heading and for breaks that end a block, `<br>`; in a pipe cell,
  `<br>`. It reads all three, two spaces that end a line and `<br/>` too. In a file, a block with two-space or `<br>`
  breaks stays editable, and an edit writes its breaks in the writer's form (as a soft wrap is joined); so does one the writer
  only spells otherwise: a `\_`, a code span's fence or padding, a code span it splits at a break. A mark that ends at a
  break closes before it. HTML is `<br>`.
- **Tables.** Word-style cells: each cell is its own `contenteditable` host holding paragraphs, typed, formatted and pasted
  in as the body is (`InputRouter`; Enter a new paragraph, Shift+Enter a line break, the toolbar and keys work). Only Tab,
  Shift+Tab (next/previous cell, Tab in the last adds a row) and Esc (pick the table) are `Input/CellInput`'s. In the
  body, a plain ArrowLeft or ArrowRight beside a table steps over it (`InputRouter.StepOverTable`; Chromium would walk
  into a cell); a plain ArrowUp or ArrowDown that Chromium moved into a cell crosses the table instead, to the end of
  the visible paragraph before or the start of the next visible one (`InputRouter.CrossTable`); at the body's edge, with
  no such paragraph, the caret stays beside the table, right before it (up) or right after it (down), in its paragraph,
  where, while the table stands alone in its paragraph, a letter takes a paragraph of its own (`Commands.Type`), except
  right before a table in the body's implicit first paragraph (the one with no visible break of its own,
  `ParaText.Starts` -1): there the letter goes into that paragraph, beside the table. Enter on a
  picked table goes in. A selection from the body into a cell is clamped before any action to
  the body, up to the table's far edge; one out of a cell, to a caret at its anchor (`EditorView.Clamp`). A cell holds
  what the body holds: a nested table, an image, an equation, made, pasted, picked (`EditorView.HolderPath`) and edited
  there, its tools and Tab on the innermost table. A table's source is cell codes (`TableGrid.Code`: a cell's items as
  one-line JSON, its objects with their source) by tab and rows by line; each level of nesting escapes the codes once
  more, so tables nest at most 5 deep (`TableGrid.Deepest`): a deeper one is refused with a note (`Commands.TooDeep`)
  or a batch refusal (`depth`), and read from a file or a paste as text (loss `table depth`; a file locks the block). Markdown writes a pipe table of inline Markdown when every cell is one line and holds
  no object, else an HTML `<table>` whose `<td>`s hold Markdown blocks (blank lines around them; a nested table of
  plain cells is a pipe table there), and reads both back. An Edit keeps every nested grid's shape (`TableShape`), and
  text joined to a nested table is refused as in the body. A merge in a nested table has no `table span` loss line. HTML writes a `<table>` element with colspan/rowspan (copy for Word) and reads one
  from a paste, a merge laid out cell by cell (loss line `table span`). `View/TableTools` floats beside the table (a sibling of the
  editor host, `position: fixed` set inline): bars open column/row menus (insert, delete, accept/keep, size Auto / Fixed
  px / Star share), `+` buttons insert between and at the edges, border handles resize (double-click: auto), a caret
  cell's button merges and splits. Keys (every action but the drag; a menu sizes by keys): Alt+F10 in a cell, or on a
  picked table, focuses the cell's button (the corner's); arrows walk the column lane (`+`, bar, `+` ... `+`) and the row
  lane, Up and Left from the cell's button reach its column's and row's bars, Down from the column lane and Right from
  the row lane reach the cell's button, and a lane's start leads to the corner; Home and End go to a lane's ends. Enter
  or Space runs a `+` or opens a menu (Up, Down, Home, End move; Enter or Space runs an item; Esc goes back to its
  opener). After a command the focus stays on that tool, or the one now in its place. Esc in the tools puts the caret
  back where it was (its cell gone, picks the table). Their ring is `:focus`, not `:focus-visible`: a press never
  focuses them, and Chrome gives no `:focus-visible` after Alt+F10. Sizes are `size` props on rows and columns and `height` on the table; Markdown keeps
  them in a comment line right above the table (`<!-- table cols: 2* 120px auto; rows: auto 40px; height: 300px -->`).
  Table design (Word's): the corner button (`table-menu`, ▦) opens the table menu with a tile per style
  (`table-style-plain|grid|header|banded`, each a small table in its look) and Word's Table Style Options as ticks
  (`table-option-header-row|first-col|banded-rows|total-row`, role checkbox), above the height; a choice keeps the menu
  open. The panel (`table-menu-panel`) is a dialog named Table design (the column, row and cell ones are menus), its
  opener carries `aria-expanded`, it scrolls inside a short window, and another seat's change redraws its tiles and
  ticks in place (`TableTools.Restyle`). They are
  props on the table object (`TableStyle`: `tstyle`, `t-header` `t-first` `t-banded` `t-total`, none = Header with header
  row and banded rows), so a nested table has its own. The comment line gets `style: grid header-row first-col` (the
  style, then the options on, or `none`) only off the default. A file's comment the reader keeps as the same style
  (another order, a shorthand, the default spelled out) leaves the table editable (`TableGrid.SameSizes`). `TableStyle.Cell` gives each cell's look as inline CSS
  (borders, fill, and always its weight, so a nested table never takes a bold header's): see-through colours in the view,
  solid ones on a copy's `td`s for Word. HTML writes `data-table-style` and `class="MsoTableGrid"` for Grid, and reads
  both (Word's Table Grid reads as Grid).
  Selectors are `data-test=table-*`; CSS classes `ed-tt-*`.
- **Equations.** The source is LaTeX (Markdown `$…$`, and a digit right after the closing `$` as its reference,
  `$x$&#50;`, since Pandoc reads `$` before a digit as no closer; HTML `<math><semantics>` with a TeX annotation). The popover
  (`IslandEditor`) has two modes: Equation (Word's linear form, UnicodeMath: `a/b`, `√(x)`, `(■(a&b@c&d))`) and LaTeX
  (`island-math-mode-linear` / `-latex`, note `island-math-note`). Equation mode turns each input into LaTeX
  (unicodemathml → MathML → `Formats/MathTex`, Core); input that does not read yet commits nothing. An equation opens in
  Equation mode only when its LaTeX comes back byte for byte from the linear form (`EquationMath.Linear`), else in
  LaTeX, so nobody's LaTeX is rewritten unasked. `js/awb-math.js` (unicodemathml, built by `awb-math/`) loads
  on the first open; until then the popover is LaTeX. KaTeX draws (`View/EquationRenderer`). Copy writes presentation
  MathML before the annotation (Word reads only the presentation); paste reads a TeX annotation, else MathML, and
  Word's OMML from its `[if gte msEquation 12]` comment (its picture fallback is skipped, kept when the OMML does not read,
  reads empty, or has a script that does not read).
  Display (block) equations follow Word: the `display` prop (`SpecTable.Display`) on an equation alone in its paragraph
  draws it centred (`data-display`, KaTeX `math display="block"`); text typed beside it makes it inline, without
  changing the prop. Markdown writes `$$`, the LaTeX and `$$` on lines of their own, and reads that,
  LaTeX on several lines (joined by spaces) and `$$x$$` alone on a line; `$$` inside a line stays text. A file keeps a
  `$$` block's own lines. HTML is `math display="block"`. Insert › Equation and Alt+= (`Commands.Equation`) make a
  Display equation on an empty line, else an inline one, empty, with the popover open; one left empty is deleted when
  the popover is left. The popover's Display button (`island-math-display`, `Commands.Display`) is Word's Change to
  Display / Inline: to Display, an equation beside text gets a paragraph of its own, one undo step.
  `DisplayEquationTests` pins it. The popover's Symbols ▾ and Templates ▾ (`island-symbols`, `island-templates`; panel
  `island-gallery`, buttons `island-gallery-item` with `data-name` and `data-tex`) put an entry at the box's caret as
  typing would (`Formats/Galleries`, `View/IslandGallery`): a symbol as itself in Equation mode, its command in LaTeX
  (`MathTex.Command`); a template (structures, systems and steps, Word's common equations) in the mode's form with its
  ‹placeholder› picked, and a space beside text in linear form (`2 a/b`, not `2a/b`); in LaTeX a pick after a command
  word has a space before it (`\sin ‹\theta›`). A symbol put by a key keeps the focus, so the key puts it again. A
  SMILES's Templates: molecules replace the source, groups go in at the caret. Esc closes the panel first. A new template needs both forms to give the
  same LaTeX: `Tests/Editor.E2ETests` (`EditorKeyboardE2ETests`) checks every one.
  Lined-up lines are Word's equation array: `█(a&=b@&=c)` (`&` marks where lines line up, `@` starts a line) is LaTeX
  `aligned`; past two columns `alignedat{n}` (`2x&+&3y&=7`: x under x, y under y); in a one-sided brace (`{█(…)┤`) a
  system, `\left\{…\right.` (`MathTex.Aligned`). A KaTeX table whose columns go right, left with no gap between them reads back as aligned (alignedat
  only when the pairs have no gap either).
  `EquationRenderer` names the math fonts (Cambria Math first: Chromium's generic `math` font on Windows has no MATH
  table, so no bracket stretched) and puts each `mtable`'s `columnalign`/`columnspacing` on its cells (Chromium reads
  neither).
- **Mixed builds.** The files are plain Markdown, so an older editor build (a silo not yet upgraded, or a rollback)
  reads what a newer one wrote. Every form is valid CommonMark, but an older build may not know a newer one: before
  PR #284 a build shows a digit reference after an equation (`$x$&#50;`) as its text, and drops a table's `style:` from
  the comment line when that table is next saved, and shows a list's `<!-- list: restart -->` line as a paragraph of
  that text between the two lists (deleting it there joins them). Upgrade the silos together, and turn
  `Editor:Enabled` off before a rollback.
- **Watch it on its own:** `dotnet build Editor.Demo\Editor.Demo.csproj -p:NScriptWatch=true` with `NSCRIPT_PATCH_EMIT=1` set (3 projects,
  1 bundle). Stop the watch before the tests, a final check or a commit.
- **Tests:** `Tests/Editor.Core.NetTests` runs the same Core sources on .NET (scripted facts, goldens, and the
  fuzz laws; `EDITOR_FUZZ_SEEDS=3000` for a long run). `Tests/Editor.UnitTests.Runner` runs the browser tests and
  is its own bundle.
- **Size:** `scripts/line-counts.ps1` prints lines per folder against the plan's targets and the bundle size.
  `scripts/ci.ps1` runs it after the build. Its one gate: `Model/` and `Ops/` name no property key.
- **Core builds for .NET and NScript alike:** no case calls (use `SpecTable.Lower`), ordinal compares
  (`string.CompareOrdinal`) and searches (`Ordinal`), and the open NScript workarounds in
  the "NScript pitfalls" section of AWB's `CLAUDE.md` (the same compiler; read it before touching Core).
