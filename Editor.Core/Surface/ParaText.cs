namespace Editor.Core.Surface
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// A flow seen as paragraphs of visible text. A paragraph is named by where it starts: the
    /// index of its visible break, or -1 for text ahead of the first visible break. This is the
    /// one place that maps visible offsets to model offsets. Its text counts units: a visible
    /// character, or an island (an object that shows) as one <see cref="Island"/> (s5 step 1).
    /// </summary>
    public static class ParaText
    {
        /// <summary>An island in a paragraph's text: U+FFFC, the object replacement character.</summary>
        public const string Island = "\uFFFC";

        /// <summary>
        /// A line break inside a paragraph (Shift+Enter): U+2028, the line separator. It is a
        /// character like any other; the view draws it as a br, Markdown as a \ that ends the line.
        /// </summary>
        public const string Line = "\u2028";

        /// <summary>
        /// The start of every paragraph of the flow, in order. The -1 line, text ahead of the
        /// first visible break, is the flow's implicit start: an undo of Enter above the first
        /// paragraph hid item 0 while another seat typed after it. Its shape lives on that hidden
        /// break (<see cref="Head"/>), which a Move cannot carry (Commands.Move: an edge) and an
        /// Enter cannot reuse (Commands.Enter: above it, the line gets a break of its own).
        /// </summary>
        public static List<int> Starts(Flow flow, SpecTable specs)
        {
            var starts = new List<int>();
            var ahead = false;
            for (var i = 0; i < flow.Items.Count; i++)
            {
                if (IsVisibleBreak(flow, i, specs)) starts.Add(i);
                else if (starts.Count == 0 && flow.Items[i].Kind != ItemKind.Break && !specs.IsHidden(flow.Items[i].Props)) ahead = true;
            }

            // Items ahead of the first visible break are a paragraph while one of them shows, or
            // while no break shows. None shows after the undo of an Enter above the first
            // paragraph: its hidden break is item 0, and no empty paragraph stays there.
            if (ahead || starts.Count == 0) starts.Insert(0, -1);
            return starts;
        }

        /// <summary>The item that holds the paragraph's shape: its break, or on the -1 line its hidden first break; -1 for none.</summary>
        public static int Head(Flow flow, int start, SpecTable specs)
        {
            if (start >= 0) return start;
            var end = End(flow, start, specs);
            for (var i = 0; i < end; i++)
            {
                if (flow.Items[i].Kind == ItemKind.Break) return i;
            }

            return -1;
        }

        /// <summary>
        /// The paragraph that holds a model offset, as an index into <see cref="Starts"/>. An
        /// offset just ahead of a break is the end of the paragraph that break closes.
        /// </summary>
        public static int IndexAt(List<int> starts, int offset)
        {
            var index = 0;
            while (index + 1 < starts.Count && starts[index + 1] < offset) index++;
            return index;
        }

        /// <summary>Where the paragraph ends: the next visible break, or the end of the flow.</summary>
        public static int End(Flow flow, int start, SpecTable specs)
        {
            var end = start + 1;
            while (end < flow.Items.Count && !IsVisibleBreak(flow, end, specs)) end++;
            return end;
        }

        /// <summary>The paragraph's units as text: its visible characters, and <see cref="Island"/> for each island.</summary>
        public static string Text(Flow flow, int start, SpecTable specs)
        {
            var end = End(flow, start, specs);
            var text = new Chunks();
            for (var i = start + 1; i < end; i++)
            {
                if (IsUnit(flow.Items[i], specs)) text.Add(flow.Items[i].Kind == ItemKind.Object ? Island : flow.Items[i].Text);
            }

            return text.Text;
        }

        /// <summary>
        /// The source of an object in the flow at <paramref name="path"/>: the text of the first
        /// paragraph of the flow it owns there. "" when it owns none, or with no <paramref name="doc"/>.
        /// Never opens a flow: a write must not change the document.
        /// </summary>
        public static string Source(Doc doc, string path, Item obj, SpecTable specs)
        {
            return Read(doc, path + "/" + obj.Id, specs);
        }

        /// <summary>The first paragraph of the flow at path, "" for a flow nobody made, such as a new table cell. Opens no flow.</summary>
        public static string Read(Doc doc, string path, SpecTable specs)
        {
            for (var f = 0; doc != null && f < doc.Flows.Count; f++) if (doc.Flows[f].Path == path) return Text(doc.Flows[f], 0, specs);
            return "";
        }

        /// <summary>The model offset just after the first <paramref name="visible"/> units of the paragraph.</summary>
        public static int ToModel(Flow flow, int start, int visible, SpecTable specs)
        {
            var end = End(flow, start, specs);
            var offset = start + 1;
            for (var left = visible; left > 0; left--)
            {
                while (offset < end && !IsUnit(flow.Items[offset], specs)) offset++;
                if (offset == end) throw new ArgumentException("The paragraph at " + start + " has fewer than " + visible + " units.");
                offset++;
            }

            return offset;
        }

        /// <summary>The units of the paragraph ahead of a model offset.</summary>
        public static int ToVisible(Flow flow, int start, int offset, SpecTable specs)
        {
            var visible = 0;
            for (var i = start + 1; i < offset; i++)
            {
                if (IsUnit(flow.Items[i], specs)) visible++;
            }

            return visible;
        }

        /// <summary>
        /// The look of text typed over the items from..to: the properties that continue, from
        /// the first character it replaces, or else from the character ahead of it in its
        /// paragraph, or at the paragraph's start from the first character after it, up to the
        /// paragraph's end. Plain in an empty paragraph. Between two visible characters of the
        /// paragraph it also takes what <see cref="SpecTable.Between"/> adds for them.
        /// </summary>
        public static Props Look(Flow flow, int from, int to, SpecTable specs)
        {
            var before = Nearest(flow, from - 1, -1, specs);
            var after = Nearest(flow, to, 1, specs);
            var i = from;
            while (i < to && !IsText(flow.Items[i], specs)) i++;
            if (i == to) i = before >= 0 ? before : after;

            var look = i >= 0 ? specs.Continued(flow.Items[i].Props, false) : Props.Empty;
            return before >= 0 && after >= 0 ? specs.Between(look, flow.Items[before].Props, flow.Items[after].Props) : look;
        }

        /// <summary>A visible character: text with a look. An island is a unit but not text.</summary>
        public static bool IsText(Item item, SpecTable specs)
        {
            return item.Kind == ItemKind.Char && !specs.IsHidden(item.Props);
        }

        /// <summary>A unit of a paragraph's text: a visible character, or an island, which counts as one.</summary>
        public static bool IsUnit(Item item, SpecTable specs)
        {
            return (item.Kind == ItemKind.Char || item.Kind == ItemKind.Object) && !specs.IsHidden(item.Props);
        }

        /// <summary>
        /// Text from outside with each literal U+FFFC as U+FFFD: in a paragraph's text only an
        /// island is U+FFFC. Not a step of <see cref="Clean"/>: a read-back cleans text whose islands
        /// are U+FFFC.
        /// </summary>
        public static string Plain(string text)
        {
            // The runs between U+FFFC, each copied in one piece (Chunks), not unit by unit: a long paragraph's read
            // took the square of its length here. Text with none comes back as it is.
            Chunks plain = null;
            var from = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '\uFFFC') continue;
                if (plain == null) plain = new Chunks();
                if (i > from) plain.Add(text.Substring(from, i - from));
                plain.Add("\uFFFD");
                from = i + 1;
            }

            if (plain == null) return text;
            if (text.Length > from) plain.Add(text.Substring(from));
            return plain.Text;
        }

        /// <summary>
        /// An image's alt as the model holds it, the one rule for every way an alt comes in (a new
        /// image, the alt box, a paste, a read, a host's own check): cleaned as typed text and
        /// <see cref="Plain"/>; null for none, or for an alt that cleans to nothing, so the prop is
        /// off, never "".
        /// </summary>
        public static string Alt(string alt)
        {
            var clean = alt == null ? "" : Plain(Clean(alt));
            return clean.Length > 0 ? clean : null;
        }

        /// <summary>
        /// An object's source as the flow it owns stores it: cleaned as typed text, or, for a
        /// locked one (a raw block, whose file bytes a save keeps), as written, a lone CR or a NUL too: a save gives
        /// it back byte for byte.
        /// </summary>
        public static string Stored(Item item)
        {
            var text = item.Text ?? "";
            return Plain(item.Props.Get(SpecTable.Locked) != null ? text : Clean(text));
        }

        /// <summary>
        /// Text as the model holds it, the one step every entry of text takes: a no-break
        /// space, tab, line feed, vertical tab or form feed is a space; every other control
        /// character (U+0000 to U+001F: a carriage return, a NUL, ...) is dropped. An HTML parser
        /// gives none of them back as written. It changes exactly the units a snapshot refuses in
        /// text Markdown writes (DocJson.Check), so no entry of text can make one a tab cannot load.
        /// </summary>
        public static string Clean(string text)
        {
            // The runs of units kept as they are, each copied in one piece (Chunks), as Plain does. Text with nothing to
            // change comes back as it is.
            Chunks clean = null;
            var from = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c >= ' ' && c != '\u00A0') continue;
                var space = c == '\u00A0' || c == '\t' || c == '\n' || c == '\v' || c == '\f';
                if (clean == null) clean = new Chunks();
                if (i > from) clean.Add(text.Substring(from, i - from));
                if (space) clean.Add(" ");
                from = i + 1;
            }

            if (clean == null) return text;
            if (text.Length > from) clean.Add(text.Substring(from));
            return clean.Text;
        }

        // The nearest visible character from index on, going by step, inside its paragraph; -1 for none.
        private static int Nearest(Flow flow, int index, int step, SpecTable specs)
        {
            while (index >= 0 && index < flow.Items.Count && !IsVisibleBreak(flow, index, specs))
            {
                if (IsText(flow.Items[index], specs)) return index;
                index += step;
            }

            return -1;
        }

        private static bool IsVisibleBreak(Flow flow, int index, SpecTable specs)
        {
            return index < flow.Items.Count && flow.Items[index].Kind == ItemKind.Break && !specs.IsHidden(flow.Items[index].Props);
        }
    }
}
