namespace Editor.Core.Formats
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// A flow written as Markdown, with the items the text stands for. A block is a paragraph;
    /// blocks are joined by a blank line, and block n is at index n - 1.
    /// </summary>
    public sealed class Written
    {
        public readonly string Text;

        /// <summary>The written items as text, one character each: "\n" for a break, else the character. A copy's table is its grid as text.</summary>
        public readonly string Content;

        /// <summary>The model offset of each written item, in the order of <see cref="Content"/>. -1 for a hidden first break.</summary>
        public readonly List<int> Map;

        /// <summary>The model offset of each block's break. -1 for a hidden first break.</summary>
        public readonly List<int> Blocks;

        /// <summary>What the text does not show of the flow, one line per look, each once: "link javascript:".</summary>
        public readonly List<string> Losses;

        /// <summary>Each written object, in order, with its source in <see cref="Item.Text"/>: what a Read of the text must give back.</summary>
        public readonly List<Item> Objects;

        /// <summary>
        /// The definitions of the pictures the text names (Markdown's resources block): "&lt;!-- resources --&gt;", then
        /// a line "[img-…]: data:…" per picture, sorted. A file holds them after its text (<see cref="Markdown.WithResources"/>),
        /// and a Read leaves them out, so a view never shows a picture's data. "" for none, and always in HTML.
        /// </summary>
        public string Resources { get; internal set; }

        /// <summary>How many units the writer copied back to read or put in a marker far behind its end (Line.Joined): a test's measure that Write copies no line back per unit.</summary>
        internal int Joined;

        /// <summary>How many units Dollars read back from a line's end to find a closing $: a test's measure that it never rescans the rest of the line per $.</summary>
        internal int Scanned;

        public Written(string text, string content, List<int> map, List<int> blocks)
            : this(text, content, map, blocks, new List<string>())
        {
        }

        public Written(string text, string content, List<int> map, List<int> blocks, List<string> losses)
            : this(text, content, map, blocks, losses, new List<Item>())
        {
        }

        public Written(string text, string content, List<int> map, List<int> blocks, List<string> losses, List<Item> objects)
        {
            this.Text = text;
            this.Content = content;
            this.Map = map;
            this.Blocks = blocks;
            this.Losses = losses;
            this.Objects = objects;
            this.Resources = "";
        }
    }

    /// <summary>Text read as Markdown or HTML: the items it stands for, where each block starts in it, and the looks it drops.</summary>
    public sealed class Parsed
    {
        /// <summary>A break per block, each followed by the block's characters.</summary>
        public readonly List<Item> Items;

        /// <summary>The text offset where each block starts; block n is at index n - 1.</summary>
        public readonly List<int> BlockAt;

        /// <summary>The looks of the text the document has no place for, one line per look, each once: "italic".</summary>
        public readonly List<string> Losses;

        /// <summary>The characters of struck text (HTML's del), which read as plain text. 0 in Markdown.</summary>
        public readonly int Struck;

        public Parsed(List<Item> items, List<int> blockAt)
            : this(items, blockAt, new List<string>())
        {
        }

        public Parsed(List<Item> items, List<int> blockAt, List<string> losses)
            : this(items, blockAt, losses, 0)
        {
        }

        public Parsed(List<Item> items, List<int> blockAt, List<string> losses, int struck)
        {
            this.Items = items;
            this.BlockAt = blockAt;
            this.Losses = losses;
            this.Struck = struck;
        }

        /// <summary>The number, counted from 1, of the block that holds text offset <paramref name="offset"/>.</summary>
        public int BlockOf(int offset)
        {
            var b = 0;
            while (b + 1 < this.BlockAt.Count && this.BlockAt[b + 1] <= offset) b++;
            return b + 1;
        }
    }

    /// <summary>
    /// The Markdown of slice 4: paragraphs, headings, bold, lists, quotes and links. Every visible
    /// paragraph is a block of one line, and an empty one is the line <see cref="EmptyBlock"/>, so
    /// the blocks are the paragraphs on screen. A block's markers come first, in this order: "> "
    /// for a quote; two spaces per level past the first, then "- " or "1. ", for a list item; 1 to
    /// 6 # and a space for a heading. An empty block with markers is its markers without their last
    /// space. Visible characters are written, struck ones too, as plain text. Hidden items are not.
    /// The level of a paragraph that is no list item is a comment line above it ("&lt;!-- level: 2 --&gt;").
    /// What the text cannot show (a colour, a centred or right alignment, the level of a table or a
    /// SMILES, a note) is a loss line with its blocks: "align: blocks 2, 6".
    /// Objects (slice 5 step 4): an equation is $source$, a Display one alone in a paragraph with no markers $$, its
    /// source and $$ on lines of their own (read from $$x$$ on one line too, or LaTeX on several lines), a SMILES alone in a paragraph with no
    /// markers is a smiles fence, an image with a safe src is ![alt](src), and one of data is
    /// ![alt][img-…] with its definition in <see cref="Written.Resources"/>. One the text cannot
    /// hold is left out, with a loss line by its type. A table alone in a paragraph with no
    /// markers is a pipe table of its cells' plain text; any other is left out. A horizontal line alone in such a
    /// paragraph is ---, or *** as the text's first block (where a file reader takes --- for front matter).
    /// </summary>
    public sealed class Markdown : ITextFormat
    {
        public const string Format = "markdown";

        public const string EmptyBlock = "<br>";

        /// <summary>The object types the text formats write, and the loss line of an image a reader does not keep.</summary>
        public const string Equation = "math";
        public const string Smiles = "smiles";
        public const string Image = "image";
        public const string Note = "note";
        public const string Rule = "rule";
        public const string ImageSrc = "image src";

        /// <summary>The loss line of a pipe-table row with more cells than its first row.</summary>
        public const string TableCells = "table cells";

        /// <summary>The loss line of a table nested deeper than <see cref="TableGrid.Deepest"/>, read as text; a file locks its block.</summary>
        public const string TableDepth = "table depth";

        /// <summary>The loss line of a picture named by a label no definition of the resources block gives.</summary>
        public const string ImageReference = "image reference";

        /// <summary>The loss line of two pictures whose labels are the same.</summary>
        public const string ImageId = "image id";

        /// <summary>A block kept as its own text: locked, its source the block's Markdown.</summary>
        public const string Raw = "raw";

        // The line that opens a SMILES fence; "```" closes it.
        private const string Fence = "```smiles";

        // The start of the comment line that holds a table's sizes (TableGrid.Sizes): "<!-- table cols: 2* 120px -->".
        private const string SizesOpen = "<!-- table ";

        // A numbered list item's style comment, ahead of its value and " -->" (Style).
        private const string ListOpen = "<!-- list: ";

        // The comment that ends a Title or Subtitle heading's line (Style): "# Report <!-- style: title -->".
        private const string StyleOpen = "<!-- style: ";

        // The comment line that holds the level of a paragraph that is no list item, right above it: "<!-- level: 2 -->".
        private const string LevelOpen = "<!-- level: ";

        // A first-level list item that starts a list of its own (SpecTable.Restart): this comment line right above it.
        // CommonMark ends a list at an HTML block, so any reader sees two lists.
        private const string RestartLine = "<!-- list: restart -->";

        // The line that opens the resources block (Written.Resources), and a picture's label's start: "img-" and a
        // hash of its data (Label).
        internal const string ResourcesLine = "<!-- resources -->";
        private const string LabelOpen = "img-";

        /// <summary>
        /// Markdown that comes from a file: written as <see cref="Format"/>, read by
        /// <see cref="ReadFile"/>. Loading a file and the disk seat's re-read take it.
        /// </summary>
        public const string File = "markdown-file";

        /// <summary>Markdown as a format a Read or an Edit takes. It holds nothing.</summary>
        public static readonly Markdown Instance = new Markdown(false);

        /// <summary><see cref="File"/> as a format a Read or an Edit takes.</summary>
        public static readonly Markdown FileInstance = new Markdown(true);

        // The ASCII punctuation a backslash escapes.
        private const string Punctuation = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";

        // The marks Markdown writes, in the order they open, and each one's opening and closing
        // marker. The first three are emphasis (Emphasis): they open only before a character that
        // is not a space and close only after one. Then HTML tags GitHub shows, then inline code.
        // The reader also takes __ and _ (Underscore; bold and italic, ReadKeys), which the writer
        // never writes: they open and close by CommonMark's flanking rules (Flanking).
        private static readonly string[] MarkKeys = { SpecTable.Bold, SpecTable.Italic, SpecTable.Strike, SpecTable.Underline, SpecTable.Super, SpecTable.Sub, SpecTable.Highlight, SpecTable.Code };
        private static readonly string[] ReadKeys = { SpecTable.Bold, SpecTable.Italic, SpecTable.Strike, SpecTable.Underline, SpecTable.Super, SpecTable.Sub, SpecTable.Highlight, SpecTable.Code, SpecTable.Bold, SpecTable.Italic };
        private static readonly string[] MarkOpens = { "**", "*", "~~", "<u>", "<sup>", "<sub>", "<mark>", "`", "__", "_" };
        private static readonly string[] MarkShuts = { "**", "*", "~~", "</u>", "</sup>", "</sub>", "</mark>", "`", "__", "_" };
        private const int Emphasis = 3;
        private const int Underscore = 8;

        // Inline code, the last mark: a code span, always innermost, with as many backticks as its
        // text needs. The writer and the reader handle it apart from the markers of the rest.
        private const int CodeMark = 7;

        // The order marks that open at one character over the same run nest in, outermost first:
        // the tags, then ~~ ** * (indexes into MarkKeys).
        private static readonly int[] Nesting = { 6, 3, 4, 5, 2, 0, 1 };

        // Of the marks still to open (a run not -1), the one to open next: the longest run, then
        // the first in Nesting. -1 when none is left.
        private static int Outer(List<int> wants, List<int> runs)
        {
            var best = -1;
            for (var n = 0; n < Nesting.Length; n++)
            {
                var k = wants.IndexOf(Nesting[n]);
                if (k >= 0 && runs[k] >= 0 && (best < 0 || runs[k] > runs[best])) best = k;
            }

            return best;
        }

        // How many characters from item i on have the mark, up to an object, a link edge or the block's end.
        private static int Run(Flow flow, int i, int end, string key, SpecTable specs)
        {
            var count = 0;
            var link = flow.Items[i].Props.Get(SpecTable.Link);
            for (var j = i; j < end; j++)
            {
                var item = flow.Items[j];
                if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props)) break;
                if (!ParaText.IsText(item, specs)) continue;
                if (item.Props.Get(key) == null || item.Props.Get(SpecTable.Link) != link) break;
                count++;
            }

            return count;
        }

        // The length of the comment that starts at plain[at]: to the end of its first -->, else of its opener.
        private static int CommentLength(string plain, int at)
        {
            var close = Ordinal.IndexOf(plain, "-->", at + 4);
            return close < 0 ? ListOpen.Length : close + 3 - at;
        }

        // Whether the text items from item i over count UTF-16 units all have item i's marks and link, with no object
        // among them: the Markdown of that text is its characters alone, no tag inside. A space's emphasis item i lacks
        // counts as none, since the writer opens no emphasis at a space (PR #284 round 5).
        private static bool OneLook(Flow flow, int i, int end, int count, SpecTable specs)
        {
            var first = flow.Items[i].Props;
            for (var j = i; j < end && count > 0; j++)
            {
                var item = flow.Items[j];
                if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props)) return false;
                if (!ParaText.IsText(item, specs)) continue;
                if (item.Props.Get(SpecTable.Link) != first.Get(SpecTable.Link)) return false;
                for (var m = 0; m < MarkKeys.Length; m++)
                {
                    var unwritten = m < Emphasis && item.Text == " " && first.Get(MarkKeys[m]) == null && item.Props.Get(SpecTable.Code) == null;
                    if (item.Props.Get(MarkKeys[m]) != first.Get(MarkKeys[m]) && !unwritten) return false;
                }

                count -= item.Text.Length;
            }

            return true;
        }

        private static int MarkOf(string key)
        {
            for (var m = 0; m < MarkKeys.Length; m++)
            {
                if (MarkKeys[m] == key) return m;
            }

            return -1;
        }

        private const string Digits = "0123456789";

        private readonly bool file;

        private Markdown(bool file)
        {
            this.file = file;
        }

        string ITextFormat.Name { get { return this.file ? File : Format; } }

        Written ITextFormat.Write(Flow flow, SpecTable specs, Doc doc)
        {
            return Write(flow, specs, doc);
        }

        Parsed ITextFormat.Read(string text)
        {
            return this.file ? ReadFile(text) : Read(text);
        }

        bool ITextFormat.Shows(string key)
        {
            return Shows(key);
        }

        /// <summary>
        /// True for a property Markdown writes: the marks (<see cref="MarkKeys"/>) and a link on
        /// text; a heading, a list, its level and a quote on a break. An Edit cannot see the rest.
        /// </summary>
        public static bool Shows(string key)
        {
            return MarkOf(key) >= 0 || key == SpecTable.Link || key == SpecTable.Heading
                || key == SpecTable.List || key == SpecTable.Level || key == SpecTable.Quote || key == "src" || key == "alt" || key == SpecTable.Display;
        }

        /// <summary>
        /// Text as items, the reader of <see cref="Write"/>. Line 0 starts block 1. A blank line
        /// ends a block, and blank lines in a row are one. A line's markers are read in the
        /// writer's order: a &gt; and at most one space; then spaces, and -, * or +, or 1 to 9 digits
        /// and a dot, before a space or the line's end (two spaces of indent per level, 3 at most);
        /// then 1 to 6 # before a space or the line's end. A line with a marker starts a block, even
        /// right after a paragraph line, and a heading is one line. A line that is exactly
        /// <see cref="EmptyBlock"/> is an empty block. A line that starts with | and has cells,
        /// followed by a delimiter line, starts a table block, which runs to the next line that does
        /// not start with |. Any other line starts a paragraph, or joins the open one with a space.
        /// </summary>
        public static Parsed Read(string text)
        {
            var defs = new List<string>();
            return Parse(Unresourced(text, defs), false, defs);
        }

        /// <summary>
        /// A file's text as items: as <see cref="Read"/>, but CRLF reads as LF
        /// (the offsets are of that text), and a code fence (``` or ~~~, to its close or the end),
        /// front matter (--- on line 0 to the next --- or ...), a block whose read drops a look, and
        /// one the writer would write other than as its <see cref="Normal"/> text is one locked
        /// <see cref="Raw"/> object, its source the block's text. A save keeps an unchanged block's
        /// bytes (<see cref="Layout.Save"/>). No losses.
        /// </summary>
        public static Parsed ReadFile(string text)
        {
            var defs = new List<string>();
            text = Unresourced(text.Replace("\r\n", "\n"), defs);
            var parsed = Parse(text, true, defs);
            var specs = SpecTable.Standard();
            var items = new List<Item>();
            var b = -1;
            Props last = null;
            for (var i = 0; i < parsed.Items.Count; i++)
            {
                if (parsed.Items[i].Kind == ItemKind.Break) b++;
                var end = i + 1;
                while (end < parsed.Items.Count && parsed.Items[end].Kind != ItemKind.Break) end++;
                var to = b + 1 < parsed.BlockAt.Count ? parsed.BlockAt[b + 1] : text.Length;
                var source = text.Substring(parsed.BlockAt[b], to - parsed.BlockAt[b]);
                while (source.Length > 0 && source[source.Length - 1] <= ' ') source = source.Substring(0, source.Length - 1);
                var raw = end > i + 1 && parsed.Items[i + 1].Type == Raw;
                var one = raw ? null : Parse(source, true, defs);
                var flow = new Flow(Doc.Body);
                flow.Items.Clear();
                if (!raw) flow.Items.AddRange(one.Items);
                var written = raw ? null : Write(flow, specs, null);
                var shape = parsed.Items[i].Props;
                var continues = SpecTable.Ordered(shape.Get(SpecTable.List)) && last != null && last.Get(SpecTable.List) == shape.Get(SpecTable.List) && last.Get(SpecTable.Level) == shape.Get(SpecTable.Level) && last.Get(SpecTable.Quote) == shape.Get(SpecTable.Quote);
                last = shape;
                // An HTML table is kept when the writer's form reads as the same cells: its cells'
                // blocks may be laid out otherwise (a tight list), and a save keeps its bytes.
                // A pipe table keeps the exact rule: a delimiter line of its own (:--) locks it.
                var table = !raw && one.Items.Count == 2 && one.Items[1].Type == TableGrid.Type
                    && (Ordinal.IndexOf(source, "<table>", 0) == 0 || (Ordinal.IndexOf(source, SizesOpen, 0) == 0 && Ordinal.IndexOf(source, "-->\n<table>", 0) > 0));
                var same = table && written.Losses.Count == 0 && Same(Parse(written.Text, false, defs).Items, one.Items);
                var normal = raw ? null : Normal(source, continues);
                // A horizontal line stays as it is spelled (*** or - - -), though the writer writes only ---.
                var rule = !raw && one.Items.Count == 2 && one.Items[1].Type == Rule;
                // So does a Display equation on lines of its own ($$, its LaTeX on lines, $$), which the writer writes on three.
                var shown = !raw && one.Items.Count == 2 && one.Items[1].Type == Equation && one.Items[1].Props.Get(SpecTable.Display) != null;
                var keep = !raw && (source.Length == 0 || rule || shown || (one.BlockAt.Count == 1 && one.Losses.Count == 0 && written.Losses.Count == 0 && (same || Alike(written.Text, normal) || Alike(Inlined(written), normal) || Spelled(written.Text, normal, one.Items, defs) || Restyled(written.Text, normal))));
                for (var k = i; keep && k < end; k++) items.Add(parsed.Items[k]);
                if (!keep) items.Add(Item.OfBreak(Props.Empty));
                if (!keep) items.Add(Item.OfObject(null, Raw, Props.Empty.With(SpecTable.Locked, SpecTable.On), source));
                i = end - 1;
            }

            return new Parsed(items, parsed.BlockAt, new List<string>());
        }

        // True when the writer's text is the normal source but for a * where the source has a _
        // (it reads __ and _ as ** and *, and writes those). Null (a control character) is never.
        // A table under a comment line whose style the writer spells otherwise ("style: grid" for its "style: grid
        // header-row banded-rows", the options in another order, the default look spelled out, which it writes as no
        // line): kept when that is all that differs and the comment names nothing the reader does not know
        // (TableGrid.SameSizes). A save with no edit keeps the block's bytes; an edit writes the writer's line.
        private static bool Restyled(string written, string normal)
        {
            var cut = normal == null || Ordinal.IndexOf(normal, SizesOpen, 0) != 0 ? -1 : normal.IndexOf('\n');
            if (cut < SizesOpen.Length + 3 || normal.Substring(cut - 3, 3) != "-->") return false;
            var mine = Ordinal.IndexOf(written, SizesOpen, 0) == 0 ? written.IndexOf('\n') : -1;
            var rest = mine < 0 ? written : written.Substring(mine + 1);
            var own = mine < SizesOpen.Length + 3 ? "" : written.Substring(SizesOpen.Length, mine - 3 - SizesOpen.Length);
            return Alike(rest, normal.Substring(cut + 1)) && TableGrid.SameSizes(normal.Substring(SizesOpen.Length, cut - 3 - SizesOpen.Length), own);
        }

        private static bool Alike(string written, string normal)
        {
            if (normal == null || written.Length != normal.Length) return false;
            for (var i = 0; i < written.Length; i++) if (written[i] != normal[i] && (written[i] != '*' || normal[i] != '_')) return false;
            return true;
        }

        // The writer's text with each picture it names by a label written with its src, as a file written before the
        // resources block holds it, so such a block stays editable.
        private static string Inlined(Written written)
        {
            var defs = new List<string>();
            Unresourced(written.Resources, defs);
            var text = written.Text;
            for (var d = 0; d < defs.Count; d += 2) text = text.Replace("][" + defs[d] + "]", "](" + Url(defs[d + 1]) + ")");
            return text;
        }

        // True when two reads hold the same items: kind, text, type, source and props.
        private static bool Same(List<Item> a, List<Item> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++) if (a[i].Kind != b[i].Kind || a[i].Text != b[i].Text || a[i].Type != b[i].Type || !a[i].Props.SameAs(b[i].Props)) return false;
            return true;
        }

        // True when the writer's text differs from the normal source only in how it spells the
        // same read: a \ before a _ (the writer escapes a _ that could close emphasis), a code
        // span's fence and padding, and a code span closed before a line break and opened after it;
        // and the writer's text reads as the source's items, so a save keeps the block's bytes.
        // Null (a control character) is never.
        private static bool Spelled(string written, string normal, List<Item> read, List<string> defs)
        {
            return normal != null && Spelling(written) == Spelling(normal) && Same(Parse(written, true, defs).Items, read);
        }

        // A block's text with the spellings Spelled allows made one: each code span as its text
        // (less the padding the reader drops) between \u0001 and \u0002, a _ or a \_ as *, a \& as &
        // (an older writer escaped every &#, so a file's \&#x; stays editable; Spelled's read check keeps
        // \&#50; apart from the digit), a \< that starts a list or style comment as < (the writer escapes a typed one), and a span that ends at a \ line break and opens again right after
        // it as one span.
        private static string Spelling(string text)
        {
            var spelled = new Chunks();
            for (var i = 0; i < text.Length; i++)
            {
                var code = text[i] != '`' || (i > 0 && text[i - 1] == '`') ? -1 : Code(text, i);
                if (code >= 0)
                {
                    var run = Run(text, i);
                    var held = text.Substring(i + run, code - run - i - run);
                    if (held.Length > 1 && held[0] == ' ' && held[held.Length - 1] == ' ' && Ordinal.Trim(held).Length > 0) held = held.Substring(1, held.Length - 2);
                    spelled.Add("\u0001" + held + "\u0002");
                    i = code - 1;
                    continue;
                }

                if (text[i] == '\\' && i + 1 < text.Length)
                {
                    var comment = Ordinal.At(text, ListOpen, i + 1) || Ordinal.At(text, StyleOpen, i + 1);
                    spelled.Add(text[i + 1] == '_' ? "*" : text[i + 1] == '&' || comment ? text.Substring(i + 1, 1) : text.Substring(i, 2));
                    i++;
                    continue;
                }

                spelled.Add(text[i] == '_' ? "*" : text.Substring(i, 1));
            }

            return spelled.Text.Replace("\u0002\\\n\u0001", "\\\n");
        }

        // A block's text with only its layout undone: each soft wrap joined with one space,
        // less a list item's content indent, and an item that continues a numbered list numbered
        // 1. (the writer's own form). A line stays a line when it would start a block (lead
        // ruling on lock cause 1): past its spaces, ``` or ~~~, - * + or a list number and a
        // space, #s and a space, > or <, any | (a table row), or only = - * or _; or it starts with a tab or 4 spaces,
        // or follows one ending in 2 spaces or \. A SMILES fence and an HTML table stay as they are. Null for a control
        // character (the editor drops it).
        private static string Normal(string source, bool continues)
        {
            var lines = source.Split('\n');

            // A paragraph's level comment, and a list's restart line, are the writer's own lines, above the block's own lines.
            if (lines.Length > 1 && (LevelIn(lines[0]) != null || lines[0] == RestartLine))
            {
                var rest = Normal(source.Substring(lines[0].Length + 1), continues);
                return rest == null ? null : lines[0] + "\n" + rest;
            }

            // A SMILES fence is the writer's own block: its lines never join.
            if (lines[0] == Fence || lines[0] == "<table>" || (lines.Length > 1 && lines[1] == "<table>" && Ordinal.IndexOf(lines[0], SizesOpen, 0) == 0)) return source;

            // Checked on the source, before a joined wrap trims a line's end: a line of only
            // control characters would otherwise vanish there, as the editor's drop does.
            for (var c = 0; c < source.Length; c++) if (source[c] < ' ' && source[c] != '\n' && source[c] != '\t') return null;
            var digit = 0;
            while (continues && (lines[0][digit] == ' ' || lines[0][digit] == '>')) digit++;
            var after = digit;
            while (continues && after < lines[0].Length && Digits.IndexOf(lines[0][after]) >= 0) after++;
            var text = lines[0].Substring(0, digit) + (continues ? "1" : "") + lines[0].Substring(after);
            var indent = new Markers(text).At;
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                for (var lead = 0; lead < indent && line.Length > 0 && line[0] == ' '; lead++) line = line.Substring(1);
                var bare = Ordinal.Trim(line);
                var digits = 0;
                while (digits < bare.Length && Digits.IndexOf(bare[digits]) >= 0) digits++;
                var hashes = 0;
                while (hashes < bare.Length && bare[hashes] == '#') hashes++;
                var before = lines[i - 1];
                var starts = bare.Length == 0 || Ordinal.IndexOf(bare, "```", 0) == 0 || Ordinal.IndexOf(bare, "~~~", 0) == 0 || "><".IndexOf(bare[0]) >= 0 || bare.IndexOf('|') >= 0 || (bare.Length > 1 && "-*+".IndexOf(bare[0]) >= 0 && bare[1] == ' ')
                    || (hashes > 0 && (hashes == bare.Length || bare[hashes] == ' ')) || ("=-*_".IndexOf(bare[0]) >= 0 && bare.Replace(bare.Substring(0, 1), "").Length == 0) || line[0] == '\t' || Ordinal.IndexOf(line, "    ", 0) == 0
                    || (digits > 0 && digits + 1 < bare.Length && (bare[digits] == '.' || bare[digits] == ')') && bare[digits + 1] == ' ');
                var hard = (before.Length > 0 && before[before.Length - 1] == '\\') || (before.Length > 1 && before.Substring(before.Length - 2) == "  ");
                var stays = starts || hard;

                // A line that stays only for the line break before it loses its leading spaces, as
                // the reader joins it (a continuation line's indent is layout).
                while (hard && !starts && line.Length > 0 && line[0] == ' ') line = line.Substring(1);

                // Two spaces that end a line are a line break, which the writer writes as a \.
                var spaced = before.Length > 1 && before.Substring(before.Length - 2) == "  ";
                while ((!stays || spaced) && text.Length > 0 && text[text.Length - 1] <= ' ') text = text.Substring(0, text.Length - 1);
                text += stays ? (spaced ? "\\" : "") + "\n" + line : " " + Ordinal.Trim(line);
            }

            // A pipe table's <br>s are its cells' line breaks, as the writer writes them.
            var piped = false;
            for (var i = 0; i < lines.Length; i++) piped = piped || (lines[i].Length > 0 && lines[i][0] == '|');
            return piped ? text : Breaks(text, new Markers(lines[0]).Shape.Get(SpecTable.Heading) != null);
        }

        // A block's text with each <br> outside a code span as the writer writes that line break:
        // <br> in a heading and when only breaks follow it, else a \ that ends the line; the
        // spaces after it go (the reader drops them).
        private static string Breaks(string text, bool heading)
        {
            var written = new Chunks();
            for (var i = 0; i < text.Length; i++)
            {
                var code = text[i] != '`' || (i > 0 && text[i - 1] == '`') ? -1 : Code(text, i);
                var br = Br(text, i);
                if (code >= 0 || (text[i] == '\\' && i + 1 < text.Length) || br == 0)
                {
                    var to = code >= 0 ? code : text[i] == '\\' && i + 1 < text.Length ? i + 2 : i + 1;
                    written.Add(text.Substring(i, to - i));
                    i = to - 1;
                    continue;
                }

                var next = i + br;
                while (next < text.Length && text[next] == ' ') next++;
                var tail = true;
                for (var j = next; tail && j < text.Length; j += Br(text, j) > 0 ? Br(text, j) : 1) tail = Br(text, j) > 0 || text[j] == ' ';
                written.Add(heading || tail ? "<br>" : "\\\n");
                i = next - 1;
            }

            return written.Text;
        }

        // The length of the <br>, <br/> or <br /> at i of the text; 0 for none.
        private static int Br(string text, int i)
        {
            if (Ordinal.At(text, "<br>", i)) return 4;
            if (Ordinal.At(text, "<br/>", i)) return 5;
            return Ordinal.At(text, "<br />", i) ? 6 : 0;
        }

        // True when only line breaks and spaces follow unit u of a block's text. Such a break is
        // <br>, as Breaks spells it: a \ there would end the block (a file's trailing spaces are
        // layout) and read as a literal backslash; the reader drops the spaces after a <br>.
        private static bool Tail(string text, int u)
        {
            for (var k = u + 1; k < text.Length; k++) if (text.Substring(k, 1) != ParaText.Line && text[k] != ' ') return false;
            return true;
        }

        // The index of the last item of a block's text a backtick is written for: a ` or a
        // character in code. -1 for none.
        private static int Ticks(Flow flow, int from, int end, SpecTable specs)
        {
            var last = -1;
            for (var i = from + 1; i < end; i++)
            {
                var item = flow.Items[i];
                if (ParaText.IsText(item, specs) && item.Text != ParaText.Line && (item.Text == "`" || item.Props.Get(SpecTable.Code) != null)) last = i;
            }

            return last;
        }

        // The first character written after the text item at i, as far as flanking goes: the next
        // text's, when it has the same marks and link (nothing is written between them); a * for
        // anything else (a marker, a link's edge, an object or a line break: all punctuation);
        // a space at the block's end when nothing closes there.
        private static char After(Flow flow, int i, int end, SpecTable specs)
        {
            var look = flow.Items[i].Props;
            for (var j = i + 1; j < end; j++)
            {
                var item = flow.Items[j];
                if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props)) return '*';
                if (!ParaText.IsText(item, specs)) continue;
                var same = item.Text != ParaText.Line && item.Props.Get(SpecTable.Link) == look.Get(SpecTable.Link);
                for (var m = 0; same && m < MarkKeys.Length; m++) same = (item.Props.Get(MarkKeys[m]) != null) == (look.Get(MarkKeys[m]) != null);
                return same ? item.Text[0] : '*';
            }

            var marked = look.Get(SpecTable.Link) != null;
            for (var m = 0; m < MarkKeys.Length; m++) marked = marked || look.Get(MarkKeys[m]) != null;
            return marked ? '*' : ' ';
        }

        // Whether the text after the line break at item i goes on with mark key: the spaces that
        // start it and its first other character all carry it, past more breaks. A mark kept open
        // over a space without it would close before that space, at the line's start, and * and a
        // space are a bullet. They also keep the open link: a link's edge closes every mark. An
        // object or the block's end first: no.
        private static bool Resumes(Flow flow, int i, int end, SpecTable specs, string key, string link)
        {
            for (var j = i + 1; j < end; j++)
            {
                var item = flow.Items[j];
                if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props)) return false;
                if (!ParaText.IsText(item, specs) || item.Text == ParaText.Line) continue;
                var address = item.Props.Get(SpecTable.Link);
                if (address != null && !SpecTable.SafeLink(address)) address = null;
                if (item.Props.Get(key) == null || address != link) return false;
                if (item.Text != " ") return true;
            }

            return false;
        }

        // The text of the code span that opens at item i: its characters with the same look, up to
        // a line break, an object or the block's end.
        private static string Held(Flow flow, int i, int end, SpecTable specs)
        {
            var held = "";
            var look = flow.Items[i].Props;
            for (var j = i; j < end; j++)
            {
                var item = flow.Items[j];
                if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props)) break;
                if (!ParaText.IsText(item, specs)) continue;
                var same = item.Text != ParaText.Line && item.Props.Get(SpecTable.Link) == look.Get(SpecTable.Link);
                for (var m = 0; same && m < MarkKeys.Length; m++) same = (item.Props.Get(MarkKeys[m]) != null) == (look.Get(MarkKeys[m]) != null);
                if (!same) break;
                held += item.Text;
            }

            return held;
        }

        // The reader; for a file it marks fences and front matter raw (source null), and ReadFile the rest. A picture
        // named by a label takes its src from defs (label, src pairs; Unresourced), or is left out with a loss line; a
        // table cell's text, read on its own, leaves that to the table's reader (defs null).
        private static Parsed Parse(string text, bool file, List<string> defs)
        {
            return Parse(text, file, defs, 0);
        }

        // As Parse, in a cell depth tables deep (TableGrid.Depth): a table deeper than TableGrid.Deepest is read as text.
        private static Parsed Parse(string text, bool file, List<string> defs, int depth)
        {
            var items = new List<Item>();
            var blockAt = new List<int>();
            var losses = new List<string>();
            var lines = text.Split('\n');
            string open = null;
            var at = 0;
            Props sized = null;
            var sizedAt = 0;
            string level = null;
            var levelAt = 0;
            var restart = false;
            var restartAt = 0;

            // hard: the open text's last line ended in two spaces, a line break (CommonMark).
            var hard = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];

                // A table's sizes: a comment line right above a table belongs to its block.
                int shut;
                var table = Ordinal.IndexOf(line, SizesOpen, 0) == 0 && line.Length > SizesOpen.Length + 3 && line.Substring(line.Length - 3) == "-->" && i + 2 < lines.Length && depth < TableGrid.Deepest && (IsTable(lines[i + 1], lines[i + 2]) || HtmlShape(lines, i + 1, out shut) != null);
                if (table)
                {
                    sized = TableGrid.Read(line.Substring(SizesOpen.Length, line.Length - SizesOpen.Length - 3));
                    sizedAt = at;
                    at += line.Length + 1;
                    continue;
                }

                // A paragraph's level: a comment line right above a block that opens with text and is no list item. A
                // paragraph may start with a "|"; a pipe table may not (review F-003).
                var next = i + 1 < lines.Length ? lines[i + 1] : "";
                if (open == null && LevelIn(line) != null && Ordinal.Trim(next).Length > 0 && !IsList(new Markers(next).Shape) && FenceOf(next).Length == 0 && !IsTable(next, i + 2 < lines.Length ? lines[i + 2] : null) && Ordinal.IndexOf(next, "<!--", 0) != 0 && next != "<table>")
                {
                    level = LevelIn(line);
                    levelAt = at;
                    at += line.Length + 1;
                    continue;
                }

                // A list that starts anew: its comment line right above a first-level list item ("- - -" is a line).
                if (open == null && line == RestartLine && IsList(new Markers(next).Shape) && new Markers(next).Shape.Get(SpecTable.Level) == null && !IsBreakLine(next))
                {
                    restart = true;
                    restartAt = at;
                    at += line.Length + 1;
                    continue;
                }

                // A table HtmlTable wrote: one block, from <table> to </table>.
                var html = HtmlRows(lines, i, losses, depth, out shut);
                if (html != null)
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    blockAt.Add(sized != null ? sizedAt : at);
                    items.Add(Item.OfBreak(Props.Empty));
                    var wide = html[0].Count;
                    var source = "";
                    for (var r = 0; r < html.Count; r++)
                    {
                        if (html[r].Count > wide && !losses.Contains(TableCells)) losses.Add(TableCells);
                        for (var c = 0; c < wide; c++) source += (c > 0 ? "\t" : r > 0 ? "\n" : "") + (c < html[r].Count ? html[r][c] : TableGrid.Empty);
                    }

                    for (; i <= shut; i++) at += lines[i].Length + 1;
                    i--;
                    items.Add(Item.OfObject(null, TableGrid.Type, sized ?? Props.Empty, source));
                    sized = null;
                    continue;
                }

                var pipe = IsTable(line, i + 1 < lines.Length ? lines[i + 1] : null);
                if (pipe && depth >= TableGrid.Deepest && !losses.Contains(TableDepth)) losses.Add(TableDepth);
                if (pipe && depth < TableGrid.Deepest)
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    blockAt.Add(sized != null ? sizedAt : at);
                    items.Add(Item.OfBreak(Props.Empty));
                    var width = Cells(line).Count;
                    var grid = Row(line, width, losses);
                    at += line.Length + lines[i + 1].Length + 2;
                    for (i += 2; i < lines.Length && lines[i].Length > 0 && lines[i][0] == '|'; i++)
                    {
                        grid += "\n" + Row(lines[i], width, losses);
                        at += lines[i].Length + 1;
                    }

                    items.Add(Item.OfObject(null, TableGrid.Type, sized ?? Props.Empty, grid));
                    sized = null;
                    i--;
                    continue;
                }

                // A fence (FenceOf) closes at a line of only its character, at least as many (CommonMark).
                var fence = FenceOf(line);
                fence = !file ? null : fence.Length > 0 ? fence : i == 0 && line == "---" ? line : null;
                var close = i + 1;
                while (fence != null && close < lines.Length && !(fence == "---" ? lines[close] == "---" || lines[close] == "..." : Shuts(lines[close], fence))) close++;
                if (fence != null && !(line == Fence && i + 2 < lines.Length && lines[i + 1].Length > 0 && lines[i + 2] == "```") && (fence != "---" || close < lines.Length))
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    blockAt.Add(at);
                    items.Add(Item.OfBreak(Props.Empty));
                    items.Add(Item.OfObject(null, Raw, Props.Empty, null));
                    for (; i <= close && i < lines.Length; i++) at += lines[i].Length + 1;
                    i--;
                    continue;
                }

                // Display math (Word's Display equation) is a block of its own: a line of only $$ to the next one, its
                // lines joined by a space, or $$x$$ on one line. A blank line before the closing $$ leaves it text.
                var mathEnd = DisplayEnd(lines, i);
                if (mathEnd >= 0)
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    blockAt.Add(level != null ? levelAt : at);
                    items.Add(Item.OfBreak(Props.Empty));
                    items.Add(Item.OfObject(null, Equation, Props.Empty.With(SpecTable.Display, SpecTable.On), DisplaySource(lines, i, mathEnd)));
                    level = null;
                    for (; i <= mathEnd; i++) at += lines[i].Length + 1;
                    i--;
                    continue;
                }

                // A horizontal line (CommonMark's thematic break) is a block of its own. Right under a paragraph's text,
                // dashes only would make that text a heading in CommonMark (setext), which this reader does not have: there
                // they stay the paragraph's text, as before.
                if (IsBreakLine(line) && !(open != null && Dashes(line)))
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    blockAt.Add(level != null ? levelAt : at);
                    items.Add(Item.OfBreak(Props.Empty));
                    items.Add(Item.OfObject(null, Rule, Props.Empty, ""));
                    level = null;
                    at += line.Length + 1;
                    continue;
                }

                if (line == Fence && i + 2 < lines.Length && lines[i + 1].Length > 0 && lines[i + 2] == "```")
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    blockAt.Add(at);
                    items.Add(Item.OfBreak(Props.Empty));
                    items.Add(Item.OfObject(null, Smiles, Props.Empty, lines[i + 1]));
                    at += line.Length + lines[i + 1].Length + 6;
                    i += 2;
                    continue;
                }

                // A file's trailing spaces and tabs are layout, and a continuation line's indent.
                var length = line.Length;
                while (file && length > 0 && (line[length - 1] == ' ' || line[length - 1] == '\t')) length--;
                var head = new Markers(line.Substring(0, length));
                var plain = !head.Marked && length > 0 && line != EmptyBlock;
                if (open != null && plain)
                {
                    // A \ that ends a line, itself not escaped, is a line break (CommonMark's hard break).
                    var slashes = 0;
                    while (slashes < open.Length && open[open.Length - 1 - slashes] == '\\') slashes++;
                    var joint = slashes % 2 == 1 || hard ? ParaText.Line : " ";
                    if (slashes % 2 == 1) open = open.Substring(0, open.Length - 1);
                    while (hard && open.Length > 0 && open[open.Length - 1] == ' ') open = open.Substring(0, open.Length - 1);
                    var joined = file ? Ordinal.Trim(line) : line.Substring(0, length);

                    // A list item's style comment ends its last line (Style), so after a line break it ends a later one.
                    var shape = items[items.Count - 1].Kind == ItemKind.Break ? items[items.Count - 1].Props : Props.Empty;
                    var styled = IsList(shape) ? StyleAt(joined, 0, shape.Get(SpecTable.List)) : -1;
                    if (styled >= 0)
                    {
                        items[items.Count - 1] = Item.OfBreak(shape.With(SpecTable.List, joined.Substring(styled + ListOpen.Length, joined.Length - 4 - styled - ListOpen.Length)));
                        joined = styled == 0 ? "" : joined.Substring(0, styled - 1);
                    }

                    open += joint + joined;
                }
                else
                {
                    if (open != null) Inline(open, items, losses);
                    open = null;
                    if (i == 0 || length > 0)
                    {
                        blockAt.Add(level != null ? levelAt : restart ? restartAt : at);
                        items.Add(Item.OfBreak(level != null ? head.Shape.With(SpecTable.Level, level) : restart ? head.Shape.With(SpecTable.Restart, SpecTable.On) : head.Shape));
                        level = null;
                        restart = false;
                        if (head.Shape.Get(SpecTable.Heading) != null) Inline(head.Rest, items, losses);
                        else if (head.Marked ? head.Rest.Length > 0 : plain) open = head.Rest;
                    }
                }

                hard = open != null && line.Length > 1 && line[line.Length - 1] == ' ' && line[line.Length - 2] == ' ';
                at += line.Length + 1;
            }

            if (open != null) Inline(open, items, losses);
            if (defs != null) Resolve(items, defs, losses);
            return new Parsed(items, blockAt, losses);
        }

        // True for a thematic break (CommonMark): up to three spaces, then three or more of one of - * _, with only
        // spaces and tabs between and after them.
        private static bool IsBreakLine(string line)
        {
            var i = 0;
            while (i < 3 && i < line.Length && line[i] == ' ') i++;
            if (i == line.Length || "-*_".IndexOf(line[i]) < 0) return false;
            var mark = line[i];
            var count = 0;
            for (; i < line.Length; i++)
            {
                if (line[i] == mark) count++;
                else if (line[i] != ' ' && line[i] != '\t') return false;
            }

            return count >= 3;
        }

        // True for a setext heading's underline of dashes: up to three spaces, dashes with none between, then spaces.
        private static bool Dashes(string line)
        {
            var lead = 0;
            while (lead < line.Length && line[lead] == ' ') lead++;
            var text = Ordinal.Trim(line);
            for (var i = 0; i < text.Length; i++) if (text[i] != '-') return false;
            return text.Length > 0 && lead <= 3;
        }

        // A level comment line's level, "2" to "9"; null for any other line.
        private static string LevelIn(string line)
        {
            var value = line.Length == LevelOpen.Length + 5 && Ordinal.At(line, LevelOpen, 0) && Ordinal.At(line, " -->", LevelOpen.Length + 1) ? line.Substring(LevelOpen.Length, 1) : null;
            return value != null && SpecTable.LevelOf(value) > 1 ? value : null;
        }

        /// <summary>
        /// The text with its resources block (<see cref="Written.Resources"/>) cut out: the last line that is exactly
        /// "&lt;!-- resources --&gt;", and the blank lines and lines "[img-…]: src" right after it; lines after those
        /// stay text. Each definition's label and src go in <paramref name="defs"/>, in order. A text with no such
        /// line outside a code fence is as it is. A line may end in CR.
        /// </summary>
        public static string Unresourced(string text, List<string> defs)
        {
            int start;
            int stop;
            return Unresourced(text, defs, out start, out stop);
        }

        /// <summary>As <see cref="Unresourced(string, List{string})"/>; the block is text[start..stop), start -1 for none.</summary>
        internal static string Unresourced(string text, List<string> defs, out int start, out int stop)
        {
            // A marker line inside a code fence is the fence's text (FenceOf; an unclosed fence runs to the end, as the reader reads it).
            start = -1;
            stop = text.Length;
            var fence = "";
            for (var at = PastFrontMatter(text); at <= text.Length;)
            {
                var end = Ordinal.IndexOf(text, "\n", at);
                if (end < 0) end = text.Length;
                var line = LineOf(text, at, end);
                if (fence.Length > 0 && Shuts(line, fence)) fence = "";
                else if (fence.Length == 0 && FenceIn(text, at, end).Length > 0) fence = FenceIn(text, at, end);
                else if (fence.Length == 0 && line == ResourcesLine) start = at;
                at = end + 1;
            }

            if (start < 0) return text;
            var from = start;
            while (from < text.Length)
            {
                var end = Ordinal.IndexOf(text, "\n", from);
                if (end < 0) end = text.Length;
                var line = LineOf(text, from, end);
                var shut = line.IndexOf(']');
                var defined = Ordinal.At(line, "[" + LabelOpen, 0) && shut > 0 && Ordinal.At(line, "]: ", shut);
                if (defined) defs.Add(line.Substring(1, shut - 1));
                if (defined) defs.Add(Ordinal.Trim(line.Substring(shut + 3)));
                if (!defined && from > start && Ordinal.Trim(line).Length > 0)
                {
                    stop = from;
                    break;
                }

                from = end + 1;
            }

            return text.Substring(0, start) + (stop < text.Length ? text.Substring(stop) : "");
        }

        // The line text[from..end), less a CR that ends it.
        private static string LineOf(string text, int from, int end)
        {
            if (end > from && text[end - 1] == '\r') end--;
            return text.Substring(from, end - from);
        }

        /// <summary>
        /// <paramref name="text"/> with <paramref name="resources"/> (<see cref="Written.Resources"/>) after it, a
        /// blank line apart, as a file holds them. A text with a resources block of its own (a whole file) is as it is.
        /// </summary>
        public static string WithResources(string text, string resources)
        {
            return resources.Length == 0 || Unresourced(text, new List<string>()).Length < text.Length ? text : text + "\n\n" + resources;
        }

        // Gives each picture named by a label (Inline: its src a \u0001 and the label) the src defs give that label,
        // in a table's cells too; one no definition gives, or whose src the editor does not keep, is left out with a
        // loss line. True when it changed an item.
        private static bool Resolve(List<Item> items, List<string> defs, List<string> losses)
        {
            var changed = false;
            for (var i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                var src = item.Type == Image ? item.Props.Get("src") : null;
                if (item.Type == TableGrid.Type && item.Text != null && Ordinal.IndexOf(item.Text, "\\u0001", 0) >= 0)
                {
                    var rows = item.Text.Split('\n');
                    var grid = new Chunks();
                    for (var r = 0; r < rows.Length; r++)
                    {
                        var cells = rows[r].Split('\t');
                        for (var c = 0; c < cells.Length; c++)
                        {
                            var cell = TableGrid.Items(cells[c]);
                            if (Resolve(cell, defs, losses)) cells[c] = TableGrid.Code(cell);
                            grid.Add((c > 0 ? "\t" : r > 0 ? "\n" : "") + cells[c]);
                        }
                    }

                    items[i] = Item.OfObject(item.Id, item.Type, item.Props, grid.Text);
                    changed = true;
                }

                if (src == null || src.Length == 0 || src[0] != '\u0001') continue;
                var d = 0;
                while (d < defs.Count && defs[d] != src.Substring(1)) d += 2;
                var found = d < defs.Count && SpecTable.SafeImage(defs[d + 1]);
                if (found) items[i] = Item.OfObject(item.Id, item.Type, item.Props.With("src", defs[d + 1]), item.Text);
                else items.RemoveAt(i);
                if (!found && !losses.Contains(d < defs.Count ? ImageSrc : ImageReference)) losses.Add(d < defs.Count ? ImageSrc : ImageReference);
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// The flow as Markdown. With its first break hidden, the text ahead of the first visible
        /// break is block 1, and -1 stands for that block's break in the map and the blocks, as
        /// in <see cref="ParaText.Starts"/>. Its shape is on that hidden break (<see cref="ParaText.Head"/>).
        /// A link whose address is not http, https or mailto writes as its text, and a loss line
        /// ("link javascript:"), as in HTML. Without a document, objects have no source.
        /// </summary>
        public static Written Write(Flow flow, SpecTable specs)
        {
            return Write(flow, specs, null);
        }

        /// <summary>As <see cref="Write(Flow, SpecTable)"/>, with each object's source from the flow it owns in <paramref name="doc"/>.</summary>
        public static Written Write(Flow flow, SpecTable specs, Doc doc)
        {
            var starts = ParaText.Starts(flow, specs);
            var text = new Chunks();
            var content = new Chunks();
            var map = new List<int>();
            var losses = new List<string>();
            var objects = new List<Item>();
            var unclosed = "";
            var joined = 0;
            var scanned = new int[1];
            for (var b = 0; b < starts.Count; b++)
            {
                map.Add(starts[b]);
                content.Add("\n");
                var head = ParaText.Head(flow, starts[b], specs);
                var shape = head < 0 ? Props.Empty : flow.Items[head].Props;
                var align = shape.Get(SpecTable.Align);
                if (align == "center" || align == "right") Lose(losses, "align", b + 1);

                // lead: only spaces so far; number: spaces, then digits only (Escaped).
                var line = new Line();
                var lead = true;
                var number = false;
                var open = new List<int>();
                string link = null;
                var color = false;
                var bang = false;
                var end = ParaText.End(flow, starts[b], specs);
                var alone = ParaText.Text(flow, starts[b], specs).Length == 1 && Prefix(shape).Length == 0;
                var literals = new List<int>();
                var delims = new List<int>();

                // br: the last thing written is a line break (a <br>, or a \ that ends the line), or
                // spaces left out after one. A CommonMark reader drops the spaces after a <br>, and
                // those that start the line after a \ (the file reader trims that line, so a later
                // Edit in a file was refused), so they are not written: they stay in the model,
                // mapped to nothing, as a hidden item is, and the text reads back as written (PR #229
                // review).
                var br = false;

                // unit: the index in the block's text; closer: what ends the code span the writer is in,
                // null outside one; ticks: the last item a backtick is written for, so a ` ahead of it
                // is escaped and never opens a code span.
                var plain = ParaText.Text(flow, starts[b], specs);
                var unit = -1;
                string closer = null;
                var ticks = Ticks(flow, starts[b], end, specs);
                var titled = shape.Get(SpecTable.Heading) != null;

                // apart: a locked block that shares a plain paragraph with text, as another seat's undo
                // can leave one, is written on lines of its own, with a blank line before it and before
                // what follows, and a fence it leaves open closed first (shut), so no text lands on a
                // fence's line or inside it (PR #249 review). A seat's own keys never join text to one
                // (Commands.Hide). A table or a SMILES there is left out, with a loss line, as before.
                var after = false;
                var shut = "";

                // whole: the block holds a table, a SMILES fence or a locked block, which no level comment goes above.
                var whole = false;
                for (var i = starts[b] + 1; i < end; i++)
                {
                    var item = flow.Items[i];
                    if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props))
                    {
                        unit++;
                        var source = doc == null && item.Text != null ? item.Text : item.Type == TableGrid.Type ? TableGrid.Source(doc, flow.Path + "/" + item.Id, specs, Shows) : ParaText.Source(doc, flow.Path, item, specs);
                        var apart = !alone && plain.Length > 1 && Prefix(shape).Length == 0 && item.Props.Get(SpecTable.Locked) != null;
                        var form = Form(item, source, alone, specs);
                        if (form == "---" && b == 0) form = "***";
                        if (form == null) Lose(losses, item.Type == Equation ? "equation" : item.Type == Note ? "notes" : item.Type, b + 1);
                        if (form == null) continue;
                        whole = whole || item.Type == TableGrid.Type || item.Type == Smiles || item.Props.Get(SpecTable.Locked) != null;

                        // A table's sizes ride in a comment line just above it, which a Markdown viewer hides.
                        var sizes = item.Type != TableGrid.Type ? null : doc == null ? TableGrid.Sizes(item.Props) : TableGrid.Sizes(doc, flow.Path + "/" + item.Id, item, specs);
                        if (sizes != null) form = SizesOpen + sizes + " -->\n" + form;

                        // An object is never inside a link's brackets, nor marks a line's start.
                        if (item.Props.Get("width") != null) Lose(losses, "image width", b + 1);
                        if (doc != null && item.Type == TableGrid.Type && TableGrid.Of(doc, flow.Path + "/" + item.Id, specs).Spanned) Lose(losses, "table span", b + 1);
                        line.Add(closer ?? "");
                        Closed(line, open, link);
                        var top = b == 0 && line.Length == 0;
                        if ((apart || after) && line.Length > 0) line.Add(shut + "\n\n");
                        after = apart;
                        shut = apart ? Unclosed(form, top) : "";
                        closer = null;
                        lead = number = bang = br = false;
                        link = null;
                        var dollars = form[0] == '$' && form[1] != '$';
                        if (dollars) delims.Add(line.Length);
                        if (dollars) delims.Add(line.Length + form.Length - 1);
                        line.Add(form);
                        map.Add(i);
                        content.Add(ParaText.Island);
                        objects.Add(Item.OfObject(item.Id, item.Type, item.Props, source));
                        continue;
                    }

                    if (!ParaText.IsText(item, specs)) continue;
                    if (after) line.Add(shut + "\n\n");
                    lead = lead || after;
                    number = number && !after;
                    after = false;

                    // A line break ends a code span. It is a \ that ends the line, and the text after
                    // it starts a line, so its markers are escaped. In a heading (one line), and when
                    // only breaks follow it, it is <br>; a block of one break and no marker writes
                    // nothing (the line <br> is the empty block).
                    unit++;
                    if (item.Text == ParaText.Line)
                    {
                        // A mark the text after a \ break does not go on with closes before the break:
                        // its marker at the next line's start closes nothing (and * and a space are a bullet).
                        var tail = Tail(plain, unit);
                        line.Add(closer ?? "");
                        var goes = titled || tail;
                        for (var k = open.Count - 1; !goes && k >= 0; k--)
                        {
                            if (Resumes(flow, i, end, specs, MarkKeys[open[k]], link)) continue;
                            Shut(line, open[k]);
                            open.RemoveAt(k);
                        }

                        line.Add(!titled && !tail ? "\\\n" : plain.Length > 1 || Prefix(shape).Length > 0 ? "<br>" : "");
                        br = true;
                        closer = null;
                        lead = !titled && !tail;
                        number = false;
                        map.Add(i);
                        content.Add(item.Text);
                        continue;
                    }

                    color = color || item.Props.Get(SpecTable.Color) != null;
                    var address = item.Props.Get(SpecTable.Link);
                    if (address != null && !SpecTable.SafeLink(address))
                    {
                        var loss = Html.LinkLoss(address);
                        if (!losses.Contains(loss)) losses.Add(loss);
                        address = null;
                    }

                    // A space right after a <br> (no code span or link edge first, which the reader
                    // would stop at) is left out, as br says.
                    if (br && item.Text == " " && item.Props.Get(SpecTable.Code) == null && address == link) continue;
                    br = false;

                    // The marks the character wants; a space never opens emphasis, but a space
                    // in code does (a backtick comes first). A code span closes before any other look
                    // changes, and opens again inside it.
                    var coded = item.Props.Get(SpecTable.Code) != null;
                    var wants = new List<int>();
                    var same = true;
                    for (var m = 0; m < CodeMark; m++)
                    {
                        if (item.Props.Get(MarkKeys[m]) != null && (m >= Emphasis || item.Text != " " || coded || open.Contains(m))) wants.Add(m);
                        same = same && wants.Contains(m) == open.Contains(m);
                    }

                    if (closer != null && (!coded || !same || address != link))
                    {
                        line.Add(closer);
                        closer = null;
                    }

                    // A link closes the marks before its edge; they open again inside, or after it.
                    if (address != link)
                    {
                        // A ! just ahead of a link would make it an image.
                        if (bang && address != null) line.Cut(1);
                        if (bang && address != null) line.Add("\\!");
                        Closed(line, open, link);
                        if (address != null) line.Add("[");
                        link = address;
                    }

                    // Marks close last opened first. New ones open longest run first, so a shorter
                    // one nests inside it; on a tie in Nesting's order (so text a person wrote as
                    // <u>~~x~~</u> writes back as itself and stays editable).
                    for (var k = open.Count - 1; k >= 0; k--)
                    {
                        if (wants.Contains(open[k])) continue;
                        Shut(line, open[k]);
                        open.RemoveAt(k);
                    }

                    var runs = new List<int>();
                    for (var k = 0; k < wants.Count; k++) runs.Add(open.Contains(wants[k]) ? -1 : Run(flow, i, end, MarkKeys[wants[k]], specs));
                    for (var next = Outer(wants, runs); next >= 0; next = Outer(wants, runs))
                    {
                        Put(line, line.Length, MarkOpens[wants[next]]);
                        open.Add(wants[next]);
                        runs[next] = -1;
                    }

                    // A code span opens innermost, with one backtick more than the longest run in its
                    // text, and a space inside each end when it has more than one backtick or its text
                    // starts and ends with a space (the reader drops one at each end).
                    if (coded && closer == null)
                    {
                        var held = Held(flow, i, end, specs);
                        var fence = "`";
                        while (Ordinal.IndexOf(held, fence, 0) >= 0) fence += "`";
                        var pad = fence.Length > 1 || (held[0] == ' ' && held[held.Length - 1] == ' ' && Ordinal.Trim(held).Length > 0) ? " " : "";
                        line.Add(fence + pad);
                        closer = pad + fence;
                    }

                    if (item.Text == "$" && !coded) literals.Add(line.Length);
                    bang = item.Text == "!" && !coded;
                    // A < that would start a mark's tag or a <br> is escaped, a ~ beside another ~ (~~
                    // is strikethrough), a ` a backtick follows or a code span's fence ends just before
                    // (either would read as a code span's fence), and a _
                    // that could open or close emphasis where it is written (snake_case stays).
                    // So is one that starts a typed list or style comment, which the reader would take for the item's
                    // style where it ends a line (after a line break too), but only when the comment has one look: a
                    // mark inside it (<!-- **list**: x -->) writes its tags there, and the reader takes no such comment.
                    var comment = (Ordinal.At(plain, ListOpen, unit) || Ordinal.At(plain, StyleOpen, unit)) && OneLook(flow, i, end, CommentLength(plain, unit), specs);
                    var tag = item.Text == "<" && (IsTag(plain, unit) >= 0 || Br(plain, unit) > 0 || comment);
                    var tilde = item.Text == "~" && ((line.Length > 0 && line.At(line.Length - 1) == '~') || (unit + 1 < plain.Length && plain[unit + 1] == '~'));
                    var tick = item.Text == "`" && (i < ticks || (line.Length > 0 && line.At(line.Length - 1) == '`' && (line.Length < 2 || line.At(line.Length - 2) != '\\')));
                    var under = item.Text == "_" && Flanking(line.Length > 0 ? line.At(line.Length - 1) : ' ', After(flow, i, end, specs)) != 0;

                    // A & that starts a digit's reference (&#50;) is escaped, so it never reads as that digit; any other &
                    // stays as typed (&#x; is text). A digit right after an equation's closing $ is written as its
                    // reference (&#50; for 2): a $ a digit follows closes no math.
                    var amp = item.Text == "&" && IsDigitReference(plain, unit);
                    var cited = !coded && delims.Count > 0 && delims[delims.Count - 1] == line.Length - 1 && Digits.IndexOf(item.Text[0]) >= 0;
                    line.Add(coded ? item.Text : cited ? "&#" + ((int)item.Text[0]).ToString() + ";" : tag || tilde || tick || under || amp ? "\\" + item.Text : Escaped(item.Text, lead && (!titled || item.Text == "<"), number && !titled));
                    number = (lead || number) && Digits.IndexOf(item.Text[0]) >= 0;
                    lead = lead && item.Text == " ";
                    map.Add(i);
                    content.Add(item.Text);
                }

                line.Add(closer ?? "");
                Closed(line, open, link);
                var block = Dollars(line.Text, literals, delims, scanned);
                joined += line.Joined;
                if (color) Lose(losses, "color", b + 1);
                var prefix = Prefix(shape);
                var style = Style(shape);
                block = block.Length > 0 ? prefix + block + style : style.Length > 0 ? prefix + style.Substring(1) : prefix.Length > 0 ? prefix.Substring(0, prefix.Length - 1) : EmptyBlock;

                // The level of a paragraph that is no list item: a comment line right above it, which a viewer hides.
                var level = IsList(shape) ? 1 : SpecTable.LevelOf(shape.Get(SpecTable.Level));
                if (level > 1 && whole) Lose(losses, "indent", b + 1);
                else if (level > 1) block = LevelOpen + SpecTable.LevelValue(level) + " -->\n" + block;
                if (IsList(shape) && shape.Get(SpecTable.Level) == null && shape.Get(SpecTable.Restart) != null && !whole) block = RestartLine + "\n" + block;
                text.Add((b == 0 ? "" : unclosed + "\n\n") + block);
                unclosed = Unclosed(block, b == 0);
            }

            // The resources block: a line "[label]: src" per data: picture, in a table's cells too, each once and sorted.
            var defined = new List<string>();
            Define(objects, defined, losses);
            var resources = "";
            for (var i = 0; i < defined.Count; i++) resources += "\n" + defined[i];
            resources = resources.Length == 0 ? "" : ResourcesLine + resources;
            var written = new Written(text.Text, content.Text, map, starts, losses, objects);
            written.Resources = resources;
            written.Joined = joined;
            written.Scanned = scanned[0];
            return written;
        }

        /// <summary>
        /// A $ opens math when the next unit is neither a space nor a $; the reader also never opens
        /// at one just after a bare $ that opened nothing (a run of them). Pandoc's rule, shared by
        /// the writer and the reader.
        /// </summary>
        public static bool Opens(string text, int i)
        {
            return text[i] == '$' && i + 1 < text.Length && text[i + 1] != ' ' && text[i + 1] != '$';
        }

        /// <summary>A $ closes math when the unit before it is neither a space nor a \ and no digit follows it.</summary>
        public static bool Closes(string text, int j)
        {
            return text[j] == '$' && j > 0 && text[j - 1] != ' ' && text[j - 1] != '\\' && (j + 1 == text.Length || Digits.IndexOf(text[j + 1]) < 0);
        }

        /// <summary>
        /// The numbers of the blocks, counted from 1, whose items meet what <paramref name="touched"/>
        /// holds in this flow. A block runs from its break to the next block's break, and the end
        /// counts: a break typed at its end cuts it short, so it changed too. A block whose object's
        /// own flow was touched (its source) changed too.
        /// </summary>
        public static List<int> BlocksUnder(Flow flow, SpecTable specs, Touched touched)
        {
            var blocks = new List<int>();
            var starts = ParaText.Starts(flow, specs);
            for (var b = 0; b < starts.Count; b++)
            {
                var end = b + 1 < starts.Count ? starts[b + 1] : flow.Items.Count;
                var hit = touched.Has(flow.Path) && starts[b] < touched.To(flow.Path) && touched.From(flow.Path) <= end;
                for (var i = starts[b] + 1; !hit && i < end; i++) hit = flow.Items[i].Kind == ItemKind.Object && touched.Within(flow.Path + "/" + flow.Items[i].Id);
                if (hit) blocks.Add(b + 1);
            }

            return blocks;
        }

        // The heading level of a line: its leading #, when there are 1 to 6 of them and a space
        // or the line's end comes next. 0 for any other line.
        private static int Level(string line)
        {
            var hashes = 0;
            while (hashes < line.Length && hashes < 7 && line.Substring(hashes, 1) == "#") hashes++;
            return hashes >= 1 && hashes <= 6 && (hashes == line.Length || line.Substring(hashes, 1) == " ") ? hashes : 0;
        }

        // A heading's prefix: as many # as its level. "" for a paragraph, and for any level but
        // "1" to "6", so such a value writes as a paragraph.
        private static string Hashes(string level)
        {
            var n = level == SpecTable.Title ? 1 : level == SpecTable.Subtitle ? 2 : level != null && level.Length == 1 ? "123456".IndexOf(level[0]) + 1 : 0;
            return "######".Substring(0, n);
        }

        // The length of a list marker at i of a line: -, * or +, or 1 to 9 digits and a dot. A
        // space or the line's end comes next. 0 for none.
        private static int Marker(string line, int i)
        {
            var n = 0;
            while (i + n < line.Length && n < 10 && Digits.IndexOf(line[i + n]) >= 0) n++;
            n = n >= 1 && n <= 9 && i + n < line.Length && (line[i + n] == '.' || line[i + n] == ')') ? n + 1 : 0;
            if (i < line.Length && "-*+".IndexOf(line[i]) >= 0) n = 1;
            return n > 0 && (i + n == line.Length || line[i + n] == ' ') ? n : 0;
        }

        // A block's markers, each with its space: "> "; the list's indent (two spaces a level) and
        // "- ", "1. " or, for a ")" suffix, "1) "; a heading's # and " ". A list type or heading
        // level the reader does not read writes none.
        internal static string Prefix(Props shape)
        {
            var list = shape.Get(SpecTable.List);
            var hashes = Hashes(shape.Get(SpecTable.Heading));
            var indent = "";
            for (var l = SpecTable.LevelOf(shape.Get(SpecTable.Level)); l > 1; l--) indent += "  ";
            return (shape.Get(SpecTable.Quote) != null ? "> " : "")
                + (IsList(shape) ? indent + (SpecTable.IsBullet(list) ? "- " : SpecTable.SuffixOf(list) == ")" ? "1) " : "1. ") : "")
                + (hashes.Length > 0 ? hashes + " " : "");
        }

        // A style Markdown lacks, as comments that end the block's line: a Title or Subtitle heading's
        // (" <!-- style: title -->", on a # or ## heading), then a list's (a counter but 1, no suffix, or a bullet
        // but Word's default: " <!-- list: a) -->", " <!-- list: square -->"). "" for any other block.
        private static string Style(Props shape)
        {
            var list = shape.Get(SpecTable.List);
            var heading = shape.Get(SpecTable.Heading);
            var named = heading == SpecTable.Title || heading == SpecTable.Subtitle ? " " + StyleOpen + heading + " -->" : "";
            var lacks = SpecTable.Ordered(list) ? list != "number" && list != "1)" : SpecTable.IsBullet(list) && list != "bullet";
            return named + (lacks ? " " + ListOpen + list + " -->" : "");
        }

        private static bool IsList(Props shape)
        {
            return SpecTable.IsList(shape.Get(SpecTable.List));
        }

        // Where a list item's style comment (Style) starts in line, at or after at: one that ends the line, after a space
        // or right at at, whose style fits the list the item's marker gives (numbered for a numbered item, a bullet style
        // for a bullet). The last such comment: a typed one before it is text (the writer escapes its <). -1 for none.
        private static int StyleAt(string line, int at, string marked)
        {
            var open = -1;
            for (var next = Ordinal.IndexOf(line, ListOpen, at); next >= 0; next = Ordinal.IndexOf(line, ListOpen, next + 1)) open = next;
            var style = open >= at && open + ListOpen.Length <= line.Length - 4 && Ordinal.IndexOf(line, " -->", open) == line.Length - 4 ? line.Substring(open + ListOpen.Length, line.Length - 4 - open - ListOpen.Length) : null;
            var fits = SpecTable.Ordered(marked) ? SpecTable.Ordered(style) : marked == "bullet" && SpecTable.IsBullet(style);
            return fits && (open == at || line[open - 1] == ' ') ? open : -1;
        }

        // The closing line, after a line feed, that a block leaves its last fence open without; "" for
        // any other block. Written only ahead of a next block, so it never reads as code. Line by line:
        // a block may hold a fence and then text, as a locked block written apart from its paragraph's
        // text does (PR #249 review: reading only the first and last lines took that for an open fence).
        // head: the block starts the file, where the reader takes a --- line up to the next --- or ...
        // line as front matter, never as fences (PR #249 review: a fence-like line in the YAML left
        // the writer closing a fence that was never open). Reads by offsets, copying no line.
        private static string Unclosed(string block, bool head)
        {
            var fence = "";
            var from = head ? PastFrontMatter(block) : 0;
            while (from <= block.Length)
            {
                var end = Ordinal.IndexOf(block, "\n", from);
                if (end < 0) end = block.Length;
                if (fence.Length == 0) fence = FenceIn(block, from, end);
                else if (ShutsIn(block, from, end, fence)) fence = "";
                from = end + 1;
            }

            return fence.Length > 0 ? "\n" + fence : "";
        }

        // Where the text after a front matter that opens the block starts; 0 for none.
        private static int PastFrontMatter(string block)
        {
            var first = Ordinal.IndexOf(block, "\n", 0);
            if (!Three(block, 0, first < 0 ? block.Length : first, '-')) return 0;
            for (var from = 4; from < block.Length;)
            {
                var end = Ordinal.IndexOf(block, "\n", from);
                if (end < 0) end = block.Length;
                if (Three(block, from, end, '-') || Three(block, from, end, '.')) return end + 1;
                from = end + 1;
            }

            return 0;
        }

        // True when the line text[from..end) is three of c and nothing else, as a front matter's edges are.
        private static bool Three(string text, int from, int end, char c)
        {
            return end - from == 3 && text[from] == c && text[from + 1] == c && text[from + 2] == c;
        }

        // The fence a line opens: its run of three or more ` or ~; "" for none. A backtick
        // fence's info string holds no backtick, or the line opens no fence (CommonMark 4.5; PR #229
        // review: such a line swallowed the rest of the file as code).
        private static string FenceOf(string line)
        {
            return FenceIn(line, 0, line.Length);
        }

        // FenceOf for the line text[from..end).
        private static string FenceIn(string text, int from, int end)
        {
            while (from < end && text[from] <= ' ') from++;
            var run = 0;
            while (from + run < end && (text[from] == '`' || text[from] == '~') && text[from + run] == text[from]) run++;
            if (run < 3) return "";
            if (text[from] == '`') for (var k = from + run; k < end; k++) if (text[k] == '`') return "";
            return text.Substring(from, run);
        }

        // Where the code span whose backtick run starts at i ends, past a closing run of as many
        // backticks; -1 for none (CommonMark).
        private static int Code(string text, int i)
        {
            var run = Run(text, i);
            for (var j = i + run; j < text.Length; j += Run(text, j) > 0 ? Run(text, j) : 1) if (Run(text, j) == run) return j + run;
            return -1;
        }

        private static int Run(string text, int i)
        {
            var run = 0;
            while (i + run < text.Length && text[i + run] == '`') run++;
            return run;
        }

        // True when the line closes the fence: only its character, at least as many.
        private static bool Shuts(string line, string fence)
        {
            return ShutsIn(line, 0, line.Length, fence);
        }

        // Shuts for the line text[from..end).
        private static bool ShutsIn(string text, int from, int end, string fence)
        {
            while (from < end && text[from] <= ' ') from++;
            while (end > from && text[end - 1] <= ' ') end--;
            if (end - from < fence.Length) return false;
            for (var k = from; k < end; k++) if (text[k] != fence[0]) return false;
            return true;
        }

        // The line with the runs open at a link's edge, an object or the block's end closed: the
        // marks, last opened first (Shut), then the link. Empties open.
        private static void Closed(Line line, List<int> open, string link)
        {
            for (var k = open.Count - 1; k >= 0; k--) Shut(line, open[k]);
            open.Clear();
            if (link != null) line.Add("](" + Url(link) + ")");
        }

        // The line with mark m closed: emphasis before the spaces that end it (a marker beside a
        // space does not close), a tag at the end.
        private static void Shut(Line line, int m)
        {
            var cut = line.Length - (m < Emphasis ? line.Spaces : 0);
            while (m < Emphasis && cut > 0 && line.At(cut - 1) == ' ') cut--;
            Put(line, cut, MarkShuts[m]);
        }

        // The line with a marker put in at the index at. A bare ~ just before a ~~ is escaped: ~~~ is not one.
        private static void Put(Line line, int at, string marker)
        {
            var bare = marker[0] == '~' && at > 0 && line.At(at - 1) == '~';
            var slashes = 0;
            while (bare && at - 2 - slashes >= 0 && line.At(at - 2 - slashes) == '\\') slashes++;
            bare = bare && slashes % 2 == 0;
            if (bare) line.Insert(at - 1, "\\");
            line.Insert(bare ? at + 1 : at, marker);
        }

        // The Markdown of one block as Write makes it. Adding to a string copies it, which takes the
        // square of a long paragraph's length on .NET; this keeps the last 256 to 512 units in a
        // short tail, where the writer reads back and puts in markers, and the rest as Chunks. The
        // spaces that end the line are only counted (spaces), so emphasis closes before a long run
        // of them, and a ! is cut, with no copy back. A read or a put further back (more than 256
        // backslashes in a row) joins it all first: right, only slower. Joined counts the units
        // such joins copied back, for a test.
        private sealed class Line
        {
            private const string Blanks = "                                ";
            private readonly Chunks done = new Chunks();
            private string tail = "";
            private int settled;
            private int spaces;

            public int Length { get { return this.settled + this.tail.Length + this.spaces; } }

            /// <summary>How many spaces end the line, at least: those only counted.</summary>
            public int Spaces { get { return this.spaces; } }

            public int Joined { get; private set; }

            // The line, joined once: that copy is the one every line makes, so Joined leaves it out.
            public string Text
            {
                get
                {
                    this.Spill();
                    var joined = this.Joined;
                    this.Join();
                    this.Joined = joined;
                    return this.tail;
                }
            }

            public char At(int index)
            {
                if (index >= this.settled + this.tail.Length) return ' ';
                if (index < this.settled) this.Join();
                return this.tail[index - this.settled];
            }

            public void Add(string text)
            {
                var end = text.Length;
                while (end > 0 && text[end - 1] == ' ') end--;
                if (end == 0)
                {
                    this.spaces += text.Length;
                    return;
                }

                this.Spill();
                this.Append(text.Substring(0, end));
                this.spaces = text.Length - end;
            }

            public void Insert(int at, string text)
            {
                var bare = this.settled + this.tail.Length;
                if (at >= bare)
                {
                    var after = this.Length - at;
                    this.spaces = at - bare;
                    this.Spill();
                    this.Append(text);
                    this.spaces = after;
                    return;
                }

                if (at < this.settled) this.Join();
                var cut = at - this.settled;
                this.tail = this.tail.Substring(0, cut) + text + this.tail.Substring(cut);
            }

            // Takes off the last count units.
            public void Cut(int count)
            {
                var counted = count < this.spaces ? count : this.spaces;
                this.spaces -= counted;
                count -= counted;
                if (count == 0) return;
                if (count > this.tail.Length) this.Join();
                this.tail = this.tail.Substring(0, this.tail.Length - count);
            }

            // The counted spaces written out.
            private void Spill()
            {
                while (this.spaces > 0)
                {
                    var n = this.spaces < Blanks.Length ? this.spaces : Blanks.Length;
                    this.Append(Blanks.Substring(0, n));
                    this.spaces -= n;
                }
            }

            private void Append(string text)
            {
                this.tail += text;
                if (this.tail.Length < 512) return;
                var keep = this.tail.Length - 256;
                this.done.Add(this.tail.Substring(0, keep));
                this.settled += keep;
                this.tail = this.tail.Substring(keep);
            }

            private void Join()
            {
                if (this.settled == 0) return;
                this.Joined += this.settled;
                this.tail = this.done.Text + this.tail;
                this.done.Clear();
                this.settled = 0;
            }
        }

        // An object's Markdown, or null when the text cannot hold it. An equation whose source
        // the reader would read back the same: not empty, no space at its ends, no $ and no \ at its
        // end (a digit after it is written as its reference); a Display one alone in a paragraph with no markers is $$, its source
        // and $$ on lines of their own, when its source holds no $$. A horizontal line alone in such a paragraph. A SMILES alone in a paragraph with no markers,
        // with a source of one line and no backtick. An image with a safe src. A table alone in
        // such a paragraph, with a row and a column. A note never. A locked object (raw) is its source.
        private static string Form(Item item, string source, bool alone, SpecTable specs)
        {
            if (item.Props.Get(SpecTable.Locked) != null) return source != null && source.Length > 0 ? source : null;
            if (item.Type == TableGrid.Type) return alone && source != null ? Pipe(source, specs) ?? HtmlTable(source, specs) : null;
            var last = source.Length > 0 ? source[source.Length - 1] : ' ';
            if (item.Type == Equation && alone && item.Props.Get(SpecTable.Display) != null && Ordinal.Trim(source).Length > 0 && Ordinal.IndexOf(source, "$$", 0) < 0) return "$$\n" + source + "\n$$";
            if (item.Type == Equation && source.Length > 0 && source[0] != ' ' && last != ' ' && last != '\\' && source.IndexOf('$') < 0) return "$" + source + "$";
            if (item.Type == Smiles && alone && source.Length > 0 && source.IndexOf('`') < 0) return Fence + "\n" + source + "\n```";
            if (item.Type == Rule) return alone ? "---" : null;
            var src = item.Props.Get("src");
            if (item.Type != Image || src == null || !SpecTable.SafeImage(src)) return null;

            var alt = item.Props.Get("alt") ?? "";
            var written = "";
            for (var i = 0; i < alt.Length; i++) written += ("\\[]".IndexOf(alt[i]) >= 0 ? "\\" : "") + alt.Substring(i, 1);
            return "![" + written + "]" + (Ordinal.At(src, "data:", 0) ? "[" + Label(src) + "]" : "(" + Url(src) + ")");
        }

        // A picture's label: "img-" and two hashes of its data, so the same picture has one label in every save and on
        // every host. Each hash stays below 2^37, so a double holds it exactly on .NET and in JavaScript alike.
        private static string Label(string src)
        {
            double a = 0;
            double b = 0;
            for (var i = 0; i < src.Length; i++)
            {
                a = ((a * 31) + (int)src[i]) % 1000000007;
                b = ((b * 37) + (int)src[i]) % 1000000007;
            }

            return LabelOpen + a.ToString() + "-" + b.ToString();
        }

        // Adds "[label]: src" for each data: picture of the items (in a table's cells too) to lines, once each and
        // sorted. Two pictures with one label add a loss line.
        private static void Define(List<Item> items, List<string> lines, List<string> losses)
        {
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var src = item.Props.Get("src");
                if (item.Type == TableGrid.Type && item.Text != null) foreach (var code in TableGrid.Codes(item.Text)) Define(TableGrid.Items(code), lines, losses);

                if (item.Type != Image || item.Props.Get(SpecTable.Locked) != null || src == null || !Ordinal.At(src, "data:", 0) || !SpecTable.SafeImage(src)) continue;
                var line = "[" + Label(src) + "]: " + src;
                var at = 0;
                while (at < lines.Count && string.CompareOrdinal(lines[at], line) < 0) at++;
                var label = line.Substring(0, line.IndexOf(']') + 1);
                if (at < lines.Count && lines[at] == line) continue;
                if (((at < lines.Count && Ordinal.At(lines[at], label, 0)) || (at > 0 && Ordinal.At(lines[at - 1], label, 0))) && !losses.Contains(ImageId)) losses.Add(ImageId);
                lines.Insert(at, line);
            }
        }

        // A table's grid source as a pipe table: row 1, the delimiter line, then the other
        // rows. A cell is its one paragraph's Markdown between "| " and " |", a line break as <br>
        // and | as \|. Null when a cell has more than one paragraph, a shaped one (a heading, a
        // list, a quote) or an object (critic F3: its source may hold a | or a line): HtmlTable writes that table.
        private static string Pipe(string source, SpecTable specs)
        {
            var rows = source.Split('\n');
            var text = "";
            for (var r = 0; r < rows.Length; r++)
            {
                var cells = rows[r].Split('\t');
                var line = "|";
                var rule = "|";
                for (var c = 0; c < cells.Length; c++)
                {
                    var items = TableGrid.Items(cells[c]);
                    var paragraphs = 0;
                    for (var i = 0; i < items.Count; i++) paragraphs += items[i].Kind == ItemKind.Break ? 1 : items[i].Kind == ItemKind.Object ? 2 : 0;
                    if (paragraphs > 1 || Prefix(items[0].Props).Length > 0 || items[0].Props.Get(SpecTable.Level) != null) return null;
                    var cell = CellText(items, specs).Replace("\\\n", "<br>").Replace("|", "\\|");
                    line += " " + cell + " |";
                    rule += " --- |";
                }

                text += (r == 0 ? "" : "\n") + line + (r == 0 ? "\n" + rule : "");
            }

            return text;
        }

        // A table's grid source as an HTML table whose cells hold Markdown blocks, apart by blank
        // lines, as GitHub and CommonMark viewers show them: <table>, then per row <tr>, its cells
        // and </tr>, then </table>, each on a line of its own. A cell is <td>, a blank line, its
        // blocks, a blank line and </td>; an empty one is <td></td>. Row 1 is a row like the rest.
        private static string HtmlTable(string source, SpecTable specs)
        {
            var text = "<table>";
            var rows = source.Split('\n');
            for (var r = 0; r < rows.Length; r++)
            {
                text += "\n<tr>";
                var cells = rows[r].Split('\t');
                for (var c = 0; c < cells.Length; c++)
                {
                    var cell = CellText(TableGrid.Items(cells[c]), specs);
                    text += cell.Length == 0 ? "\n<td></td>" : "\n<td>\n\n" + cell + "\n\n</td>";
                }

                text += "\n</tr>";
            }

            return text + "\n</table>";
        }

        // A cell's items as Markdown blocks, as Write writes a flow: "" for one empty paragraph.
        private static string CellText(List<Item> items, SpecTable specs)
        {
            if (items.Count == 1 && items[0].Props.Count == 0) return "";
            var flow = new Flow("cell");
            flow.Items.Clear();
            flow.Items.AddRange(items);
            return Write(flow, specs, null).Text;
        }

        // A cell's Markdown as its code (TableGrid.Code): its blocks, read as Read reads text, objects
        // and nested tables too, depth tables deep. A picture named by a label gets its data once the whole text is read (Resolve).
        private static string CellCode(string text, List<string> losses, int depth)
        {
            var read = Parse(text, false, null, depth);
            var items = read.Items;
            for (var i = 0; i < read.Losses.Count; i++) if (!losses.Contains(read.Losses[i])) losses.Add(read.Losses[i]);
            if (items.Count == 0) items.Add(Item.OfBreak(Props.Empty));
            return TableGrid.Code(items);
        }

        // A pipe cell's text as its code: one paragraph, a <br> not escaped a line break.
        private static string PipeCode(string cell, List<string> losses)
        {
            var text = "";
            for (var i = 0; i < cell.Length; i++)
            {
                if (cell[i] == '\\' && i + 1 < cell.Length) text += cell.Substring(i++, 2);
                else if (Ordinal.IndexOf(cell, "<br>", i) == i) { text += ParaText.Line; i += 3; }
                else text += cell.Substring(i, 1);
            }

            var items = new List<Item> { Item.OfBreak(Props.Empty) };
            Inline(text, items, losses);
            return TableGrid.Code(items);
        }

        // The rows of an HTML table HtmlTable writes, from line start: each a list of cell codes.
        // Null when the lines are not exactly that shape (HtmlShape), or in a cell depth tables deep that holds no more
        // (TableGrid.Deepest). end is the line of </table>.
        private static List<List<string>> HtmlRows(string[] lines, int start, List<string> losses, int depth, out int end)
        {
            end = -1;
            if (start >= lines.Length || lines[start] != "<table>") return null;
            if (depth >= TableGrid.Deepest && !losses.Contains(TableDepth)) losses.Add(TableDepth);
            if (depth >= TableGrid.Deepest) return null;
            // A local, not `out end` passed on: Cs2Jsc 1.1.25 fails converting this method that way (UNK0001, achieveai/NScript#218).
            int shut;
            var shape = HtmlShape(lines, start, out shut);
            if (shape == null) return null;
            end = shut;
            var rows = new List<List<string>>();
            for (var r = 0; r < shape.Count; r++)
            {
                var row = new List<string>();
                for (var c = 0; c < shape[r].Count; c += 2)
                {
                    var body = new Chunks();
                    for (var k = shape[r][c]; k >= 0 && k < shape[r][c + 1]; k++) body.Add((k > shape[r][c] ? "\n" : "") + lines[k]);
                    row.Add(shape[r][c] < 0 ? TableGrid.Empty : CellCode(body.Text, losses, depth + 1));
                }

                rows.Add(row);
            }

            return rows;
        }

        // The shape of an HTML table HtmlTable writes, from line start, reading no cell: per row, each cell's first body
        // line and the line after its last (-1 and -1 for an empty cell). Null when the lines are not exactly that shape;
        // end is the line of </table>. A table that is not that shape so costs one pass, not a read of its cells: a nest
        // whose closing lines are broken was read again from each inner <table> line, at each depth (review round 2).
        private static List<List<int>> HtmlShape(string[] lines, int start, out int end)
        {
            end = -1;
            if (start >= lines.Length || lines[start] != "<table>") return null;
            var rows = new List<List<int>>();
            var i = start + 1;
            while (i < lines.Length && lines[i] == "<tr>")
            {
                var row = new List<int>();
                for (i++; i < lines.Length && lines[i] != "</tr>"; i++)
                {
                    if (lines[i] == "<td></td>")
                    {
                        row.Add(-1);
                        row.Add(-1);
                        continue;
                    }

                    // Its </td> by depth: a cell may hold a table HtmlTable wrote, whose cells open and close too.
                    var close = i + 1;
                    for (var open = 1; close < lines.Length; close++)
                    {
                        if (lines[close] == "<td>") open++;
                        if (lines[close] == "</td>" && --open == 0) break;
                    }

                    if (lines[i] != "<td>" || close >= lines.Length || close < i + 4 || lines[i + 1].Length > 0 || lines[close - 1].Length > 0) return null;
                    row.Add(i + 2);
                    row.Add(close - 1);
                    i = close;
                }

                if (i >= lines.Length || row.Count == 0) return null;
                rows.Add(row);
                i++;
            }

            if (i >= lines.Length || lines[i] != "</table>" || rows.Count == 0) return null;
            end = i;
            return rows;
        }

        // True when a line and the one after it start a pipe table: a row with cells, then a delimiter line.
        private static bool IsTable(string line, string next)
        {
            return line.Length > 0 && line[0] == '|' && Cells(line).Count > 0 && next != null && IsRule(next);
        }

        // A pipe-table line's cells (GFM). It splits at each | that is not escaped, past the
        // first and before a last one; a cell loses one space at each end. \| is a |; any other
        // backslash and the character after it stay as they are, for the cell's inline Markdown.
        private static List<string> Cells(string line)
        {
            var cells = new List<string>();
            var cell = "";
            for (var i = 1; i < line.Length; i++)
            {
                if (line[i] == '\\' && i + 1 < line.Length)
                {
                    cell += line[i + 1] == '|' ? "|" : line.Substring(i, 2);
                    i++;
                }
                else if (line[i] != '|')
                {
                    cell += line.Substring(i, 1);
                }
                else
                {
                    cells.Add(Unpadded(cell));
                    cell = "";
                }
            }

            if (Ordinal.Trim(cell).Length > 0) cells.Add(Unpadded(cell));
            return cells;
        }

        // A cell without one space at each end.
        private static string Unpadded(string cell)
        {
            var from = cell.Length > 0 && cell[0] == ' ' ? 1 : 0;
            var to = cell.Length > from && cell[cell.Length - 1] == ' ' ? cell.Length - 1 : cell.Length;
            return cell.Substring(from, to - from);
        }

        // A pipe-table line as a grid row of width cell codes: padded with empty ones, and cut, with the
        // loss line TableCells, past width.
        private static string Row(string line, int width, List<string> losses)
        {
            var cells = Cells(line);
            if (cells.Count > width && !losses.Contains(TableCells)) losses.Add(TableCells);
            var row = "";
            for (var c = 0; c < width; c++) row += (c > 0 ? "\t" : "") + (c < cells.Count ? PipeCode(cells[c], losses) : TableGrid.Empty);
            return row;
        }

        // A pipe table's delimiter line: cells of dashes, each with a colon at either end or none.
        private static bool IsRule(string line)
        {
            var cells = line.Length > 0 && line[0] == '|' ? Cells(line) : new List<string>();
            for (var c = 0; c < cells.Count; c++)
            {
                var rule = Ordinal.Trim(cells[c]);
                if (rule.Length == 0 || !SpecTable.Only(rule, 0, ":-") || rule.IndexOf('-') < 0) return false;
            }

            return cells.Count > 0;
        }

        // The line that closes display math opened at line i: i itself for $$x$$ on one line, else the next line of only
        // $$ before a blank line, with a line between; -1 when line i opens none.
        private static int DisplayEnd(string[] lines, int i)
        {
            var line = Ordinal.Trim(lines[i]);
            if (!Ordinal.At(line, "$$", 0)) return -1;
            if (line.Length > 4 && Ordinal.At(line, "$$", line.Length - 2))
            {
                var inner = line.Substring(2, line.Length - 4);
                return Ordinal.Trim(inner).Length > 0 && Ordinal.IndexOf(inner, "$$", 0) < 0 ? i : -1;
            }

            if (line != "$$") return -1;
            for (var j = i + 1; j < lines.Length && Ordinal.Trim(lines[j]).Length > 0; j++) if (Ordinal.Trim(lines[j]) == "$$") return j > i + 1 ? j : -1;
            return -1;
        }

        // Display math's LaTeX, from line i to its closing line end (DisplayEnd).
        private static string DisplaySource(string[] lines, int i, int end)
        {
            if (end == i)
            {
                var line = Ordinal.Trim(lines[i]);
                return Ordinal.Trim(line.Substring(2, line.Length - 4));
            }

            var text = "";
            for (var j = i + 1; j < end; j++) text += (text.Length > 0 ? " " : "") + Ordinal.Trim(lines[j]);
            return text;
        }

        // Each literal $ the reader could take as opening math gets a \, from the right: one
        // that touches an equation's $, or one where Opens holds and a later $ of the line Closes.
        // Opens looks only to the right, at text already final. One pass from the right: a \ put in
        // changes only its own $, which no longer closes, and the $ just before it, which now opens.
        // closes: some $ right of the one at hand closes; scan: the units left to look at for that.
        private static string Dollars(string line, List<int> literals, List<int> delims, int[] scanned)
        {
            var escaped = new List<bool>();
            for (var n = 0; n < literals.Count; n++) escaped.Add(false);
            var closes = false;
            var scan = line.Length - 1;
            var d = delims.Count - 1;
            for (var n = literals.Count - 1; n >= 0; n--)
            {
                var p = literals[n];
                var after = n + 1 < literals.Count && escaped[n + 1] ? literals[n + 1] : -1;
                for (; scan > p; scan--)
                {
                    scanned[0]++;
                    closes = closes || (scan != after && Closes(line, scan));
                }
                while (d >= 0 && delims[d] > p + 1) d--;
                var next = after == p + 1 ? '\\' : p + 1 < line.Length ? line[p + 1] : ' ';
                escaped[n] = (d >= 0 && (delims[d] == p + 1 || delims[d] == p - 1)) || (p + 1 < line.Length && next != ' ' && next != '$' && closes);
            }

            var text = new Chunks();
            var from = 0;
            for (var n = 0; n < literals.Count; n++)
            {
                if (!escaped[n]) continue;
                text.Add(line.Substring(from, literals[n] - from) + "\\");
                from = literals[n];
            }

            text.Add(line.Substring(from));
            return text.Text;
        }

        // A link's address as the reader takes it back: with \ ( and ) escaped.
        private static string Url(string address)
        {
            // The runs between the units that take a \, each copied in one piece (Chunks), not unit by unit.
            Chunks url = null;
            var from = 0;
            for (var i = 0; i < address.Length; i++)
            {
                if ("\\()".IndexOf(address[i]) < 0) continue;
                if (url == null) url = new Chunks();
                if (i > from) url.Add(address.Substring(from, i - from));
                url.Add("\\");
                from = i;
            }

            if (url == null) return address;
            if (address.Length > from) url.Add(address.Substring(from));
            return url.Text;
        }

        // Adds a block to the loss line of a look: "align: block 6", then "align: blocks 2, 6".
        private static void Lose(List<string> losses, string look, int block)
        {
            for (var i = 0; i < losses.Count; i++)
            {
                if (Ordinal.IndexOf(losses[i], look + ": ", 0) != 0) continue;
                losses[i] = losses[i].Replace(": block ", ": blocks ") + ", " + block;
                return;
            }

            losses.Add(look + ": block " + block);
        }

        // A paragraph's text as characters, after its markers. As in CommonMark, \x is a literal x
        // when x is ASCII punctuation; a \ before anything else, or at the end, is itself.
        // ** turns bold on and off; with an odd number of them, the last one is literal. * (italic)
        // and ~~ (strikethrough) open before a character that is not a space when a closer comes
        // later, and close after one; <u> <sup> <sub> <mark> open when their closing tag comes
        // later. A marker that does neither is its text. A run of backticks with a run as long
        // later is a code span: its text is code. A <br> (or <br/>, <br />) is a line break.
        // [text](address) is a link when a ] that is no escape ends the text, a ( comes right
        // after it and a ) ends the address, with ( and ) inside it in pairs. A blank address
        // leaves the text plain; one that is not http, https or mailto too, with a loss line.
        // ![alt](src) with a src is an image when it is safe, else nothing and the loss line
        // ImageSrc. A $ that Opens, not just after a bare $ that opened nothing, starts an
        // equation whose source runs raw to the first $ that Closes. Objects take no look.
        // The text is cleaned first, as all text entering the model is.
        private static void Inline(string text, List<Item> items, List<string> losses)
        {
            text = ParaText.Plain(ParaText.Clean(text));

            // units: each a character, null for a marker or ParaText.Island for the next of
            // objects; links: the address it is in, or null. dollar: the last unit was a bare $.
            // tokens: a marker unit's IsToken, else -1.
            var units = new List<string>();
            var tokens = new List<int>();
            var flanks = new List<int>();
            var links = new List<string>();
            var objects = new List<Item>();
            string link = null;
            var close = -1;
            var end = -1;
            var dollar = false;
            var i = 0;
            while (i < text.Length)
            {
                if (i == close)
                {
                    i = end + 1;
                    close = -1;
                    link = null;
                    continue;
                }

                // An image, or an equation: one object unit; an unsafe image, none.
                var shut = close < 0 && text[i] == '!' && i + 1 < text.Length && text[i + 1] == '[' ? Close(text, i + 1) : -1;
                var named = shut < 0 && close < 0 && text[i] == '!' && i + 1 < text.Length && text[i + 1] == '[' ? Named(text, i + 1) : -1;
                var stop = shut < 0 ? -1 : End(text, shut + 1);
                var src = stop < 0 ? "" : Unescaped(text.Substring(shut + 2, stop - shut - 2));
                var next = -1;
                Item found = null;
                if (Ordinal.Trim(src).Length > 0)
                {
                    var alt = Unescaped(text.Substring(i + 2, shut - i - 2));
                    if (SpecTable.SafeImage(src)) found = Item.OfObject(null, Image, Props.Empty.With("src", src).With("alt", ParaText.Alt(alt)), "");
                    else if (!losses.Contains(ImageSrc)) losses.Add(ImageSrc);
                    next = stop + 1;
                }
                else if (named >= 0)
                {
                    // A picture named by its label: Resolve gives it its src.
                    var label = text.IndexOf(']', named + 2);
                    found = Item.OfObject(null, Image, Props.Empty.With("src", "\u0001" + text.Substring(named + 2, label - named - 2)).With("alt", ParaText.Alt(Unescaped(text.Substring(i + 2, named - i - 2)))), "");
                    next = label + 1;
                }
                else if (!dollar && Opens(text, i))
                {
                    var j = i + 1;
                    while (j < text.Length && !Closes(text, j)) j++;
                    if (j < text.Length) found = Item.OfObject(null, Equation, Props.Empty, text.Substring(i + 1, j - i - 1));
                    next = j < text.Length ? j + 1 : -1;
                }

                dollar = false;
                if (found != null) objects.Add(found);
                if (found != null) units.Add(ParaText.Island);
                if (found != null) links.Add(null);
                if (next >= 0) i = next;
                if (next >= 0) continue;

                // A code span: its text is code, with no markup and no escape inside it, less a space
                // at each end when it has both and is not all spaces (CommonMark).
                var code = text[i] != '`' || (i > 0 && text[i - 1] == '`') ? -1 : Code(text, i);
                if (close >= 0 && code > close) code = -1;
                if (code >= 0)
                {
                    var run = Run(text, i);
                    var held = text.Substring(i + run, code - run - i - run);
                    if (held.Length > 1 && held[0] == ' ' && held[held.Length - 1] == ' ' && Ordinal.Trim(held).Length > 0) held = held.Substring(1, held.Length - 2);
                    Toggle(units, tokens, flanks, links, 2 * CodeMark, link);
                    for (var c = 0; c < held.Length; c++) units.Add(held.Substring(c, 1));
                    for (var k = links.Count; k < units.Count; k++) links.Add(link);
                    Toggle(units, tokens, flanks, links, 2 * CodeMark + 1, link);
                    i = code;
                    continue;
                }

                // A <br> is a line break; the spaces after it go.
                var br = Br(text, i);
                if (br > 0)
                {
                    units.Add(ParaText.Line);
                    links.Add(link);
                    i += br;
                    while (i < text.Length && text[i] == ' ' && i != close) i++;
                    continue;
                }

                if (close < 0 && text[i] == '[')
                {
                    close = Close(text, i);
                    end = close < 0 ? -1 : End(text, close + 1);
                    if (end >= 0)
                    {
                        var address = Unescaped(text.Substring(close + 2, end - close - 2));
                        var blank = Ordinal.Trim(address).Length == 0;
                        // An address with DEL is no link either: no snapshot holds one (DocJson.Read), so the block
                        // stays locked text, as for an unsafe scheme (PR #249 review). A C0 control never gets here:
                        // Inline's Clean dropped it (a tab or a line feed as a space), and a file read locks a block
                        // that holds one (Normal). The control check reads only, so it goes first, and the loss is
                        // built once.
                        var refused = !blank && (SpecTable.FirstControl(address) >= 0 || !SpecTable.SafeLink(address));
                        link = blank || refused ? null : address;
                        var loss = refused ? Html.LinkLoss(address) : null;
                        if (loss != null && !losses.Contains(loss)) losses.Add(loss);
                        i++;
                        continue;
                    }

                    close = -1;
                }

                // A digit's reference (&#48; to &#57;) is that digit: the writer's form of one right after an equation.
                if (IsDigitReference(text, i))
                {
                    units.Add(Digits.Substring(((text[i + 2] - '0') * 10) + text[i + 3] - '0' - 48, 1));
                    links.Add(link);
                    dollar = false;
                    i += 5;
                    continue;
                }

                var token = IsToken(text, i);
                for (var k = tokens.Count; k < units.Count; k++) tokens.Add(-1);
                for (var k = flanks.Count; k < units.Count; k++) flanks.Add(0);
                units.Add(token >= 0 ? null : text.Substring(Width(text, i) == 2 ? i + 1 : i, 1));
                tokens.Add(token);
                flanks.Add(Flank(text, i, Width(text, i)));
                links.Add(link);
                dollar = text[i] == '$';
                i += Width(text, i);
            }

            for (var k = tokens.Count; k < units.Count; k++) tokens.Add(-1);
            var toggles = Toggles(tokens, flanks);
            var on = new bool[MarkOpens.Length];
            var n = 0;
            for (var u = 0; u < units.Count; u++)
            {
                var look = Props.Empty.With(SpecTable.Link, links[u]);
                for (var m = 0; m < MarkOpens.Length; m++)
                {
                    if (on[m]) look = look.With(ReadKeys[m], SpecTable.On);
                }

                if (units[u] == ParaText.Island)
                {
                    items.Add(objects[n++]);
                }
                else if (units[u] != null)
                {
                    // A line break is never code: the writer ends a code span before it.
                    items.Add(Item.OfChar(units[u], units[u] == ParaText.Line ? look.With(SpecTable.Code, null) : look));
                }
                else if (toggles[u])
                {
                    on[tokens[u] / 2] = !on[tokens[u] / 2];
                }
                else
                {
                    var literal = tokens[u] % 2 == 0 ? MarkOpens[tokens[u] / 2] : MarkShuts[tokens[u] / 2];
                    for (var c = 0; c < literal.Length; c++) items.Add(Item.OfChar(literal.Substring(c, 1), look));
                }
            }
        }

        // A marker unit for a code span's edge: the token, after the lists catch up with the units.
        private static void Toggle(List<string> units, List<int> tokens, List<int> flanks, List<string> links, int token, string link)
        {
            for (var k = tokens.Count; k < units.Count; k++) tokens.Add(-1);
            for (var k = flanks.Count; k < units.Count; k++) flanks.Add(0);
            units.Add(null);
            tokens.Add(token);
            flanks.Add(0);
            links.Add(link);
        }

        // Which marker units turn their mark on or off (Inline). Bold: all of its markers but an
        // odd last one. Emphasis: an opener (flank 1) with a closer (flank 2) later; while on, the
        // next closer (__ and _ too, by their own flanks). A tag: an opening tag with its closing
        // tag later; while on, that closing tag. A code span's edges always (Inline matched them).
        private static bool[] Toggles(List<int> tokens, List<int> flanks)
        {
            var toggles = new bool[tokens.Count];
            var bolds = 0;
            for (var u = 0; u < tokens.Count; u++)
            {
                if (tokens[u] == 0) bolds++;
            }

            bolds -= bolds % 2;
            for (var m = 0; m < MarkOpens.Length; m++)
            {
                var flanked = m < Emphasis || m >= Underscore;
                var on = false;
                for (var u = 0; u < tokens.Count; u++)
                {
                    if (tokens[u] < 0 || tokens[u] / 2 != m) continue;
                    if (m == CodeMark)
                    {
                        toggles[u] = true;
                        continue;
                    }

                    if (m == 0)
                    {
                        toggles[u] = bolds-- > 0;
                        continue;
                    }

                    var opens = flanked ? (flanks[u] & 1) != 0 : tokens[u] % 2 == 0;
                    var closes = flanked ? (flanks[u] & 2) != 0 : tokens[u] % 2 == 1;
                    if (on)
                    {
                        toggles[u] = closes;
                        on = !closes;
                        continue;
                    }

                    var later = false;
                    for (var v = u + 1; opens && !later && v < tokens.Count; v++) later = tokens[v] >= 0 && tokens[v] / 2 == m && (flanked ? (flanks[v] & 2) != 0 : tokens[v] % 2 == 1);
                    toggles[u] = opens && later;
                    on = toggles[u];
                }
            }

            return toggles;
        }

        // 1 when the token at i of width w may open emphasis (a character that is not a space
        // follows), plus 2 when it may close it (one precedes). A _ or __ by Flanking.
        private static int Flank(string text, int i, int w)
        {
            if (text[i] == '_') return Flanking(i > 0 ? text[i - 1] : ' ', i + w < text.Length ? text[i + w] : ' ');
            return (i + w < text.Length && text[i + w] != ' ' ? 1 : 0) + (i > 0 && text[i - 1] != ' ' ? 2 : 0);
        }

        // CommonMark's rule for a _ run between prev and next (a space for the line's edge): 1
        // when it may open (left-flanking, and not right-flanking or after punctuation), plus 2
        // when it may close. So snake_case and 2_000 stay text. ASCII punctuation only.
        private static int Flanking(char prev, char next)
        {
            var blankBefore = prev <= ' ';
            var blankAfter = next <= ' ';
            var markBefore = Punctuation.IndexOf(prev) >= 0;
            var markAfter = Punctuation.IndexOf(next) >= 0;
            var left = !blankAfter && (!markAfter || blankBefore || markBefore);
            var right = !blankBefore && (!markBefore || blankAfter || markAfter);
            return (left && (!right || markBefore) ? 1 : 0) + (right && (!left || markAfter) ? 2 : 0);
        }

        // The ] that ends a link's text from the [ at i, when a ( comes right after it: its index.
        // -1 when another [ or the text's end comes first, or no ( follows.
        private static int Close(string text, int i)
        {
            for (var j = i + 1; j < text.Length; j += Width(text, j))
            {
                if (text[j] == '[') return -1;
                if (text[j] == ']') return j + 1 < text.Length && text[j + 1] == '(' ? j : -1;
            }

            return -1;
        }

        // The ] that ends a picture's alt text from the [ at i, when its label follows: [img- and only a-z 0-9 - up
        // to a ]. -1 for none.
        private static int Named(string text, int i)
        {
            for (var j = i + 1; j < text.Length; j += Width(text, j))
            {
                if (text[j] == '[') return -1;
                if (text[j] != ']') continue;
                if (!Ordinal.At(text, "[" + LabelOpen, j + 1)) return -1;
                var k = j + 2 + LabelOpen.Length;
                while (k < text.Length && (Digits.IndexOf(text[k]) >= 0 || text[k] == '-' || (text[k] >= 'a' && text[k] <= 'z'))) k++;
                return k < text.Length && text[k] == ']' && k > j + 2 + LabelOpen.Length ? j : -1;
            }

            return -1;
        }

        // The ) that ends the address whose ( is at from, with ( and ) inside it in pairs. -1 for none.
        private static int End(string text, int from)
        {
            var depth = 0;
            for (var j = from; j < text.Length; j += Width(text, j))
            {
                if (text[j] == '(') depth++;
                if (text[j] == ')' && --depth == 0) return j;
            }

            return -1;
        }

        // Text with each escape as the character it stands for.
        private static string Unescaped(string text)
        {
            // The runs between escapes, each copied in one piece (Chunks); an escape's \ is left out and the unit it
            // escapes starts the next run.
            Chunks plain = null;
            var from = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (!IsEscape(text, i)) continue;
                if (plain == null) plain = new Chunks();
                if (i > from) plain.Add(text.Substring(from, i - from));
                from = i + 1;
                i++;
            }

            if (plain == null) return text;
            if (text.Length > from) plain.Add(text.Substring(from));
            return plain.Text;
        }

        // How many units the token at i takes: 2 for an escape, a marker's length, else 1.
        private static int Width(string text, int i)
        {
            var token = IsToken(text, i);
            return IsEscape(text, i) ? 2 : token < 0 ? 1 : token % 2 == 0 ? MarkOpens[token / 2].Length : MarkShuts[token / 2].Length;
        }

        // &#48; to &#57; at i: a digit's character reference.
        private static bool IsDigitReference(string text, int i)
        {
            if (i + 4 >= text.Length || text[i] != '&' || text[i + 1] != '#' || text[i + 4] != ';') return false;
            var tens = text[i + 2];
            var ones = text[i + 3];
            return (tens == '4' && (ones == '8' || ones == '9')) || (tens == '5' && ones >= '0' && ones <= '7');
        }

        // A \ before ASCII punctuation, which stands for that character.
        private static bool IsEscape(string text, int i)
        {
            return text[i] == '\\' && i + 1 < text.Length && Punctuation.IndexOf(text[i + 1]) >= 0;
        }

        // The marker at i: 2 m for mark m's opening marker, 2 m + 1 for its closing one (a closing
        // tag), else -1. ** is read before *, __ before _. A backtick is none: Inline reads code
        // spans.
        private static int IsToken(string text, int i)
        {
            for (var m = 0; m < CodeMark; m++)
            {
                if (Ordinal.At(text, MarkOpens[m], i)) return 2 * m;
                if (m >= Emphasis && Ordinal.At(text, MarkShuts[m], i)) return 2 * m + 1;
            }

            if (Ordinal.At(text, "__", i)) return 2 * Underscore;
            return text[i] == '_' ? 2 * Underscore + 2 : -1;
        }

        // The mark whose tag starts the text at i, or -1 (the writer escapes its <).
        private static int IsTag(string text, int i)
        {
            var token = IsToken(text, i);
            return token >= 2 * Emphasis && token < 2 * CodeMark ? token / 2 : -1;
        }

        // One character as Markdown. \ * [ and ] always. After only spaces in the block's text
        // (lead), # < - + and > would begin a marker or the empty block's <br>; after spaces and
        // digits (number), a dot would end a number's marker. Looked up by code unit: a .NET
        // string search is by culture, and finds a soft hyphen in any text.
        private static string Escaped(string unit, bool lead, bool number)
        {
            var c = unit[0];
            var escape = "\\*[]".IndexOf(c) >= 0 || (lead && "#<-+>".IndexOf(c) >= 0) || (number && (c == '.' || c == ')'));
            return escape ? "\\" + unit : unit;
        }

        // The markers at the start of a line, as Read takes them: the shape they give, the text
        // after them, and whether there was any.
        private sealed class Markers
        {
            public readonly Props Shape;
            public readonly string Rest;
            public readonly bool Marked;

            // Where the text after the markers starts.
            public readonly int At;

            public Markers(string line)
            {
                var shape = Props.Empty;
                var at = 0;
                if (line.Length > 0 && line[0] == '>')
                {
                    shape = shape.With(SpecTable.Quote, SpecTable.On);
                    at = line.Length > 1 && line[1] == ' ' ? 2 : 1;
                }

                var spaces = 0;
                while (at + spaces < line.Length && line[at + spaces] == ' ') spaces++;
                var marker = Marker(line, at + spaces);
                if (marker > 0)
                {
                    var level = (spaces - spaces % 2) / 2 + 1;
                    shape = shape.With(SpecTable.List, "-*+".IndexOf(line[at + spaces]) >= 0 ? "bullet" : line[at + spaces + marker - 1] == ')' ? "1)" : "number")
                        .With(SpecTable.Level, SpecTable.LevelValue(level));
                    at = Math.Min(at + spaces + marker + 1, line.Length);
                }

                // An item's style comment ends its line (Style): it gives the style, numbered for a numbered item and a
                // bullet style for a bullet.
                var end = line.Length;
                var open = StyleAt(line, at, shape.Get(SpecTable.List));
                if (open >= 0)
                {
                    shape = shape.With(SpecTable.List, line.Substring(open + ListOpen.Length, line.Length - 4 - open - ListOpen.Length));
                    end = open == at ? at : open - 1;
                }

                var hashes = Level(line.Substring(at));
                if (hashes > 0)
                {
                    shape = shape.With(SpecTable.Heading, hashes.ToString());
                    at = Math.Min(at + hashes + 1, line.Length);

                    // A Title or Subtitle heading's style comment ends what is left (Style): on a # heading a title,
                    // on a ## one a subtitle.
                    var named = hashes == 1 ? SpecTable.Title : hashes == 2 ? SpecTable.Subtitle : null;
                    var comment = named == null ? null : StyleOpen + named + " -->";
                    if (comment != null && end - at >= comment.Length && line.Substring(end - comment.Length, comment.Length) == comment
                        && (end - comment.Length == at || line[end - comment.Length - 1] == ' '))
                    {
                        shape = shape.With(SpecTable.Heading, named);
                        end = end - comment.Length == at ? at : end - comment.Length - 1;
                    }
                }

                this.Shape = shape;
                this.Rest = line.Substring(at, Math.Max(end - at, 0));
                this.Marked = at > 0;
                this.At = at;
            }
        }
    }
}
