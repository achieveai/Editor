namespace Editor.Core.Formats
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;

    /// <summary>
    /// The HTML of slice 4: every slice-3 look. A paragraph is a &lt;p&gt; or &lt;h1&gt;-&lt;h6&gt;
    /// on a line of its own, or a &lt;li&gt; in nested &lt;ul&gt; / &lt;ol&gt; lines; a quote is a
    /// &lt;blockquote&gt; line around a run of quoted paragraphs. Text is in &lt;a&gt;,
    /// &lt;b&gt;, a colour &lt;span&gt; and &lt;del&gt; for struck text. Hidden items are not
    /// written. Objects, given the document (slice 5 step 4): an equation is a math with its TeX
    /// annotation, an image an img with a safe src, a note a span data-note, a SMILES alone in a
    /// plain paragraph a figure data-smiles line, a horizontal line alone in one an hr line. The writer writes only what the reader keeps;
    /// the rest is a loss line.
    /// The reader reads text as a browser shows it, so what the writer wrote reads back as
    /// the same items, and so does HTML that looks the same.
    /// </summary>
    public sealed class Html : ITextFormat
    {
        public const string Format = "html";

        // The elements that make a block, and those that make an empty one when they hold no text.
        private const string Blocks = " p h1 h2 h3 h4 h5 h6 li pre div blockquote ul ol dl dt dd table tr td th section article header footer main nav aside figure address ";
        private const string Lines = " p h1 h2 h3 h4 h5 h6 li pre ";

        // Elements read as nothing, their text too.
        private const string Skipped = " head style script template noscript meta title xml o:p ";

        // The looks the model lacks, by the element that gives each. A table is read as a table,
        // and italic, underline, strikethrough, sub- and superscript and highlight as marks (PR #229).
        private const string Lacks = " small=size big=size ";

        // Each mark the writer writes as an element, by its key: the element (Tags).
        private const string MarkTags = " italic=i underline=u strike=s sup=sup sub=sub highlight=mark code=code ";

        // The fonts that mark code: Word draws its code (and our <code>) in one of them.
        private const string Fixed = "|consolas|courier|courier new|lucida console|monaco|menlo|monospace|cascadia code|cascadia mono|source code pro|fira code|jetbrains mono|sf mono|";

        // The colours that are the default, dropped with no loss line.
        private const string Blacks = " black #000 #000000 rgb(0,0,0) windowtext auto inherit initial currentcolor ";

        // The font weights that make text bold, and those that make it plain.
        private const string Heavy = " bold bolder 600 700 800 900 ";
        private const string Light = " normal lighter 100 200 300 400 500 ";

        // The white-space values that keep spaces and line feeds, as pre does.
        private const string Kept = " pre pre-wrap pre-line break-spaces ";

        // The order a paste's status names the looks it did not keep in, as a real Chromium copy shows them.
        private const string Order = "italic underline strikethrough subscript superscript code highlight size image";

        // The opening tags a block starts at in the text.
        private const string Starts = " p h1 h2 h3 h4 h5 h6 li figure ";

        // ASCII whitespace, the whitespace HTML collapses.
        private const string White = " \t\n\f\r";

        private readonly Func<string, IMarkupNode> parse;
        private readonly PropSpec colors;

        /// <param name="parse">The host's HTML parser: text to the node of its body.</param>
        /// <param name="specs">The seat's rows: the reader keeps the colours of its palette.</param>
        public Html(Func<string, IMarkupNode> parse, SpecTable specs)
        {
            this.parse = parse;
            this.colors = specs.Find(SpecTable.Color);
            if (this.colors == null) throw new InvalidOperationException("HTML needs a colour row.");
        }

        public string Name { get { return Format; } }

        /// <summary>
        /// The host's presentation MathML for an equation's LaTeX (the &lt;mrow&gt; KaTeX draws), or null. With one, a copy
        /// writes it beside the TeX annotation, so Word and other editors paste a real equation; Core draws no math.
        /// </summary>
        public Func<string, string> Presentation { get; set; }

        /// <summary>True for a property HTML writes: every slice-3 look and the marks.</summary>
        public bool Shows(string key)
        {
            return key == SpecTable.Bold || Ordinal.IndexOf(MarkTags, " " + key + "=", 0) >= 0 || key == SpecTable.Color || key == SpecTable.Link || key == SpecTable.Heading
                || key == SpecTable.List || key == SpecTable.Level || key == SpecTable.Quote || key == SpecTable.Align
                || key == "src" || key == "alt" || key == "width" || key == SpecTable.Display;
        }

        /// <summary>
        /// The flow as HTML. A space is &amp;nbsp; at the start or end of its block and after
        /// another space, so no whitespace the reader collapses is ever written. The text
        /// ahead of a hidden first break is block 1, with the shape of that break. Without a
        /// document, objects are not written.
        /// </summary>
        public Written Write(Flow flow, SpecTable specs)
        {
            return this.Write(flow, specs, null);
        }

        /// <summary>As <see cref="Write(Flow, SpecTable)"/>, with objects, each source from the flow it owns in <paramref name="doc"/>.</summary>
        public Written Write(Flow flow, SpecTable specs, Doc doc)
        {
            return this.Write(flow, specs, doc, false);
        }

        /// <summary>
        /// As <see cref="Write(Flow, SpecTable, Doc)"/>, and with <paramref name="tables"/>, for a copy,
        /// a table's content is its grid: rows by line, cells by tab. With a document, a table
        /// alone in a plain paragraph is a table element: each shown cell a td of its paragraphs as
        /// html, a merge its colspan and rowspan, a covered cell none (Word-style cells, PR #229).
        /// </summary>
        public Written Write(Flow flow, SpecTable specs, Doc doc, bool tables)
        {
            var colors = specs.Find(SpecTable.Color);
            var starts = ParaText.Starts(flow, specs);
            var lines = new List<string>();
            var map = new List<int>();
            var losses = new List<string>();
            var objects = new List<Item>();
            var lists = new List<string>();
            var quoted = false;
            for (var b = 0; b < starts.Count; b++)
            {
                map.Add(starts[b]);
                var head = ParaText.Head(flow, starts[b], specs);
                var shape = head < 0 ? Props.Empty : flow.Items[head].Props;
                var list = shape.Get(SpecTable.List);
                var tag = SpecTable.IsBullet(list) ? Bulleted(list) : SpecTable.Ordered(list) ? Ordered(list) : null;
                var level = SpecTable.LevelOf(shape.Get(SpecTable.Level));
                var quote = shape.Get(SpecTable.Quote) != null;

                // The open lists stay while they lead to this item's: a list closes at a quote's
                // edge, and a deeper item opens the lists it lacks with its own type and style.
                var depth = tag == null ? 0 : level;
                var keep = quote != quoted ? 0 : Math.Min(lists.Count, depth);
                if (keep > 0 && keep == depth && lists[keep - 1] != tag) keep--;
                if (depth == 1 && shape.Get(SpecTable.Restart) != null) keep = 0;
                for (; lists.Count > keep; lists.RemoveAt(lists.Count - 1)) lines.Add(Close(lists[lists.Count - 1]));
                if (quote != quoted) lines.Add(quote ? "<blockquote>" : "</blockquote>");
                quoted = quote;
                for (; lists.Count < depth; lists.Add(tag)) lines.Add(tag);

                var digit = shape.Get(SpecTable.Heading);
                var heading = digit == SpecTable.Title ? "h1" : digit != null && digit.Length == 1 && "123456".IndexOf(digit[0]) >= 0 ? "h" + digit : null;
                var named = digit == SpecTable.Title || digit == SpecTable.Subtitle ? " class=\"" + digit + "\"" : "";
                var align = shape.Get(SpecTable.Align);
                var style = (tag == null && level > 1 ? ";margin-left:" + ((level - 1) * 2) + "em" : "")
                    + (align == "center" || align == "right" ? ";text-align:" + align : "");
                var outer = tag != null ? "li" : heading ?? "p";
                var inner = tag != null && heading != null ? "<" + heading + named + ">" : "";
                var attrs = (inner.Length > 0 ? "" : named) + (style.Length == 0 ? "" : " style=\"" + style.Substring(1) + "\"");

                // A SMILES alone in a plain paragraph is that paragraph: a figure inside a p would end it.
                var only = ParaText.Text(flow, starts[b], specs).Length == 1 ? ParaText.ToModel(flow, starts[b], 1, specs) - 1 : -1;
                var lone = doc != null && outer == "p" && only >= 0 && flow.Items[only].Type == Markdown.Smiles ? flow.Items[only] : null;
                var source = lone == null ? "" : Escaped(ParaText.Source(doc, flow.Path, lone, specs), true);
                if (lone != null) map.Add(only);
                if (lone != null) objects.Add(Item.OfObject(lone.Id, lone.Type, lone.Props, ParaText.Source(doc, flow.Path, lone, specs)));
                var del = lone != null && specs.IsStruck(lone.Props);
                if (lone != null) lines.Add((del ? "<del>" : "") + "<figure" + attrs + " data-smiles=\"" + source + "\"><figcaption>" + source + "</figcaption></figure>" + (del ? "</del>" : ""));
                if (lone != null) continue;

                // A horizontal line alone in a plain paragraph is that paragraph, as an hr.
                if (outer == "p" && only >= 0 && flow.Items[only].Type == Markdown.Rule)
                {
                    map.Add(only);
                    objects.Add(Item.OfObject(flow.Items[only].Id, Markdown.Rule, flow.Items[only].Props, ""));
                    lines.Add("<hr>");
                    continue;
                }

                var table = doc != null && outer == "p" && only >= 0 && flow.Items[only].Type == TableGrid.Type && !specs.IsHidden(flow.Items[only].Props) ? flow.Items[only] : null;
                var element = table == null ? null : this.Table(doc, flow.Path + "/" + table.Id, table.Props, specs, tables);
                if (element != null)
                {
                    map.Add(only);
                    objects.Add(Item.OfObject(table.Id, table.Type, table.Props, TableGrid.Source(doc, flow.Path + "/" + table.Id, specs, this.Shows)));
                    lines.Add(element);
                    continue;
                }

                lines.Add("<" + outer + attrs + ">" + inner
                    + Runs(flow, starts[b], specs, colors, map, losses, doc, objects, this.Presentation) + (inner.Length == 0 ? "" : Close(inner)) + "</" + outer + ">");
            }

            for (var t = lists.Count - 1; t >= 0; t--) lines.Add(Close(lists[t]));
            if (quoted) lines.Add("</blockquote>");

            var text = "";
            for (var i = 0; i < lines.Count; i++) text += (i == 0 ? "" : "\n") + lines[i];
            // In a copy, a table's content is its grid as text (rows by line, cells by tab, a line
            // break in a cell a space, so the grid keeps its rows), for text/plain.
            var content = "";
            for (var k = 0; k < map.Count; k++) content += map[k] < 0 || flow.Items[map[k]].Kind == ItemKind.Break ? "\n" : flow.Items[map[k]].Kind != ItemKind.Object ? flow.Items[map[k]].Text
                : tables && doc != null && flow.Items[map[k]].Type == TableGrid.Type ? Grid(doc, flow.Path + "/" + flow.Items[map[k]].Id, specs) : ParaText.Island;
            return new Written(text, content, map, starts, losses, objects);
        }

        /// <summary>
        /// Text as items, as a browser shows it. Each block element starts a block, and text
        /// beside blocks makes one too, with the shape of the block it is in; whitespace
        /// collapses. Wrappers give their text; the looks the model lacks are losses.
        /// Always one block at least.
        /// </summary>
        public Parsed Read(string text)
        {
            var reader = new Reader(this.colors, this.parse);
            reader.Walk(this.parse(text), Props.Empty, Props.Empty);
            reader.End();
            if (reader.Items.Count == 0) reader.Items.Add(Item.OfBreak(Props.Empty));
            return new Parsed(reader.Items, BlockAt(text), reader.Losses, reader.Struck);
        }

        /// <summary>
        /// What a paste of <paramref name="read"/> does not keep, as one line: "italic not kept;
        /// code not kept". The looks come first, in a fixed order (struck text, which reads as
        /// plain, is strikethrough), then the other loss lines as met. "" when it keeps all.
        /// </summary>
        public static string NotKept(Parsed read)
        {
            var lines = new List<string>();
            var looks = Order.Split(' ');
            for (var i = 0; i < looks.Length; i++)
            {
                if (read.Losses.Contains(looks[i]) || (looks[i] == "strikethrough" && read.Struck > 0)) lines.Add(looks[i]);
            }

            for (var i = 0; i < read.Losses.Count; i++)
            {
                if (!lines.Contains(read.Losses[i])) lines.Add(read.Losses[i]);
            }

            var text = "";
            for (var i = 0; i < lines.Count; i++) text += (i == 0 ? "" : "; ") + lines[i] + " not kept";
            return text;
        }

        /// <summary>
        /// The items of <paramref name="flow"/> from <paramref name="from"/> to <paramref name="to"/>
        /// as a flow of their own, for a copy (step 5). Its first break has the shape of the paragraph
        /// <paramref name="from"/> is in. Hidden and struck items are left out: struck text reads back
        /// plain, so a paste of it would be live again.
        /// </summary>
        public static Flow Slice(Flow flow, int from, int to, SpecTable specs)
        {
            var starts = ParaText.Starts(flow, specs);
            var head = ParaText.Head(flow, starts[ParaText.IndexAt(starts, from)], specs);
            var slice = new Flow(flow.Path);
            slice.Items[0] = Item.OfBreak(head < 0 ? Props.Empty : specs.Paragraph(flow.Items[head].Props));
            for (var i = from; i < to; i++)
            {
                if (!specs.IsHidden(flow.Items[i].Props) && !specs.IsStruck(flow.Items[i].Props)) slice.Items.Add(flow.Items[i]);
            }

            return slice;
        }

        // The paragraph's characters as HTML, in a, b, span and del, outermost first, each opened
        // and closed where it changes. Adds the written items to the map. With a document, its
        // objects too, each only in a del when struck; one left out is a loss line.
        private static string Runs(Flow flow, int start, SpecTable specs, PropSpec colors, List<int> map, List<string> losses, Doc doc, List<Item> objects, Func<string, string> presentation)
        {
            var shown = new List<int>();
            var forms = new List<string>();
            var end = ParaText.End(flow, start, specs);
            var alone = ParaText.Text(flow, start, specs).Length == 1;
            for (var i = start + 1; i < end; i++)
            {
                var item = flow.Items[i];
                var form = doc != null && ParaText.IsUnit(item, specs) && item.Kind == ItemKind.Object ? Form(item, ParaText.Source(doc, flow.Path, item, specs), presentation, alone) : null;
                if (doc != null && ParaText.IsUnit(item, specs) && item.Kind == ItemKind.Object && form == null) Lose(losses, item.Type == Markdown.Image ? Markdown.ImageSrc : item.Type);
                if (form != null) objects.Add(Item.OfObject(item.Id, item.Type, item.Props, ParaText.Source(doc, flow.Path, item, specs)));
                if (ParaText.IsText(item, specs) || form != null) shown.Add(i);
                if (ParaText.IsText(item, specs) || form != null) forms.Add(form);
            }

            var text = "";
            var open = new List<string>();
            for (var k = 0; k <= shown.Count; k++)
            {
                var struck = k < shown.Count && specs.IsStruck(flow.Items[shown[k]].Props);
                var tags = k == shown.Count ? new List<string>() : forms[k] == null ? Tags(flow.Items[shown[k]].Props, specs, colors, losses) : struck ? new List<string> { "<del>" } : new List<string>();
                var same = 0;
                while (same < open.Count && same < tags.Count && open[same] == tags[same]) same++;
                for (var t = open.Count - 1; t >= same; t--) text += Close(open[t]);
                for (var t = same; t < tags.Count; t++) text += tags[t];
                open = tags;
                if (k == shown.Count) break;

                var item = flow.Items[shown[k]];
                var nbsp = item.Text == " " && (k == 0 || k == shown.Count - 1 || flow.Items[shown[k - 1]].Text == " ");
                text += forms[k] ?? (nbsp ? "&nbsp;" : item.Text == ParaText.Line ? "<br>" : Escaped(item.Text, false));
                map.Add(shown[k]);
            }

            return text;
        }

        // The opening tags a character is written in, outermost first: a safe link, bold, the other
        // marks, a palette colour, struck. A link or colour the reader would drop is a loss line instead.
        private static List<string> Tags(Props props, SpecTable specs, PropSpec colors, List<string> losses)
        {
            var tags = new List<string>();
            var link = props.Get(SpecTable.Link);
            if (link != null && SpecTable.SafeLink(link)) tags.Add("<a href=\"" + Escaped(link, true) + "\">");
            else if (link != null) Lose(losses, LinkLoss(link));
            if (props.Get(SpecTable.Bold) != null) tags.Add("<b>");
            for (var m = 1; m < SpecTable.Marks.Length; m++)
            {
                if (props.Get(SpecTable.Marks[m]) == null) continue;
                var at = Ordinal.IndexOf(MarkTags, " " + SpecTable.Marks[m] + "=", 0) + SpecTable.Marks[m].Length + 2;
                tags.Add("<" + MarkTags.Substring(at, MarkTags.IndexOf(' ', at) - at) + ">");
            }

            var color = props.Get(SpecTable.Color);
            if (color != null && colors.Allows(color)) tags.Add("<span style=\"color:" + Escaped(color, true) + "\">");
            else if (color != null && !IsBlack(color)) Lose(losses, ColorLoss(colors, color));
            if (specs.IsStruck(props)) tags.Add("<del>");
            return tags;
        }

        // An object's HTML, or null when it is left out: an image whose src is not safe, a SMILES
        // (written only as a paragraph of its own), a type it does not know. An equation is its TeX annotation, after the
        // host's presentation MathML when it gives one; a Display one alone in its paragraph is math display="block".
        private static string Form(Item item, string source, Func<string, string> presentation, bool alone)
        {
            var shown = item.Type == Markdown.Equation && presentation != null ? presentation(source) : null;
            var block = alone && item.Props.Get(SpecTable.Display) != null ? " display=\"block\"" : "";
            if (item.Type == Markdown.Equation) return "<math" + block + "><semantics>" + (shown ?? "") + "<annotation encoding=\"application/x-tex\">" + Escaped(source, false) + "</annotation></semantics></math>";
            if (item.Type == Markdown.Note) return "<span data-note=\"" + Escaped(source, true) + "\"></span>";
            var src = item.Props.Get("src");
            if (item.Type != Markdown.Image || src == null || !SpecTable.SafeImage(src)) return null;

            var alt = item.Props.Get("alt");
            var width = item.Props.Get("width");
            return "<img src=\"" + Escaped(src, true) + "\"" + (alt == null ? "" : " alt=\"" + Escaped(alt, true) + "\"") + (width == null ? "" : " width=\"" + Escaped(width, true) + "\"") + ">";
        }

        // A table as a table element, or null for one with no row or column that shows. Its style
        // rides in data-table-style (TableStyle.Text), and Grid as Word's own class; in a copy
        // (looks) each cell carries its look inline, as Word keeps a pasted table's cells.
        private string Table(Doc doc, string table, Props props, SpecTable specs, bool looks)
        {
            var grid = TableGrid.Of(doc, table, specs);
            if (grid.Rows.Count == 0 || grid.Cols.Count == 0) return null;
            var style = TableStyle.Text(props);
            var text = "<table" + (TableStyle.StyleOf(props) == TableStyle.Grid ? " class=\"MsoTableGrid\"" : "") + (style == null ? "" : " data-table-style=\"" + style + "\"") + ">";
            for (var r = 0; r < grid.Rows.Count; r++)
            {
                text += "\n<tr>";
                for (var c = 0; c < grid.Cols.Count; c++)
                {
                    if (grid.Down(r, c) == 0) continue;
                    var cell = TableGrid.Find(doc, TableGrid.Cell(table, grid.Rows[r], grid.Cols[c]));
                    var span = (grid.Right(r, c) > 1 ? " colspan=\"" + grid.Right(r, c) + "\"" : "") + (grid.Down(r, c) > 1 ? " rowspan=\"" + grid.Down(r, c) + "\"" : "");
                    var look = looks ? " style=\"" + TableStyle.Cell(props, r, c, grid.Rows.Count, true) + "\"" : "";
                    text += "<td" + span + look + ">" + (cell == null ? "" : this.Write(Slice(cell, 1, cell.Items.Count, specs), specs, doc, looks).Text.Replace("\n", "")) + "</td>";
                }

                text += "</tr>";
            }

            return text + "\n</table>";
        }

        // A table's grid as plain text, rows by line and cells by tab, a covered cell empty. Each
        // cell holds its live text, as a copy of the body does (Slice).
        private static string Grid(Doc doc, string table, SpecTable specs)
        {
            var grid = TableGrid.Of(doc, table, specs);
            var plain = "";
            for (var r = 0; r < grid.Rows.Count; r++) for (var c = 0; c < grid.Cols.Count; c++)
            {
                Flow cell = null;
                for (var f = 0; f < doc.Flows.Count; f++) if (doc.Flows[f].Path == TableGrid.Cell(table, grid.Rows[r], grid.Cols[c])) cell = doc.Flows[f];
                plain += (c > 0 ? "\t" : r > 0 ? "\n" : "") + (cell == null || grid.Down(r, c) == 0 ? "" : ParaText.Text(Slice(cell, 1, ParaText.End(cell, 0, specs), specs), 0, specs).Replace(ParaText.Line, " "));
            }

            return plain;
        }

        // The text of a math's TeX annotation, at any depth; null for none.
        private static string Tex(IMarkupNode node)
        {
            for (var c = 0; c < node.Count; c++)
            {
                var child = node.Child(c);
                var annotation = child.Name == "annotation" && child.Attr("encoding") == "application/x-tex";
                var tex = annotation ? "" : Tex(child);
                for (var t = 0; annotation && t < child.Count; t++) tex += child.Child(t).Name == "#text" ? child.Child(t).Text : "";
                if (tex != null) return tex;
            }

            return null;
        }

        // The closing tag of an opening one.
        private static string Close(string open)
        {
            var space = open.IndexOf(' ');
            return "</" + open.Substring(1, (space > 0 ? space : open.Length - 1) - 1) + ">";
        }

        // The ol tag of a numbered list value: a type for a counter but 1, Word's and the
        // browser's; and the value itself in data-list for what html lacks: a suffix but ".", and legal numbering.
        private static string Ordered(string list)
        {
            var counter = SpecTable.CounterOf(list);
            var suffix = SpecTable.SuffixOf(list);
            var plain = suffix == "." && list != SpecTable.Legal;
            return "<ol" + (counter == "1" ? "" : " type=\"" + counter + "\"") + (plain ? "" : " data-list=\"" + list + "\"") + ">";
        }

        // The Title or Subtitle style a class names: the editor's own (title, subtitle) or Word's (MsoTitle,
        // MsoSubtitle). Null for any other.
        private static string Named(string classes)
        {
            if (classes == null) return null;
            var names = classes.Split(' ');
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i] == SpecTable.Title || names[i] == "MsoTitle") return SpecTable.Title;
                if (names[i] == SpecTable.Subtitle || names[i] == "MsoSubtitle") return SpecTable.Subtitle;
            }

            return null;
        }

        // A ul of a bullet style: Word's default plain, any other with its data-list, and a style
        // list-style-type for the two CSS has (circle, square), so a paste elsewhere keeps them.
        private static string Bulleted(string list)
        {
            if (list == "bullet") return "<ul>";
            var css = list == "circle" || list == "square" ? " style=\"list-style-type:" + list + "\"" : "";
            return "<ul" + css + " data-list=\"" + list + "\">";
        }

        // The bullet style a ul gives: its data-list when the editor draws it, else circle or square
        // from its style's list-style-type; "bullet" for any other.
        private static string BulletOf(IMarkupNode node)
        {
            var data = node.Attr("data-list");
            if (SpecTable.IsBullet(data)) return data;
            var kind = Style(node.Attr("style"), "list-style-type");
            return kind == "circle" || kind == "square" ? kind : "bullet";
        }

        // The list value an ol gives: its data-list when the editor draws it, else its type or its
        // style's list-style-type, with "."; "number" for any other.
        private static string OrderedOf(IMarkupNode node)
        {
            var data = node.Attr("data-list");
            if (SpecTable.Ordered(data)) return data;
            var type = node.Attr("type");
            var kind = Style(node.Attr("style"), "list-style-type");
            var counter = type == "a" || type == "A" || type == "i" || type == "I" ? type
                : kind == "lower-alpha" || kind == "lower-latin" ? "a" : kind == "upper-alpha" || kind == "upper-latin" ? "A"
                : kind == "lower-roman" ? "i" : kind == "upper-roman" ? "I" : "1";
            return SpecTable.ListOf(counter, ".");
        }

        // The paragraph rows an element gives the lines in it, on top of those of the blocks
        // around it: h1-h6 a heading, blockquote a quote, ul and ol a list one level deeper than
        // the list around it, an ol of its style; a style's text-align, and margin-left (2em to
        // 16em, by 2) outside a list.
        private static Props Shape(IMarkupNode node, Props block)
        {
            var name = node.Name;
            if (name.Length == 2 && name.Substring(0, 1) == "h" && "123456".IndexOf(name[1]) >= 0) block = block.With(SpecTable.Heading, name.Substring(1));
            var titled = Named(node.Attr("class"));
            if (titled != null) block = block.With(SpecTable.Heading, titled);
            if (name == "blockquote") block = block.With(SpecTable.Quote, SpecTable.On);
            if (name == "ul" || name == "ol")
            {
                var depth = block.Get(SpecTable.List) == null ? 1 : SpecTable.LevelOf(block.Get(SpecTable.Level)) + 1;
                block = block.With(SpecTable.List, name == "ul" ? BulletOf(node) : OrderedOf(node)).With(SpecTable.Level, SpecTable.LevelValue(depth));
            }

            var style = node.Attr("style");
            var margin = Style(style, "margin-left");
            var ems = margin != null && margin.Length >= 3 && margin.Length <= 4 && Ordinal.IndexOf(margin, "em", 0) == margin.Length - 2 && SpecTable.Only(margin.Substring(0, margin.Length - 2), 0, "0123456789") ? int.Parse(margin.Substring(0, margin.Length - 2)) : 0;
            if (block.Get(SpecTable.List) == null && ems >= 2 && ems <= (SpecTable.Levels - 1) * 2 && ems % 2 == 0) block = block.With(SpecTable.Level, SpecTable.LevelValue(ems / 2 + 1));
            var align = Style(style, "text-align");
            if (align == "center" || align == "right") block = block.With(SpecTable.Align, align);
            if (align == "left" || align == "start") block = block.With(SpecTable.Align, null);
            return block;
        }

        // The value of a style's last declaration of name, as Value gives it. Null for none.
        private static string Style(string style, string name)
        {
            if (style == null) return null;

            string value = null;
            var parts = style.Split(';');
            for (var i = 0; i < parts.Length; i++)
            {
                var colon = parts[i].IndexOf(':');
                if (colon > 0 && SpecTable.Lower(Ordinal.Trim(parts[i].Substring(0, colon))) == name) value = Value(parts[i].Substring(colon + 1));
            }

            return value == null || value.Length == 0 ? null : value;
        }

        // A style value as the reader compares it: in lower case, without its !important, each
        // run of whitespace one space, and none at its ends.
        private static string Value(string text)
        {
            var bang = text.IndexOf('!');
            var lower = SpecTable.Lower(bang < 0 ? text : text.Substring(0, bang));
            var value = "";
            for (var i = 0; i < lower.Length; i++)
            {
                var white = White.IndexOf(lower[i]) >= 0;
                if (!white) value += (value.Length > 0 && White.IndexOf(lower[i - 1]) >= 0 ? " " : "") + lower.Substring(i, 1);
            }

            return value;
        }

        // A colour as #rrggbb when it is #rgb or rgb(r, g, b), with any spacing; else as it is.
        private static string Hex(string color)
        {
            const string Digits = "0123456789abcdef";
            if (color.Length == 4 && color.Substring(0, 1) == "#")
            {
                return "#" + color.Substring(1, 1) + color.Substring(1, 1) + color.Substring(2, 1) + color.Substring(2, 1) + color.Substring(3, 1) + color.Substring(3, 1);
            }

            var parts = Ordinal.IndexOf(color, "rgb(", 0) == 0 && color.Substring(color.Length - 1) == ")" ? color.Substring(4, color.Length - 5).Split(',') : new string[0];
            if (parts.Length != 3) return color;

            var hex = "#";
            for (var i = 0; i < 3; i++)
            {
                var part = Ordinal.Trim(parts[i]);
                var n = part.Length > 0 && part.Length <= 3 ? 0 : 256;
                for (var k = 0; k < part.Length && n < 256; k++) n = "0123456789".IndexOf(part[k]) < 0 ? 256 : n * 10 + "0123456789".IndexOf(part[k]);
                if (n > 255) return color;
                hex += Digits.Substring((n - n % 16) / 16, 1) + Digits.Substring(n % 16, 1);
            }

            return hex;
        }

        // The look the model lacks that an element gives. Null for none.
        private static string Lack(string name)
        {
            var at = Ordinal.IndexOf(Lacks, " " + name + "=", 0);
            if (at < 0) return null;

            var from = at + name.Length + 2;
            return Lacks.Substring(from, Lacks.IndexOf(' ', from) - from);
        }

        private static bool IsBlack(string color)
        {
            return Ordinal.IndexOf(Blacks, " " + color.Replace(" ", "") + " ", 0) >= 0;
        }

        private static string ColorLoss(PropSpec colors, string color)
        {
            return "color " + color + " (palette: " + colors.Names.Replace(" ", ", ") + ")";
        }

        // A link not written or not read: its scheme, or the whole address when it has none. Markdown's too.
        internal static string LinkLoss(string address)
        {
            // Only the part the loss names is lowered: the scheme of a long address, never the rest of it.
            var trimmed = Ordinal.Trim(address);
            var colon = trimmed.IndexOf(':');
            return "link " + SpecTable.Lower(colon > 0 ? trimmed.Substring(0, colon + 1) : trimmed);
        }

        private static void Lose(List<string> losses, string line)
        {
            if (!losses.Contains(line)) losses.Add(line);
        }

        private static bool Has(string names, string name)
        {
            return Ordinal.IndexOf(names, " " + name + " ", 0) >= 0;
        }

        // True when node's children from index from on hold visible text or an element other than a br.
        private static bool Shows(IMarkupNode node, int from)
        {
            for (var c = from; c < node.Count; c++)
            {
                var child = node.Child(c);
                if (child.Name != "br" && child.Name != "#text" && child.Name.IndexOf('#') != 0) return true;

                var text = child.Name == "#text" ? child.Text : "";
                for (var i = 0; i < text.Length; i++) if (White.IndexOf(text[i]) < 0) return true;
            }

            return false;
        }

        // True when node's children from index from on hold no br, block, visible text or object
        // the reader keeps (an image with a safe src, a note: both can hold nothing more): only
        // comments, white space, and elements that hold nothing more.
        private static bool Empty(IMarkupNode node, int from)
        {
            for (var c = from; c < node.Count; c++)
            {
                var child = node.Child(c);
                if (child.Name == "br" || Has(Blocks, child.Name)) return false;
                if (child.Name == "img" && SpecTable.SafeImage(child.Attr("src") ?? "")) return false;
                if (child.Name == "span" && child.Attr("data-note") != null) return false;

                var text = child.Name == "#text" ? child.Text : "";
                for (var i = 0; i < text.Length; i++)
                {
                    if (White.IndexOf(text[i]) < 0) return false;
                }

                if (child.Name.IndexOf('#') != 0 && !Has(Skipped, child.Name) && !Empty(child, 0)) return false;
            }

            return true;
        }

        // Where each block starts in the text, for the blocks of a refusal: at each opening
        // p, h1-h6 or li tag in any case, then &gt;, / or whitespace, except one right after an
        // li tag (the same block); and at a blockquote whose first content is text. Exact for what
        // the writer writes; close for other HTML. At 0 when no tag starts one.
        private static List<int> BlockAt(string text)
        {
            var at = new List<int>();
            var item = -1;
            for (var i = text.IndexOf('<'); i >= 0; i = text.IndexOf('<', i + 1))
            {
                var end = i + 1;
                while (end < text.Length && (White + "/><").IndexOf(text[end]) < 0) end++;
                if (end == text.Length || text[end] == '<') continue;

                var name = SpecTable.Lower(text.Substring(i + 1, end - i - 1));
                var inItem = item >= 0 && Ordinal.Trim(text.Substring(item, i - item)).Length == 0;
                if (Has(Starts, name) && !inItem) at.Add(i);
                var close = text.IndexOf('>', end);
                item = name == "li" && close > 0 ? close + 1 : -1;
                if (name != "blockquote") continue;

                var first = close + 1;
                while (first > 0 && first < text.Length && White.IndexOf(text[first]) >= 0) first++;
                if (first > 0 && first < text.Length && text[first] != '<') at.Add(i);
            }

            if (at.Count == 0) at.Add(0);
            return at;
        }

        // Text with &, < and > as entities, and " too in an attribute value.
        private static string Escaped(string value, bool attr)
        {
            var escaped = "";
            for (var i = 0; i < value.Length; i++)
            {
                var unit = value.Substring(i, 1);
                escaped += unit == "&" ? "&amp;" : unit == "<" ? "&lt;" : unit == ">" ? "&gt;" : attr && unit == "\"" ? "&quot;" : unit;
            }

            return escaped;
        }

        // One Read's walk: the lines it ends, as blocks of items, and the looks it drops.
        private sealed class Reader
        {
            public readonly List<Item> Items = new List<Item>();
            public readonly List<string> Losses = new List<string>();

            // The characters read inside del.
            public int Struck;

            private readonly List<Item> line = new List<Item>();
            private readonly PropSpec colors;
            private readonly Func<string, IMarkupNode> parse;

            // The paragraph rows of the line: those of the block its first character is in.
            private Props shape = Props.Empty;

            // A first-level ul or ol was entered: its first item, right after a list item, starts a list of its own.
            private bool fresh;

            // How many del elements the walk is inside.
            private int deleted;

            // True while the nearest block the walk is inside is a line block (p, h1-h6, li, pre),
            // through any inline wrappers (b, span, a, del), so a br in bold is a line break too.
            private bool lined;

            // How many elements the walk is inside that keep spaces and line feeds: pre, and a
            // white-space of pre, pre-wrap, pre-line or break-spaces.
            private int kept;

            // True while the walk is outside every block and nothing after it in the content shows.
            private bool atEnd = true;

            // How many tables hold the cell this reader reads (TableGrid.Depth): 0 for the content.
            private int depth;

            public Reader(PropSpec colors, Func<string, IMarkupNode> parse)
            {
                this.colors = colors;
                this.parse = parse;
            }

            // The children of node into lines. Text joins the line; entering or leaving a
            // block element ends it, and p, h1-h6, li and pre that ended none make an empty one.
            // A br ends it too, even empty; but the content's last br outside every block is a
            // copy's own newline (Chrome's after its last block), and ends none.
            public void Walk(IMarkupNode node, Props look, Props block)
            {
                // Word's picture of an equation it read as OMML, between its [if !msEquation] and [endif] comments, is skipped.
                var fallback = false;
                for (var c = 0; c < node.Count; c++)
                {
                    var child = node.Child(c);
                    if (fallback && child.Name == "#comment" && Ordinal.At(child.Text ?? "", "[endif]", 0)) fallback = false;
                    if (fallback) continue;
                    if (child.Name == "#comment" && this.Word(child.Text, block)) fallback = c + 1 < node.Count && node.Child(c + 1).Name == "#comment" && Ordinal.At(node.Child(c + 1).Text ?? "", "[if !msEquation]", 0);
                    var atEnd = this.atEnd && Empty(node, c + 1);
                    if (child.Name == "#text") this.Join(child.Text, look, block);
                    // A br between text of one line block is a line break in its paragraph.
                    var line = child.Name == "br" && this.kept == 0 && this.lined && this.line.Count > 0 && Shows(node, c + 1);
                    if (line) this.line.Add(Item.OfChar(ParaText.Line, look));
                    if (child.Name == "br" && !atEnd && !line) this.Break(block);
                    if (child.Name.IndexOf('#') == 0 || child.Name == "br" || Has(Skipped, child.Name)) continue;
                    if (child.Name == "math" || child.Name == "img" || (child.Name == "span" && child.Attr("data-note") != null) || (child.Name == "figure" && child.Attr("data-smiles") != null) || child.Name == "hr")
                    {
                        this.Island(child, block);
                        continue;
                    }

                    // A table deeper than TableGrid.Deepest is read as its text, with a loss line.
                    if (child.Name == "table" && this.depth < TableGrid.Deepest)
                    {
                        this.Table(child, block);
                        continue;
                    }

                    if (child.Name == "table") Lose(this.Losses, Markdown.TableDepth);

                    var isBlock = Has(Blocks, child.Name);
                    var inner = isBlock ? Shape(child, block) : block;
                    if (isBlock) this.End();
                    if ((child.Name == "ul" || child.Name == "ol") && block.Get(SpecTable.List) == null) this.fresh = true;
                    var count = this.Items.Count;
                    var del = child.Name == "del" ? 1 : 0;
                    var space = Style(child.Attr("style"), "white-space");
                    var keep = child.Name == "pre" || (space != null && Has(Kept, space)) ? 1 : 0;
                    var was = this.atEnd;
                    var wasLined = this.lined;
                    this.atEnd = atEnd && !isBlock;
                    if (isBlock) this.lined = Has(Lines, child.Name);
                    this.deleted += del;
                    this.kept += keep;
                    this.Walk(child, this.Look(child, look), inner);
                    this.atEnd = was;
                    this.lined = wasLined;

                    // A pre's last line keeps its spaces, so it ends before the walk leaves the pre.
                    if (isBlock) this.End();
                    this.deleted -= del;
                    this.kept -= keep;
                    if (isBlock && this.Items.Count == count && Has(Lines, child.Name)) this.Items.Add(Item.OfBreak(this.Fresh(inner)));
                }
            }

            // Ends the line: a block of its characters, cleaned, less a space at its
            // end outside a pre. A line with nothing in it makes no block.
            public void End()
            {
                if (this.kept == 0 && this.line.Count > 0 && Space(this.line[this.line.Count - 1])) this.line.RemoveAt(this.line.Count - 1);
                if (this.line.Count == 0) return;

                this.Items.Add(Item.OfBreak(this.Fresh(this.shape)));
                for (var i = 0; i < this.line.Count; i++)
                {
                    var clean = ParaText.Plain(ParaText.Clean(this.line[i].Text));
                    if (this.line[i].Kind == ItemKind.Object) this.Items.Add(this.line[i]);
                    else if (clean.Length > 0) this.Items.Add(Item.OfChar(clean, this.line[i].Props));
                }

                this.line.Clear();
            }

            // A paragraph's shape, with SpecTable.Restart when it is the first item, empty or not (bare or a br), of a
            // first-level ul or ol that follows a list of its value (PR #284 rounds 5 and 6).
            private Props Fresh(Props shape)
            {
                if (!this.fresh || shape.Get(SpecTable.List) == null || shape.Get(SpecTable.Level) != null) return shape;
                this.fresh = false;
                return this.TopAbove() == shape.Get(SpecTable.List) ? shape.With(SpecTable.Restart, SpecTable.On) : shape;
            }

            // The value of the first-level list item of the list the paragraphs read so far end in; null when the last
            // paragraph is no list item.
            private string TopAbove()
            {
                for (var i = this.Items.Count - 1; i >= 0; i--)
                {
                    if (this.Items[i].Kind != ItemKind.Break) continue;
                    var list = this.Items[i].Props.Get(SpecTable.List);
                    if (list == null || this.Items[i].Props.Get(SpecTable.Level) == null) return list;
                }

                return null;
            }

            // Text joins the line: a run of ASCII whitespace is one space, with the look of its
            // first, and none at the line's start. Inside a pre every space is kept
            // and a line feed ends the line, as br does.
            private void Join(string text, Props look, Props block)
            {
                for (var i = 0; i < text.Length; i++)
                {
                    var white = White.IndexOf(text[i]) >= 0;
                    if (this.kept > 0 && text[i] == '\n') this.Break(block);
                    if (this.kept > 0 && text[i] == '\n') continue;
                    if (this.kept == 0 && white && (this.line.Count == 0 || Space(this.line[this.line.Count - 1]))) continue;
                    if (!white && this.deleted > 0) this.Struck++;
                    if (this.line.Count == 0) this.shape = block;
                    this.line.Add(Item.OfChar(white && this.kept == 0 ? " " : text.Substring(i, 1), look));
                }
            }

            // Word's equation: a comment [if gte msEquation 12]> holding OMML, one equation for each m:oMath in it. True when
            // it read one, so the picture Word writes after it for other readers is skipped; false keeps the picture.
            private bool Word(string comment, Props block)
            {
                if (comment == null || !Ordinal.At(comment, "[if gte msEquation", 0)) return false;
                var open = comment.IndexOf('>');
                var close = comment.LastIndexOf('<');
                if (open < 0 || close <= open) return false;

                var maths = new List<string>();
                Equations(this.parse(MathTex.OpenTags(comment.Substring(open + 1, close - open - 1))), maths);
                for (var m = 0; m < maths.Count; m++)
                {
                    if (maths[m] == null || Ordinal.Trim(maths[m]).Length == 0) return false;
                }

                for (var m = 0; m < maths.Count; m++)
                {
                    if (this.line.Count == 0) this.shape = block;
                    this.line.Add(Item.OfObject(null, Markdown.Equation, Props.Empty, maths[m]));
                    if (this.deleted > 0) this.Struck++;
                }

                return maths.Count > 0;
            }

            // The LaTeX of each m:oMath under node, in order; null for one that does not convert.
            private static void Equations(IMarkupNode node, List<string> maths)
            {
                for (var c = 0; c < node.Count; c++)
                {
                    if (node.Child(c).Name == "m:omath") maths.Add(MathTex.FromOmml(node.Child(c)));
                    else Equations(node.Child(c), maths);
                }
            }

            // An object's element: an equation from math's TeX annotation, else from its presentation MathML (neither, or
            // an empty one: a loss line), an
            // image with a safe src (else the loss line ImageSrc), a note from span data-note, a
            // SMILES from figure data-smiles, and a horizontal line from hr, each a block of its own. Nothing else in it is read. One in
            // a del counts as struck.
            private void Island(IMarkupNode node, Props block)
            {
                // A TeX annotation, even an empty one, is the source; else the presentation, when it reads to something.
                var annotated = node.Name == "math" ? Tex(node) : null;
                var tex = annotated ?? (node.Name == "math" ? MathTex.FromMathML(node) : null);
                if (annotated == null && tex == "") tex = null;
                var src = node.Name == "img" ? node.Attr("src") ?? "" : null;
                var width = node.Attr("width");
                var wide = SpecTable.SafeWidth(width);
                var alt = node.Attr("alt");
                Item item = null;
                if (tex != null) item = Item.OfObject(null, Markdown.Equation, node.Attr("display") == "block" ? Props.Empty.With(SpecTable.Display, SpecTable.On) : Props.Empty, tex);
                if (node.Name == "math" && tex == null) Lose(this.Losses, "equation");
                if (src != null && SpecTable.SafeImage(src)) item = Item.OfObject(null, Markdown.Image, Props.Empty.With("src", src).With("alt", ParaText.Alt(alt)).With("width", wide ? width : null), "");
                if (src != null && !SpecTable.SafeImage(src)) Lose(this.Losses, Markdown.ImageSrc);
                if (node.Name == "span") item = Item.OfObject(null, Markdown.Note, Props.Empty, node.Attr("data-note"));
                if (node.Name == "figure") item = Item.OfObject(null, Markdown.Smiles, Props.Empty, node.Attr("data-smiles"));
                if (node.Name == "hr") item = Item.OfObject(null, Markdown.Rule, Props.Empty, "");
                if (item == null) return;

                if (this.deleted > 0) this.Struck++;
                var own = node.Name == "figure" || node.Name == "hr";
                if (own) this.End();
                if (own) this.Items.Add(Item.OfBreak(Shape(node, block)));
                if (own) this.Items.Add(item);
                if (own) return;
                if (this.line.Count == 0) this.shape = block;
                this.line.Add(item);
            }

            // A table element as a table object, a block of its own: its rows (tr, also inside
            // thead, tbody and tfoot) and their cells (td, th), each cell read as a paragraph flow of
            // its own into its code (TableGrid.Code). A merge is laid out cell by cell: the merged
            // cell's text in its first, the cells it covers empty, and a loss line. Rows are padded
            // to the widest. An object in a cell is left out, with a loss line: a cell holds text only.
            private void Table(IMarkupNode node, Props block)
            {
                var rows = new List<IMarkupNode>();
                for (var c = 0; c < node.Count; c++)
                {
                    var child = node.Child(c);
                    if (child.Name == "tr") rows.Add(child);
                    if (child.Name != "thead" && child.Name != "tbody" && child.Name != "tfoot") continue;
                    for (var k = 0; k < child.Count; k++) if (child.Child(k).Name == "tr") rows.Add(child.Child(k));
                }

                if (rows.Count == 0) return;

                // taken: per row, the codes placed so far, null where a merge from above covers it.
                var grid = new List<List<string>>();
                for (var r = 0; r < rows.Count; r++) grid.Add(new List<string>());
                var width = 0;
                for (var r = 0; r < rows.Count; r++)
                {
                    var col = 0;
                    for (var k = 0; k < rows[r].Count; k++)
                    {
                        var cell = rows[r].Child(k);
                        if (cell.Name != "td" && cell.Name != "th") continue;
                        while (col < grid[r].Count && grid[r][col] != null) col++;
                        var right = Span(cell.Attr("colspan"));
                        var down = Math.Min(Span(cell.Attr("rowspan")), rows.Count - r);
                        if (right > 1 || down > 1) Lose(this.Losses, "table span");
                        for (var i = r; i < r + down; i++)
                        {
                            while (grid[i].Count < col + right) grid[i].Add(null);
                            for (var j = col; j < col + right; j++) grid[i][j] = TableGrid.Empty;
                        }

                        grid[r][col] = this.Cell(cell);
                        col += right;
                    }

                    width = Math.Max(width, grid[r].Count);
                }

                if (width == 0) return;
                var source = "";
                for (var r = 0; r < rows.Count; r++)
                {
                    for (var c = 0; c < width; c++) source += (c > 0 ? "\t" : r > 0 ? "\n" : "") + (c < grid[r].Count && grid[r][c] != null ? grid[r][c] : TableGrid.Empty);
                }

                this.End();
                this.Items.Add(Item.OfBreak(block));
                this.Items.Add(Item.OfObject(null, TableGrid.Type, Styled(node), source));
            }

            // A table element's style: its data-table-style (TableStyle.Read), else Grid for Word's Table Grid (the class
            // token MsoTableGrid, classes split on HTML whitespace), else the default.
            private static Props Styled(IMarkupNode table)
            {
                var style = table.Attr("data-table-style");
                if (style != null) return TableStyle.Read(Props.Empty, style);
                var named = " " + (table.Attr("class") ?? "").Replace("\t", " ").Replace("\n", " ").Replace("\f", " ").Replace("\r", " ") + " ";
                return Ordinal.IndexOf(named, " MsoTableGrid ", 0) >= 0 ? TableStyle.Read(Props.Empty, TableStyle.Grid) : Props.Empty;
            }

            // A cell's content as its code: its blocks, read as a Read reads them, objects and nested tables too.
            private string Cell(IMarkupNode cell)
            {
                var reader = new Reader(this.colors, this.parse);
                reader.depth = this.depth + 1;
                reader.Walk(cell, Props.Empty, Props.Empty);
                reader.End();
                var items = reader.Items;
                for (var i = 0; i < reader.Losses.Count; i++) Lose(this.Losses, reader.Losses[i]);
                this.Struck += reader.Struck;
                if (items.Count == 0 || items[0].Kind != ItemKind.Break) items.Insert(0, Item.OfBreak(Props.Empty));
                return TableGrid.Code(items);
            }

            // A colspan or rowspan: 1 to 50, else 1.
            private static int Span(string value)
            {
                var n = value != null && value.Length > 0 && value.Length <= 2 && SpecTable.Only(value, 0, "0123456789") ? int.Parse(value) : 1;
                return n < 1 ? 1 : Math.Min(n, 50);
            }

            // A space the line ends in, which collapses; never an object, whatever its source.
            private static bool Space(Item item)
            {
                return item.Kind == ItemKind.Char && item.Text == " ";
            }

            // A line break: ends the line, which is a block even when empty, with the shape of the
            // block it is in. The line after it is a block only if it gets text.
            private void Break(Props block)
            {
                var count = this.Items.Count;
                this.End();
                if (this.Items.Count == count) this.Items.Add(Item.OfBreak(this.Fresh(block)));
            }

            // The look an element gives its text: bold for b and strong, italic for i and em,
            // underline for u, strikethrough for s and strike, sup, sub, highlight for mark, code for
            // code, kbd, samp, tt and pre, and the same from a style (Word's and Google Docs': a font
            // of Fixed first in font-family is code); a safe link, a palette colour (a
            // default black is none). Any other link or colour, and each look the model lacks, is
            // a loss line.
            private Props Look(IMarkupNode node, Props look)
            {
                var name = node.Name;
                if (name == "b" || name == "strong") look = look.With(SpecTable.Bold, SpecTable.On);
                if (name == "i" || name == "em") look = look.With(SpecTable.Italic, SpecTable.On);
                if (name == "u") look = look.With(SpecTable.Underline, SpecTable.On);
                if (name == "s" || name == "strike") look = look.With(SpecTable.Strike, SpecTable.On);
                if (name == "sup") look = look.With(SpecTable.Super, SpecTable.On).With(SpecTable.Sub, null);
                if (name == "sub") look = look.With(SpecTable.Sub, SpecTable.On).With(SpecTable.Super, null);
                if (name == "mark") look = look.With(SpecTable.Highlight, SpecTable.On);
                if (name == "code" || name == "kbd" || name == "samp" || name == "tt" || name == "pre") look = look.With(SpecTable.Code, SpecTable.On);
                var lack = Lack(name);
                if (lack != null) Lose(this.Losses, lack);

                var style = node.Attr("style");

                // A weight overrides the tag: Google Docs wraps all it copies in <b style="font-weight:normal">.
                var weight = Style(style, "font-weight");
                if (weight != null && Has(Heavy, weight)) look = look.With(SpecTable.Bold, SpecTable.On);
                if (weight != null && Has(Light, weight)) look = look.With(SpecTable.Bold, null);
                var family = Style(style, "font-family");
                var first = family == null ? "" : family.Split(',')[0].Replace("\"", "").Replace("'", "");
                if (Ordinal.IndexOf(Fixed, "|" + Ordinal.Trim(first) + "|", 0) >= 0) look = look.With(SpecTable.Code, SpecTable.On);
                var font = Style(style, "font-style");
                if (font == "italic" || font == "oblique") look = look.With(SpecTable.Italic, SpecTable.On);
                if (font == "normal") look = look.With(SpecTable.Italic, null);

                // A link is drawn underlined: an a that keeps its link loses nothing by its own underline.
                // Its address as a browser follows it: the URL parser drops every ASCII tab and line
                // break in it, so a decoded blank line never splits the Markdown link it writes. Any
                // other control character goes too (SpecTable.NoControls), as Commands.Link drops it.
                var href = name == "a" ? node.Attr("href") : null;
                var address = href == null ? null : SpecTable.NoControls(href);
                var linked = address != null && Ordinal.Trim(address).Length > 0 && SpecTable.SafeLink(address);
                var decoration = Style(style, "text-decoration") ?? "";
                if (Ordinal.IndexOf(decoration, "underline", 0) >= 0 && !linked) look = look.With(SpecTable.Underline, SpecTable.On);
                if (Ordinal.IndexOf(decoration, "line-through", 0) >= 0) look = look.With(SpecTable.Strike, SpecTable.On);
                var vertical = Style(style, "vertical-align");
                if (vertical == "super") look = look.With(SpecTable.Super, SpecTable.On).With(SpecTable.Sub, null);
                if (vertical == "sub") look = look.With(SpecTable.Sub, SpecTable.On).With(SpecTable.Super, null);

                // Word marks a highlight mso-highlight; a yellow background is one too.
                var background = Style(style, "background-color") ?? Style(style, "background");
                if (Style(style, "mso-highlight") != null || background == "yellow" || Hex(background ?? "") == "#ffff00") look = look.With(SpecTable.Highlight, SpecTable.On);

                if (address != null && Ordinal.Trim(address).Length > 0)
                {
                    if (!linked) Lose(this.Losses, LinkLoss(href));
                    look = look.With(SpecTable.Link, linked ? address : null);
                }

                var color = Style(style, "color");
                if (color == null) return look;
                var named = this.colors.Named(Hex(color));
                if (named == null && !IsBlack(color)) Lose(this.Losses, ColorLoss(this.colors, color));
                return look.With(SpecTable.Color, named);
            }
        }
    }
}
