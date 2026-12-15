namespace Editor.Core.Surface
{
    using Editor.Core.Model;

    /// <summary>
    /// A table's style and Word's Table Style Options, as props on the table object (the item that
    /// holds its height). The style is <see cref="Key"/>: plain, grid, header or banded; none is
    /// header, Word's default. Each option is on or off, none its default: header row and banded
    /// rows on, first column and total row off. A nested table has its own props, so it never takes
    /// its holder's look. The look of each cell (<see cref="Cell"/>) is inline CSS, the same for the
    /// view and a copy for Word.
    /// </summary>
    public static class TableStyle
    {
        public const string Key = "tstyle";
        public const string Plain = "plain";
        public const string Grid = "grid";
        public const string Header = "header";
        public const string Banded = "banded";

        /// <summary>The styles, and their names on the page.</summary>
        public static readonly string[] Styles = { Plain, Grid, Header, Banded };
        public static readonly string[] Names = { "Plain", "Grid", "Header", "Banded" };

        /// <summary>The options' keys, the words Markdown writes for them, their names on the page, and their defaults.</summary>
        public static readonly string[] Options = { "t-header", "t-first", "t-banded", "t-total" };
        public static readonly string[] Words = { "header-row", "first-col", "banded-rows", "total-row" };
        public static readonly string[] OptionNames = { "Header row", "First column", "Banded rows", "Total row" };
        private static readonly bool[] Defaults = { true, false, true, false };

        public const int HeaderRow = 0;
        public const int FirstCol = 1;
        public const int BandedRows = 2;
        public const int TotalRow = 3;

        /// <summary>The table's style: its <see cref="Key"/>, or header for none or one this build does not know.</summary>
        public static string StyleOf(Props table)
        {
            var style = table.Get(Key);
            return IndexOf(Styles, style) < 0 ? Header : style;
        }

        /// <summary>True when the option at <paramref name="option"/> is on for the table.</summary>
        public static bool On(Props table, int option)
        {
            var value = table.Get(Options[option]);
            return value == "on" ? true : value == "off" ? false : Defaults[option];
        }

        /// <summary>The value a Set gives an option to turn it <paramref name="on"/>: "" (none) for its default.</summary>
        public static string OptionValue(int option, bool on)
        {
            return on == Defaults[option] ? "" : on ? "on" : "off";
        }

        /// <summary>The value a Set gives the style: "" (none) for header.</summary>
        public static string StyleValue(string style)
        {
            return style == Header || IndexOf(Styles, style) < 0 ? "" : style;
        }

        /// <summary>
        /// The style as Markdown keeps it in the table's comment line: the style, then the words of
        /// the options that are on, or "none" for no option ("grid header-row first-col"). Null for
        /// the default look, so most tables write no comment.
        /// </summary>
        public static string Text(Props table)
        {
            var style = StyleOf(table);
            var same = style == Header;
            var words = "";
            for (var o = 0; o < Options.Length; o++)
            {
                same = same && On(table, o) == Defaults[o];
                if (On(table, o)) words += " " + Words[o];
            }

            return same ? null : style + (words.Length == 0 ? " none" : words);
        }

        /// <summary>
        /// The props a style text (<see cref="Text"/>) gives a table, each null where it is the
        /// default. The style is the first word; a text that names no option keeps the default
        /// options; a word it does not know is left out.
        /// </summary>
        public static Props Read(Props props, string text)
        {
            var words = text.Split(' ');
            var style = Header;
            var on = new bool[Options.Length];
            var named = false;
            var first = true;
            for (var w = 0; w < words.Length; w++)
            {
                if (words[w].Length == 0) continue;
                if (first && IndexOf(Styles, words[w]) >= 0) style = words[w];
                first = false;
                var option = IndexOf(Words, words[w]);
                if (option >= 0) on[option] = true;
                named = named || option >= 0 || words[w] == "none";
            }

            props = props.With(Key, StyleValue(style) == "" ? null : style);
            for (var o = 0; o < Options.Length; o++)
            {
                var value = OptionValue(o, named ? on[o] : Defaults[o]);
                props = props.With(Options[o], value == "" ? null : value);
            }

            return props;
        }

        /// <summary>
        /// True when two style texts (<see cref="Text"/>) give a table the same look and the first holds only words
        /// <see cref="Read"/> knows: a style first, then options or "none". Each may be "" (the default look).
        /// </summary>
        public static bool Same(string text, string other)
        {
            var words = text.Split(' ');
            var first = true;
            for (var w = 0; w < words.Length; w++)
            {
                if (words[w].Length == 0) continue;
                var known = (first && IndexOf(Styles, words[w]) >= 0) || IndexOf(Words, words[w]) >= 0 || words[w] == "none";
                if (!known) return false;
                first = false;
            }

            return Text(Read(Props.Empty, text)) == Text(Read(Props.Empty, other));
        }

        /// <summary>
        /// The look of the cell at <paramref name="row"/>, <paramref name="col"/> of a table of
        /// <paramref name="rows"/> rows, as inline CSS: its borders, its fill and its weight, which
        /// it always sets so a nested table never takes its holder's bold. <paramref name="word"/>
        /// gives solid colours (Word takes no alpha); else they are see-through, for a light or a dark page.
        /// </summary>
        public static string Cell(Props table, int row, int col, int rows, bool word)
        {
            var style = StyleOf(table);
            var header = On(table, HeaderRow) && row == 0;
            var total = !header && On(table, TotalRow) && row == rows - 1;
            var data = row - (On(table, HeaderRow) ? 1 : 0);
            var band = !header && !total && On(table, BandedRows) && data >= 0 && data % 2 == 0;
            var bold = header || total || (On(table, FirstCol) && col == 0);
            var accent = style == Header || style == Banded;
            var line = Colour(accent, accent ? 55 : 60, word);
            var css = style == Grid || style == Header ? "border: 1px solid " + line + ";"
                : style == Plain ? "border: 0; border-top: 1px solid " + line + "; border-bottom: 1px solid " + line + ";"
                : "border: 0;";
            if (header && style != Header) css += " border-bottom: 2px solid " + Colour(accent, 100, word) + ";";
            if (total) css += " border-top: 2px solid " + Colour(accent, 100, word) + ";";
            if (header && style == Header) css += " background: " + Colour(true, 30, word) + ";";
            if (band) css += " background: " + Colour(accent, style == Banded ? 18 : 10, word) + ";";
            return css + " font-weight: " + (bold ? "700" : "400") + ";";
        }

        // Word's Accent 1 blue, or a grey, at alpha percent: rgba, or for Word the solid colour it gives on white.
        private static string Colour(bool accent, int alpha, bool word)
        {
            var r = accent ? 68 : 128;
            var g = accent ? 114 : 128;
            var b = accent ? 196 : 128;
            if (!word) return "rgba(" + r + ", " + g + ", " + b + ", " + (alpha >= 100 ? "1" : "0." + (alpha < 10 ? "0" : "") + alpha) + ")";
            return "#" + Hex(Blend(r, alpha)) + Hex(Blend(g, alpha)) + Hex(Blend(b, alpha));
        }

        private static int Blend(int value, int alpha)
        {
            return 255 - ((255 - value) * alpha + 50) / 100;
        }

        private static string Hex(int value)
        {
            const string digits = "0123456789abcdef";
            return digits.Substring(value / 16, 1) + digits.Substring(value % 16, 1);
        }

        private static int IndexOf(string[] values, string value)
        {
            for (var i = 0; i < values.Length; i++) if (values[i] == value) return i;
            return -1;
        }
    }
}
