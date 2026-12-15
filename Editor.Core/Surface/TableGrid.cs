namespace Editor.Core.Surface
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// The grid of a table. A table is an object alone in its paragraph that
    /// owns the flow "b/&lt;t&gt;", which holds its row and column objects in any order; a cell is
    /// a flow of its own. The grid is a function of the document, so seats with the same document
    /// draw the same grid.
    /// </summary>
    public sealed class TableGrid
    {
        public const string Type = "table";
        public const string Row = "row";
        public const string Col = "col";

        /// <summary>The ids of the rows and the columns that show, in flow order.</summary>
        public readonly List<string> Rows = new List<string>();
        public readonly List<string> Cols = new List<string>();

        /// <summary>The ids of the rows and the columns that show struck: a delete that met typing in one of their cells.</summary>
        public readonly List<string> Struck = new List<string>();

        /// <summary>
        /// The size of each row and column that shows, in the order of <see cref="Rows"/> and
        /// <see cref="Cols"/>: null for auto, "120px" for a fixed one, "2*" for a share of what is left.
        /// </summary>
        public readonly List<string> RowSizes = new List<string>();
        public readonly List<string> ColSizes = new List<string>();

        /// <summary>The key of a row's or a column's size (<see cref="Size"/>), and of a table's height in px.</summary>
        public const string SizeKey = "size";
        public const string HeightKey = "height";

        // Each cell's text, and its rows down and columns right (0 for a covered cell), row by row.
        private readonly List<string> texts = new List<string>();
        private readonly List<int> downs = new List<int>();
        private readonly List<int> rights = new List<int>();

        /// <summary>True when a cell spans more than itself.</summary>
        public bool Spanned { get; private set; }

        /// <summary>The path of the cell at a row and a column of the table whose flow is at table. The one place it is spelled.</summary>
        public static string Cell(string table, string row, string col)
        {
            return table + "/" + row + "/" + col;
        }

        /// <summary>
        /// How deep tables nest: a body table is 1, a table in its cell 2. Each level quotes its cells' codes once more
        /// (so a unit costs twice as much per level), so the readers read a table deeper than this as text, and a
        /// command or a seat's batch that would put one there is refused.
        /// </summary>
        public const int Deepest = 5;

        /// <summary>How many tables hold the flow at path: 0 for the body, 1 for a body table's cell, 2 in a cell of a table in that cell.</summary>
        public static int Depth(string path)
        {
            var depth = 0;
            for (var slashes = path.Split('/').Length - 4; slashes >= 0; slashes -= 3) depth++;
            return depth;
        }

        /// <summary>True when items put in the flow at path would hold a table deeper than <see cref="Deepest"/>.</summary>
        public static bool TooDeep(string path, Item[] items)
        {
            if (Depth(path) < Deepest) return false;
            for (var i = 0; i < items.Length; i++) if (items[i].Type == Type) return true;
            return false;
        }

        /// <summary>The grid of the table whose flow is at table. A cell nobody typed in reads as "": no flow is opened.</summary>
        public static TableGrid Of(Doc doc, string table, SpecTable specs)
        {
            var grid = new TableGrid();
            var rows = new List<Item>();
            var all = new List<string>();
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                if (doc.Flows[f].Path != table) continue;
                foreach (var item in doc.Flows[f].Items)
                {
                    if (item.Kind != ItemKind.Object) continue;
                    if (item.Type == Row || item.Type == Col) all.Add(item.Id);
                    if (specs.IsHidden(item.Props)) continue;
                    if (item.Type == Row) rows.Add(item);
                    if (item.Type == Row) grid.Rows.Add(item.Id);
                    if (item.Type == Col) grid.Cols.Add(item.Id);
                    if (item.Type == Row) grid.RowSizes.Add(Size(item.Props.Get(SizeKey)));
                    if (item.Type == Col) grid.ColSizes.Add(Size(item.Props.Get(SizeKey)));
                    if ((item.Type == Row || item.Type == Col) && specs.IsStruck(item.Props)) grid.Struck.Add(item.Id);
                }
            }

            for (var r = 0; r < grid.Rows.Count; r++)
            {
                for (var c = 0; c < grid.Cols.Count; c++)
                {
                    grid.texts.Add(Content(doc, Cell(table, grid.Rows[r], grid.Cols[c]), specs));
                    grid.downs.Add(1);
                    grid.rights.Add(1);
                }
            }

            for (var r = 0; r < grid.Rows.Count; r++)
            {
                for (var c = 0; c < grid.Cols.Count; c++) grid.Clip(r, c, rows[r].Props.Get(SpecTable.Span + grid.Cols[c]), all);
            }

            return grid;
        }

        /// <summary>
        /// A cell's text: each of its paragraphs, one line each (<see cref="ParaText.Line"/>
        /// between them). "" for a cell nobody typed in; no flow is opened.
        /// </summary>
        public static string Content(Doc doc, string path, SpecTable specs)
        {
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                if (doc.Flows[f].Path != path) continue;
                var text = "";
                var starts = ParaText.Starts(doc.Flows[f], specs);
                for (var p = 0; p < starts.Count; p++) text += (p > 0 ? ParaText.Line : "") + ParaText.Text(doc.Flows[f], starts[p], specs);
                return text;
            }

            return "";
        }

        /// <summary>
        /// The value of <see cref="SpecTable.Span"/> that names the far corner of a merge, as rule
        /// T stores it: the corner's row and column ids.
        /// </summary>
        public static string Corner(string row, string col)
        {
            return row + "/" + col;
        }

        /// <summary>The rows a shown cell spans down: 1 for a plain cell, 0 for one a merge covers.</summary>
        public int Down(int row, int col)
        {
            return this.downs[(row * this.Cols.Count) + col];
        }

        /// <summary>The columns a shown cell spans right: 1 for a plain cell, 0 for one a merge covers.</summary>
        public int Right(int row, int col)
        {
            return this.rights[(row * this.Cols.Count) + col];
        }

        /// <summary>
        /// True when the cell at a row and a column, counted among those that show, would stop a
        /// merge from the cell at row and col: it is not that cell, and it holds text or a merge covers it.
        /// </summary>
        public bool Stops(int anchorRow, int anchorCol, int row, int col)
        {
            return (row != anchorRow || col != anchorCol) && (this.Text(row, col).Length > 0 || this.Down(row, col) == 0);
        }

        // The grid rule, for the shown cell at r and c in row-major order: a covered cell
        // ignores its span. The far corner is clipped to the shown row and column of its ids, or the
        // last shown ones before them in flow order, and to the anchor. Rows first: down while no
        // cell of the column range stops it; then columns: right while no cell of the kept rows
        // does. Every seat with the same document draws the same grid, with no repair.
        private void Clip(int r, int c, string corner, List<string> all)
        {
            var slash = corner == null ? -1 : corner.IndexOf('/');
            if (slash < 0 || this.Down(r, c) == 0) return;
            var far = Far(all, this.Rows, corner.Substring(0, slash), r);
            var farCol = Far(all, this.Cols, corner.Substring(slash + 1), c);
            var down = 1;
            while (r + down <= far && !this.Stopped(r, c, r + down, r + down, c, farCol)) down++;
            var right = 1;
            while (c + right <= farCol && !this.Stopped(r, c, r, r + down - 1, c + right, c + right)) right++;
            for (var i = r; i < r + down; i++)
            {
                for (var k = c; k < c + right; k++)
                {
                    this.downs[(i * this.Cols.Count) + k] = 0;
                    this.rights[(i * this.Cols.Count) + k] = 0;
                }
            }

            this.downs[(r * this.Cols.Count) + c] = down;
            this.rights[(r * this.Cols.Count) + c] = right;
            this.Spanned = this.Spanned || down > 1 || right > 1;
        }

        // True when a cell in rows from-to and columns left-right stops a merge from r and c.
        private bool Stopped(int r, int c, int from, int to, int left, int right)
        {
            for (var i = from; i <= to; i++)
            {
                for (var k = left; k <= right; k++) if (this.Stops(r, c, i, k)) return true;
            }

            return false;
        }

        // The index among shown of id, or of the last shown one before it in all (flow order), and
        // at least from. From when id is not in the table.
        private static int Far(List<string> all, List<string> shown, string id, int from)
        {
            var far = -1;
            for (var i = 0; i < all.Count; i++)
            {
                if (shown.IndexOf(all[i]) >= 0) far = shown.IndexOf(all[i]);
                if (all[i] == id) return Math.Max(far, from);
            }

            return from;
        }

        /// <summary>
        /// The grid of the table whose flow is at table as text, the source a format writes and
        /// reads: rows joined by a line feed, cells by a tab, each cell its
        /// <see cref="Code"/> with the props <paramref name="shows"/> lets through. Null without a
        /// document, and for a table with no row or no column that shows, which no format writes.
        /// </summary>
        public static string Source(Doc doc, string table, SpecTable specs, Func<string, bool> shows)
        {
            var grid = doc == null ? null : Of(doc, table, specs);
            if (grid == null || grid.Rows.Count == 0 || grid.Cols.Count == 0) return null;
            var text = "";
            for (var r = 0; r < grid.Rows.Count; r++)
            {
                for (var c = 0; c < grid.Cols.Count; c++) text += (c > 0 ? "\t" : r > 0 ? "\n" : "") + Code(CellItems(doc, Find(doc, Cell(table, grid.Rows[r], grid.Cols[c])), specs, shows));
            }

            return text;
        }

        /// <summary>
        /// The code of a cell's content in a table's source: its paragraphs as items, each a break
        /// and then its characters and objects (each with its source), as one line of JSON runs
        /// (Word-style cells, PR #229). A format writes a cell from it and reads one into it; an Edit
        /// and a paste replay it into the cell. An object a format read has no id yet: it is written as "".
        /// </summary>
        public static string Code(List<Item> items)
        {
            var named = items;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Kind != ItemKind.Object || items[i].Id != null) continue;
                if (named == items) named = new List<Item>(items);
                named[i] = Item.OfObject("", items[i].Type, items[i].Props, items[i].Text);
            }

            return DocDump.WriteItems(named);
        }

        /// <summary>Each cell's <see cref="Code"/> in a table's source, row by row.</summary>
        public static List<string> Codes(string source)
        {
            var codes = new List<string>();
            var rows = source.Split('\n');
            for (var r = 0; r < rows.Length; r++) codes.AddRange(rows[r].Split('\t'));
            return codes;
        }

        /// <summary>The items of a cell's <see cref="Code"/>: a break first, always.</summary>
        public static List<Item> Items(string code)
        {
            return DocJson.ReadItems(code);
        }

        /// <summary>The code of a cell nobody typed in: one paragraph, empty.</summary>
        public const string Empty = "[{\"break\":1}]";

        /// <summary>
        /// The items a cell's code holds, from its flow (null for a cell nobody typed in): per
        /// paragraph that shows, a break with its shape, then its text and objects that show, each with
        /// only the props <paramref name="shows"/> lets through. An object carries its source, a table its
        /// own grid's and its sizes, as the body's do. <see cref="CellMap"/> gives where each one is.
        /// </summary>
        public static List<Item> CellItems(Doc doc, Flow cell, SpecTable specs, Func<string, bool> shows)
        {
            var items = new List<Item>();
            if (cell == null) return new List<Item> { Item.OfBreak(Props.Empty) };
            var starts = ParaText.Starts(cell, specs);
            for (var b = 0; b < starts.Count; b++)
            {
                var head = ParaText.Head(cell, starts[b], specs);
                items.Add(Item.OfBreak(Shown(head < 0 ? Props.Empty : cell.Items[head].Props, shows)));
                var end = ParaText.End(cell, starts[b], specs);
                for (var i = starts[b] + 1; i < end; i++)
                {
                    var item = cell.Items[i];
                    if (ParaText.IsText(item, specs)) items.Add(Item.OfChar(item.Text, Shown(item.Props, shows)));
                    else if (ParaText.IsUnit(item, specs)) items.Add(Owned(doc, cell.Path, item, specs, shows));
                }
            }

            return items;
        }

        // An object of a cell as its code holds it: its source, and a table's sizes in its props, as a format reads them.
        private static Item Owned(Doc doc, string path, Item item, SpecTable specs, Func<string, bool> shows)
        {
            var props = Shown(item.Props, shows);
            if (item.Type != Type) return Item.OfObject(item.Id, item.Type, props, ParaText.Source(doc, path, item, specs));
            var table = path + "/" + item.Id;
            var sizes = Read(Sizes(doc, table, item, specs) ?? "");
            for (var p = 0; p < sizes.Count; p++) props = props.With(sizes.KeyAt(p), sizes.ValueAt(p));
            return Item.OfObject(item.Id, item.Type, props, Source(doc, table, specs, shows));
        }

        /// <summary>The model offset of each item <see cref="CellItems"/> gives, -1 for the break of a first paragraph whose break is hidden.</summary>
        public static List<int> CellMap(Flow cell, SpecTable specs)
        {
            var map = new List<int>();
            var starts = ParaText.Starts(cell, specs);
            for (var b = 0; b < starts.Count; b++)
            {
                map.Add(starts[b]);
                var end = ParaText.End(cell, starts[b], specs);
                for (var i = starts[b] + 1; i < end; i++) if (ParaText.IsUnit(cell.Items[i], specs)) map.Add(i);
            }

            return map;
        }

        /// <summary>
        /// What the cells of a source read as, their looks aside: each cell's paragraphs and text
        /// (Reconcile.Content). Two sources with the same text line up cell by cell, item by item.
        /// </summary>
        public static string Text(string source)
        {
            var text = "";
            var rows = source.Split('\n');
            for (var r = 0; r < rows.Length; r++)
            {
                var cells = rows[r].Split('\t');
                for (var c = 0; c < cells.Length; c++) text += (c > 0 ? "\t" : r > 0 ? "\u0001" : "") + Reconcile.Content(Items(cells[c]));
            }

            return text;
        }

        /// <summary>The flow at path, or null when nobody made it.</summary>
        public static Flow Find(Doc doc, string path)
        {
            for (var f = 0; f < doc.Flows.Count; f++) if (doc.Flows[f].Path == path) return doc.Flows[f];
            return null;
        }

        private static Props Shown(Props props, Func<string, bool> shows)
        {
            var shown = Props.Empty;
            for (var p = 0; p < props.Count; p++) if (shows(props.KeyAt(p))) shown = shown.With(props.KeyAt(p), props.ValueAt(p));
            return shown;
        }

        /// <summary>
        /// A size as stored: "120px" (a whole number of px, 1 to 9999), "2*" or "0.5*" (a share;
        /// "*" is "1*"), or null for auto and for anything else.
        /// </summary>
        public static string Size(string text)
        {
            if (text == null) return null;
            var px = text.Length > 2 && text.Substring(text.Length - 2) == "px" ? text.Substring(0, text.Length - 2) : null;
            if (px != null) return px.Length <= 4 && SpecTable.Only(px, 0, "0123456789") && px[0] != '0' ? text : null;
            if (text == "*") return "1*";
            var share = text.Length > 1 && text[text.Length - 1] == '*' ? text.Substring(0, text.Length - 1) : null;
            var dot = share == null ? -1 : share.IndexOf('.');
            var whole = share != null && share.Length <= 6 && SpecTable.Only(share, 0, "0123456789.") && dot == share.LastIndexOf('.') && dot != 0 && dot != share.Length - 1;
            return whole && Number(text) > 0 ? text : null;
        }

        /// <summary>The number of a size: its px, or its share; 0 for auto.</summary>
        public static double Number(string size)
        {
            if (size == null) return 0;
            var digits = size[size.Length - 1] == '*' ? size.Substring(0, size.Length - 1) : size.Substring(0, size.Length - 2);
            double value = 0;
            double scale = 0;
            for (var i = 0; i < digits.Length; i++)
            {
                var digit = "0123456789".IndexOf(digits[i]);
                if (digit < 0)
                {
                    scale = 1;
                    continue;
                }

                if (scale > 0) scale = scale / 10;
                value = scale > 0 ? value + (scale * digit) : (value * 10) + digit;
            }

            return value;
        }

        /// <summary>
        /// The sizes of the table whose flow is at table, as Markdown keeps them in a comment
        ///: "cols: 2* 120px auto; rows: auto 40px; height: 300px; style: grid header-row", each part only
        /// when it says more than auto (the style, than the default look, <see cref="TableStyle.Text"/>). Null when all is auto.
        /// </summary>
        public static string Sizes(Doc doc, string table, Item item, SpecTable specs)
        {
            var grid = Of(doc, table, specs);
            var parts = new List<string>();
            if (!Auto(grid.ColSizes)) parts.Add("cols: " + Listed(grid.ColSizes));
            if (!Auto(grid.RowSizes)) parts.Add("rows: " + Listed(grid.RowSizes));
            var height = Size(item.Props.Get(HeightKey));
            if (height != null && height[height.Length - 1] != '*') parts.Add("height: " + height);
            if (TableStyle.Text(item.Props) != null) parts.Add("style: " + TableStyle.Text(item.Props));
            var text = "";
            for (var i = 0; i < parts.Count; i++) text += (i > 0 ? "; " : "") + parts[i];
            return parts.Count == 0 ? null : text;
        }

        /// <summary>The sizes text of a table read from a format, from the props <see cref="Read"/> gave it. Null for none.</summary>
        public static string Sizes(Props props)
        {
            var parts = new List<string>();
            if (props.Get("cols") != null) parts.Add("cols: " + props.Get("cols"));
            if (props.Get("rows") != null) parts.Add("rows: " + props.Get("rows"));
            if (props.Get(HeightKey) != null) parts.Add("height: " + props.Get(HeightKey));
            if (TableStyle.Text(props) != null) parts.Add("style: " + TableStyle.Text(props));
            var text = "";
            for (var i = 0; i < parts.Count; i++) text += (i > 0 ? "; " : "") + parts[i];
            return parts.Count == 0 ? null : text;
        }

        /// <summary>
        /// The props a sizes text (<see cref="Sizes"/>) gives a table read from a format: "cols" and
        /// "rows", sizes by spaces with "auto" for none, "height", and the style's props (<see cref="TableStyle.Read"/>).
        /// Parts it cannot read are left out.
        /// </summary>
        public static Props Read(string text)
        {
            var props = Props.Empty;
            var parts = text.Split(';');
            for (var i = 0; i < parts.Length; i++)
            {
                var part = Ordinal.Trim(parts[i]);
                var colon = part.IndexOf(':');
                if (colon < 0) continue;
                var key = Ordinal.Trim(part.Substring(0, colon));
                var value = Ordinal.Trim(part.Substring(colon + 1));
                if (key == "height") props = props.With(HeightKey, value.Length > 2 && value.Substring(value.Length - 2) == "px" ? Size(value) : null);
                if (key == "style") props = TableStyle.Read(props, value);
                if (key != "cols" && key != "rows") continue;
                var sizes = new List<string>();
                var words = value.Split(' ');
                for (var w = 0; w < words.Length; w++) if (words[w].Length > 0) sizes.Add(Size(words[w]));
                props = props.With(key, Auto(sizes) ? null : Listed(sizes));
            }

            return props;
        }

        /// <summary>
        /// True when two sizes texts (<see cref="Sizes"/>) say the same and the first names nothing this build does not
        /// read: their parts but the style alike, in order, and their styles the same look (<see cref="TableStyle.Same"/>).
        /// </summary>
        public static bool SameSizes(string text, string other)
        {
            var style = StyleIn(text);
            return style != null && Unstyled(text) == Unstyled(other) && TableStyle.Same(style, StyleIn(other) ?? "");
        }

        // A sizes text's parts but its style, trimmed, by "; ".
        private static string Unstyled(string text)
        {
            var kept = "";
            var parts = text.Split(';');
            for (var i = 0; i < parts.Length; i++)
            {
                var part = Ordinal.Trim(parts[i]);
                if (part.Length > 0 && Ordinal.IndexOf(part, "style:", 0) != 0) kept += (kept.Length > 0 ? "; " : "") + part;
            }

            return kept;
        }

        // The value of a sizes text's style part, "" for none, null for more than one (the reader keeps only what
        // the last one says, so an edit would drop the others).
        private static string StyleIn(string text)
        {
            string style = "";
            var seen = false;
            var parts = text.Split(';');
            for (var i = 0; i < parts.Length; i++)
            {
                var part = Ordinal.Trim(parts[i]);
                if (Ordinal.IndexOf(part, "style:", 0) != 0) continue;
                if (seen) return null;
                seen = true;
                style = part.Substring(6);
            }

            return style;
        }

        /// <summary>The size at index in a "cols" or "rows" list (<see cref="Read"/>); null past its end and for auto.</summary>
        public static string At(string list, int index)
        {
            var words = list == null ? new string[0] : list.Split(' ');
            return index < words.Length ? Size(words[index]) : null;
        }

        private static bool Auto(List<string> sizes)
        {
            for (var i = 0; i < sizes.Count; i++) if (sizes[i] != null) return false;
            return true;
        }

        private static string Listed(List<string> sizes)
        {
            var text = "";
            for (var i = 0; i < sizes.Count; i++) text += (i > 0 ? " " : "") + (sizes[i] ?? "auto");
            return text;
        }

        /// <summary>The rows and columns of a grid's source, as "2x3".</summary>
        public static string Shape(string source)
        {
            var rows = source.Split('\n');
            return rows.Length + "x" + rows[0].Split('\t').Length;
        }

        /// <summary>The text of the cell at a row and a column, counted among those that show.</summary>
        public string Text(int row, int col)
        {
            return this.texts[(row * this.Cols.Count) + col];
        }
    }
}
