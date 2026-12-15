namespace Editor.Core.Specs
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;

    /// <summary>
    /// The property rows. Model and Ops never name a property: they ask here.
    /// </summary>
    public sealed class SpecTable
    {
        /// <summary>The value of a property that is simply on.</summary>
        public const string On = "1";

        public const string Bold = "bold";

        public const string Italic = "italic";

        public const string Underline = "underline";

        /// <summary>A line through the text, as a look: not the struck text a delete leaves.</summary>
        public const string Strike = "strike";

        /// <summary>Superscript; it and <see cref="Sub"/> never meet on one character (Commands.Toggle).</summary>
        public const string Super = "sup";

        public const string Sub = "sub";

        public const string Highlight = "highlight";

        /// <summary>Inline code: drawn in a fixed-width font; Markdown writes it between backticks, inside the other marks.</summary>
        public const string Code = "code";

        /// <summary>The marks of text, as the toolbar and the formats name them: each on or off. Clear formatting takes them and the colour off.</summary>
        public static readonly string[] Marks = { Bold, Italic, Underline, Strike, Super, Sub, Highlight, Code };

        /// <summary>A paragraph's heading level, "1" to "6", on its break.</summary>
        public const string Heading = "heading";

        /// <summary>The Title style, a <see cref="Heading"/> value: Markdown writes it as a level-1 heading.</summary>
        public const string Title = "title";

        /// <summary>The Subtitle style, a <see cref="Heading"/> value: Markdown writes it as a level-2 heading.</summary>
        public const string Subtitle = "subtitle";

        /// <summary>A text colour, such as "red", drawn as data-color.</summary>
        public const string Color = "color";

        /// <summary>A link's address, drawn as data-link. It grows only inside: see <see cref="Between"/>.</summary>
        public const string Link = "link";

        /// <summary>
        /// A list item, on its paragraph's break: a bullet style (<see cref="Bullets"/>: "bullet", Word's
        /// default, or one glyph at every level), "number" (1. 2. 3.), or another numbered style, its
        /// counter (1, a, A, i or I) then its suffix (".", ")" or none), as "a)" or "I".
        /// </summary>
        public const string List = "list";

        /// <summary>A paragraph's indent level, "2" to "9" (<see cref="Levels"/>); none is level 1.</summary>
        public const string Level = "level";

        /// <summary>
        /// On a first-level list item: it starts a list of its own, though the list item right above has its value too
        /// (Word's Restart numbering at 1). A list command stops there, and it counts from 1 again. It does not go on to
        /// the paragraph Enter makes.
        /// </summary>
        public const string Restart = "restart";

        /// <summary>
        /// On a list item: the outline the Multilevel List menu put on it (<see cref="Outlines"/>), named by its values
        /// (<see cref="OutlineName"/>), such as "I. A. number a) i)". The list follows that outline while its items fit it, even with no first-level item to
        /// tell it by (Commands.OutlineOf); the Numbering menu takes it off the items it sets. Enter carries it. Only the
        /// live document holds it: Markdown and HTML write the values alone.
        /// </summary>
        public const string ListOutline = "outline";

        /// <summary>The deepest indent level.</summary>
        public const int Levels = 9;

        public const string Quote = "quote";

        /// <summary>A paragraph's alignment: "left", "center" or "right".</summary>
        public const string Align = "align";

        /// <summary>
        /// A merge of table cells: on a row, "span:" and a column id, so the cell
        /// at that row and column anchors it; the value names the far corner (TableGrid.Corner).
        /// </summary>
        public const string Span = "span:";

        /// <summary>
        /// On an object: nobody edits it in place, it moves or goes whole, and its
        /// source is kept as written, line feeds and tabs too (ParaText.Stored).
        /// </summary>
        public const string Locked = "locked";

        /// <summary>
        /// On an equation: Word's Display mode, drawn on a line of its own and centred while it is alone in its
        /// paragraph. Beside text it is inline, as Word makes it (Markdown <c>$$…$$</c>, HTML <c>math display="block"</c>).
        /// </summary>
        public const string Display = "display";

        private const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        private const string Letters = "abcdefghijklmnopqrstuvwxyz";

        private readonly List<PropSpec> rows = new List<PropSpec>();

        /// <summary>
        /// The rows of slice 1: bold, a delete, and the strike a delete gains. Slice 2 adds the
        /// heading, slice 3 the colour and the paragraph shapes. The colour's palette is what a
        /// text format keeps, and each name's hex is what an HTML reader takes as it.
        /// </summary>
        public static SpecTable Standard()
        {
            return new SpecTable()
                .Add(new PropSpec(Bold, true, false, null, false))
                .Add(new PropSpec(Italic, true, false, null, false))
                .Add(new PropSpec(Underline, true, false, null, false))
                .Add(new PropSpec(Strike, true, false, null, false))
                .Add(new PropSpec(Super, true, false, null, false))
                .Add(new PropSpec(Sub, true, false, null, false))
                .Add(new PropSpec(Highlight, true, false, null, false))
                .Add(new PropSpec(Code, true, false, null, false))
                .Add(new PropSpec("deleted:", false, true, "struck:", false))
                .Add(new PropSpec("struck:", false, false, null, false))
                .Add(new PropSpec(Heading, false, false, null, true))
                .Add(new PropSpec(Color, true, false, null, false, "red=#ff0000 blue=#0000ff"))
                .Add(new PropSpec(Link, false, false, null, false))
                .Add(new PropSpec(List, true, false, null, true))
                .Add(new PropSpec(Level, true, false, null, true))
                .Add(new PropSpec(Restart, false, false, null, true))
                .Add(new PropSpec(ListOutline, true, false, null, true))
                .Add(new PropSpec(Quote, true, false, null, true))
                .Add(new PropSpec(Align, true, false, null, true))
                .Add(new PropSpec(Span, false, false, null, false))
                .Add(new PropSpec(Locked, false, false, null, false));
        }

        public SpecTable Add(PropSpec row)
        {
            this.rows.Add(row);
            return this;
        }

        /// <summary>
        /// The text without its C0 control characters (U+0000 to U+001F, tab and line breaks among
        /// them) and DEL: what a stored link may hold, as Markdown cannot write the others into a
        /// link that reads back as itself. The same string when it holds none.
        /// </summary>
        public static string NoControls(string text)
        {
            var at = FirstControl(text);
            if (at < 0) return text;

            // The runs between controls, each added in one piece (Chunks), not unit by unit.
            var kept = new Chunks();
            var from = 0;
            for (; at < text.Length; at++)
            {
                if (text[at] >= ' ' && text[at] != '\u007F') continue;
                if (at > from) kept.Add(text.Substring(from, at - from));
                from = at + 1;
            }

            if (text.Length > from) kept.Add(text.Substring(from));
            return kept.Text;
        }

        /// <summary>Where the text's first C0 control character or DEL is (<see cref="NoControls"/>); -1 for none. Reads, copies nothing.</summary>
        public static int FirstControl(string text)
        {
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] < ' ' || text[i] == '\u007F') return i;
            }

            return -1;
        }

        /// <summary>An address a text format writes as a link: trimmed and in lower case, it starts with http://, https:// or mailto:; or it is a relative path by <see cref="SafeImage"/>'s rule.</summary>
        public static bool SafeLink(string address)
        {
            // Only the first 8 units can make a scheme, so only they are lowered, never a long address.
            var trimmed = Ordinal.Trim(address);
            var lower = Lower(trimmed.Length > 8 ? trimmed.Substring(0, 8) : trimmed);
            return Ordinal.IndexOf(lower, "http://", 0) == 0 || Ordinal.IndexOf(lower, "https://", 0) == 0 || Ordinal.IndexOf(lower, "mailto:", 0) == 0 || Relative(address);
        }

        /// <summary>The most units a data: image src may have: the product's 32,768, so a pasted picture never makes a file too big to save.</summary>
        public const int ImageUnits = 32768;

        /// <summary>The image cap of the playground and the demo, whose pictures are picked or pasted from files: 512 KiB.</summary>
        public const int PictureUnits = 524288;

        // Set by the page; 0 is ImageUnits. No initializer: NScript runs a static initializer at the class's first
        // use, which may come after the page set it, and would put it back.
        private static int imageCap;

        /// <summary>The image cap this host keeps (<see cref="SafeImage(string)"/>): <see cref="ImageUnits"/>, unless the page raises it before it opens an editor.</summary>
        public static int ImageCap
        {
            get { return imageCap > 0 ? imageCap : ImageUnits; }

            // Only Editor.Demo's pages set it (their own bundle); product code must not. The silo never sets it, so its
            // Markdown writes and reads pictures at ImageUnits, and a bigger one a raised page let in would not save.
            set { imageCap = value; }
        }

        /// <summary>
        /// An image address the editor keeps: a base64 PNG, JPEG, GIF or WebP data: URL of
        /// at most <see cref="ImageCap"/> units, or a relative path of at most 2,048 units, made only of A-Z a-z 0-9
        /// . _ ~ / % -, that does not start with //. Nothing else: it could load from another host.
        /// </summary>
        public static bool SafeImage(string src)
        {
            return SafeImage(src, ImageCap);
        }

        /// <summary>As <see cref="SafeImage(string)"/>, with a data: URL of at most <paramref name="cap"/> units.</summary>
        public static bool SafeImage(string src, int cap)
        {
            var at = src == null ? -1 : Ordinal.IndexOf(src, ";base64,", 0);
            var type = at < 0 ? "" : src.Substring(0, at);
            if (type == "data:image/png" || type == "data:image/jpeg" || type == "data:image/gif" || type == "data:image/webp") return src.Length <= cap && Only(src, at + 8, Upper + Letters + "0123456789+/=");
            return src != null && Relative(src);
        }

        // A relative path of at most 2,048 units, made only of A-Z a-z 0-9 . _ ~ / % -, that does not start with //.
        private static bool Relative(string path)
        {
            return path.Length > 0 && path.Length <= 2048 && Ordinal.IndexOf(path, "//", 0) != 0 && Only(path, 0, Upper + Letters + "0123456789._~/%-");
        }

        /// <summary>An image width the editor keeps: a whole number from 1 to 2000, in digits with no leading 0.</summary>
        public static bool SafeWidth(string width)
        {
            return width != null && width.Length > 0 && width.Length <= 4 && Only(width, 0, "0123456789") && width[0] != '0' && (width.Length < 4 || string.CompareOrdinal(width, "2000") <= 0);
        }

        /// <summary>True when every unit of <paramref name="text"/> from <paramref name="from"/> on is one of <paramref name="units"/>.</summary>
        public static bool Only(string text, int from, string units)
        {
            for (var i = from; i < text.Length; i++) if (units.IndexOf(text[i]) < 0) return false;
            return true;
        }

        /// <summary>ASCII capitals in lower case. Core runs as .NET and as script, which share no ToLower (achieveai/NScript#170).</summary>
        public static string Lower(string text)
        {
            // The runs between capitals, each added in one piece (Chunks), not unit by unit.
            Chunks lower = null;
            var from = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var k = Upper.IndexOf(text[i]);
                if (k < 0) continue;
                if (lower == null) lower = new Chunks();
                if (i > from) lower.Add(text.Substring(from, i - from));
                lower.Add(Letters.Substring(k, 1));
                from = i + 1;
            }

            if (lower == null) return text;
            if (text.Length > from) lower.Add(text.Substring(from));
            return lower.Text;
        }

        /// <summary>
        /// The bullet styles, as Word's Bullet Library: "bullet" (• then ◦ and ▪ a level deeper, Word's default) and
        /// one glyph at every level, ○ ■ ◆ ➢ ✓ (<see cref="BulletGlyphs"/>).
        /// </summary>
        public static readonly string[] Bullets = { "bullet", "circle", "square", "diamond", "arrow", "check" };

        /// <summary>The glyph each of <see cref="Bullets"/> draws at the first level.</summary>
        public static readonly string[] BulletGlyphs = { "\u2022", "\u25CB", "\u25A0", "\u25C6", "\u27A2", "\u2713" };

        /// <summary>A bullet list value: one of <see cref="Bullets"/>.</summary>
        public static bool IsBullet(string value)
        {
            for (var i = 0; i < Bullets.Length; i++) if (Bullets[i] == value) return true;
            return false;
        }

        /// <summary>Word's legal numbering, 1. 1.1. 1.1.1.: an item's number after those of the items it sits under, joined by dots.</summary>
        public const string Legal = "legal";

        /// <summary>
        /// Word's Multilevel List Library: each outline is the list value of each level, from level 1, and from its first
        /// again past its last (1. a. i. 1. a. i. ...). The first is the default a numbered item's Tab takes. No outline
        /// starts with a bullet style but Word's default, so the Bullet Library's glyphs stay one glyph at every level.
        /// Two may start with the same value (1. a. i. and 1. ◦ ▪): the items keep the one picked (<see cref="ListOutline"/>),
        /// and a list without a pick follows the first its values fit (Commands.OutlineOf).
        /// </summary>
        public static readonly string[][] Outlines =
        {
            new string[] { "number", "a.", "i." },
            new string[] { "1)", "a)", "i)" },
            new string[] { Legal },
            new string[] { "I.", "A.", "number", "a)", "i)" },
            new string[] { "A.", "number", "a)" },
            new string[] { "number", "circle", "square" },
            new string[] { "bullet" },
        };

        /// <summary>Outline <paramref name="outline"/>'s name: its values, a level each, by spaces ("number a. i.").</summary>
        public static string OutlineName(int outline)
        {
            var values = Outlines[outline];
            var name = values[0];
            for (var k = 1; k < values.Length; k++) name += " " + values[k];
            return name;
        }

        /// <summary>The outline named <paramref name="name"/> (<see cref="OutlineName"/>, <see cref="ListOutline"/>); -1 for none.</summary>
        public static int OutlineNamed(string name)
        {
            for (var t = 0; name != null && t < Outlines.Length; t++)
            {
                if (OutlineName(t) == name) return t;
            }

            return -1;
        }

        /// <summary>Outline <paramref name="outline"/>'s list value at a level (1 to <see cref="Levels"/>).</summary>
        public static string OutlineAt(int outline, int level)
        {
            var values = Outlines[outline];
            return values[(level - 1) % values.Length];
        }

        /// <summary>A list value the editor draws: a bullet style, "number", legal, or a counter of 1 a A i I and a suffix of . ) or none, but "1." (that is "number").</summary>
        public static bool IsList(string value)
        {
            if (IsBullet(value) || value == "number" || value == Legal) return true;
            return value != null && value.Length >= 1 && value.Length <= 2 && "1aAiI".IndexOf(value[0]) >= 0 && (value.Length == 1 || ".)".IndexOf(value[1]) >= 0) && value != "1.";
        }

        /// <summary>A numbered list value: any list but a bullet style.</summary>
        public static bool Ordered(string value)
        {
            return IsList(value) && !IsBullet(value);
        }

        /// <summary>The list value of a counter (1 a A i I) and a suffix (. ) or ""): "number" for 1 and ".".</summary>
        public static string ListOf(string counter, string suffix)
        {
            return counter == "1" && suffix == "." ? "number" : counter + suffix;
        }

        /// <summary>An ordered list value's counter, 1 a A i or I; "1" for "number" and legal.</summary>
        public static string CounterOf(string value)
        {
            return value == "number" || value == Legal ? "1" : value.Substring(0, 1);
        }

        /// <summary>An ordered list value's suffix, "." ")" or ""; "." for "number" and legal.</summary>
        public static string SuffixOf(string value)
        {
            return value == "number" || value == Legal ? "." : value.Substring(1);
        }

        /// <summary>A level row's value as 1 to <see cref="Levels"/>: "2" to "9", and 1 for none or any other value.</summary>
        public static int LevelOf(string value)
        {
            return value != null && value.Length == 1 && "23456789".IndexOf(value[0]) >= 0 ? "23456789".IndexOf(value[0]) + 2 : 1;
        }

        /// <summary>The level row's value of 1 to <see cref="Levels"/>: null for 1.</summary>
        public static string LevelValue(int level)
        {
            return level <= 1 ? null : Math.Min(level, Levels).ToString();
        }

        /// <summary>True for a property that changes how text or a paragraph looks: a known row that hides nothing and is no partner.</summary>
        public bool IsLook(string key)
        {
            var row = this.Find(key);
            return row != null && !row.Hides && !this.IsPartner(row);
        }

        /// <summary>The row of <paramref name="key"/>. Null for a property no row knows; it is kept and never read.</summary>
        public PropSpec Find(string key)
        {
            for (var i = 0; i < this.rows.Count; i++)
            {
                if (this.rows[i].Covers(key)) return this.rows[i];
            }

            return null;
        }

        /// <summary>The key that hides items for the delete <paramref name="id"/>.</summary>
        public string HideKey(string id)
        {
            for (var i = 0; i < this.rows.Count; i++)
            {
                if (this.rows[i].Hides) return this.rows[i].Key + id;
            }

            throw new InvalidOperationException("No property in the table hides items.");
        }

        /// <summary>
        /// The property <paramref name="key"/> gains when it meets new content: its row's
        /// partner, with the same id. Null when it gains none.
        /// </summary>
        public string PartnerOf(string key)
        {
            var row = this.Find(key);
            return row == null || row.Partner == null ? null : row.Partner + key.Substring(row.Key.Length);
        }

        /// <summary>Hidden: a hiding property is set, and its partner with the same id is not.</summary>
        public bool IsHidden(Props props)
        {
            for (var i = 0; i < props.Count; i++)
            {
                if (this.Hides(props, props.KeyAt(i), false)) return true;
            }

            return false;
        }

        /// <summary>
        /// The hiding properties an item is struck by: each met new content, so its partner is
        /// beside it. None for a hidden item.
        /// </summary>
        public List<string> StruckBy(Props props)
        {
            var keys = new List<string>();
            if (this.IsHidden(props)) return keys;

            for (var i = 0; i < props.Count; i++)
            {
                if (this.Hides(props, props.KeyAt(i), true)) keys.Add(props.KeyAt(i));
            }

            return keys;
        }

        /// <summary>Struck: not hidden, and a hiding property is set with its partner. An item with no hiding property is live.</summary>
        public bool IsStruck(Props props)
        {
            return this.StruckBy(props).Count > 0;
        }

        /// <summary>
        /// The properties of <paramref name="props"/> that continue: for text typed after them
        /// the character rows, or with <paramref name="block"/> the paragraph rows, for a new
        /// break after a paragraph's own.
        /// </summary>
        public Props Continued(Props props, bool block)
        {
            return this.Kept(props, row => row != null && row.Continues && row.Block == block);
        }

        /// <summary>
        /// The look of text typed between two characters: <paramref name="look"/>, and the link
        /// both carry when it is the same address. A link grows inside, never at its edges.
        /// </summary>
        public Props Between(Props look, Props before, Props after)
        {
            var link = before.Get(Link);
            return link != null && link == after.Get(Link) ? look.With(Link, link) : look;
        }

        /// <summary>The properties of <paramref name="props"/> that are not paragraph rows: what a run of text is drawn by.</summary>
        public Props Inline(Props props)
        {
            return this.Kept(props, row => row == null || !row.Block);
        }

        /// <summary>The paragraph rows of <paramref name="props"/>: the shape a break gives its paragraph.</summary>
        public Props Paragraph(Props props)
        {
            return this.Kept(props, row => row != null && row.Block);
        }

        // The rows of props whose spec (null for a key with no row) keep keeps.
        private Props Kept(Props props, Func<PropSpec, bool> keep)
        {
            var kept = Props.Empty;
            for (var i = 0; i < props.Count; i++)
            {
                if (keep(this.Find(props.KeyAt(i)))) kept = kept.With(props.KeyAt(i), props.ValueAt(i));
            }

            return kept;
        }

        /// <summary>
        /// The names of the rows of <paramref name="props"/> that change how a paragraph looks
        /// (<paramref name="block"/>) or a run of text, with a space between them.
        /// </summary>
        public string Shown(Props props, bool block)
        {
            var names = "";
            for (var i = 0; i < props.Count; i++)
            {
                var row = this.Find(props.KeyAt(i));
                if (row != null && row.Block == block && !row.Hides && !this.IsPartner(row)) names += (names.Length == 0 ? "" : " ") + row.Name;
            }

            return names;
        }

        // A partner has no look of its own: it shows as the struck piece it makes.
        private bool IsPartner(PropSpec row)
        {
            for (var i = 0; i < this.rows.Count; i++)
            {
                if (this.rows[i].Partner == row.Key) return true;
            }

            return false;
        }

        // True when key is a hiding property of props, and its partner is beside it or, for met false, is not.
        private bool Hides(Props props, string key, bool met)
        {
            var row = this.Find(key);
            if (row == null || !row.Hides) return false;

            var partner = this.PartnerOf(key);
            return (partner != null && props.Get(partner) != null) == met;
        }
    }
}
