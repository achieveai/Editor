namespace Editor.Core.Surface
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;

    /// <summary>What changed between two texts: from Start, Removed characters gave way to Inserted.</summary>
    public sealed class TextDiff
    {
        public readonly int Start;
        public readonly int Removed;
        public readonly string Inserted;

        public TextDiff(int start, int removed, string inserted)
        {
            this.Start = start;
            this.Removed = removed;
            this.Inserted = inserted;
        }
    }

    /// <summary>
    /// The one routine from text to ops: "this paragraph read A, now it reads B" becomes an
    /// Insert of the new characters and a Set that hides the removed ones.
    /// </summary>
    public static class Reconcile
    {
        // One character per object type, for Replay's line-up (Units).
        private const string TypeUnits = "\uE000\uE001\uE002\uE003\uE004\uE005\uE006\uE007";

        /// <summary>A scan from both ends that leaves the changed middle.</summary>
        public static TextDiff Diff(string before, string after)
        {
            return Diff(before, after, before.Length);
        }

        /// <summary>
        /// As <see cref="Diff(string, string)"/>, with the common start at most
        /// <paramref name="most"/> characters: the change began there or earlier.
        /// </summary>
        public static TextDiff Diff(string before, string after, int most)
        {
            var start = 0;
            while (start < most && start < before.Length && start < after.Length && before[start] == after[start]) start++;

            var beforeEnd = before.Length;
            var afterEnd = after.Length;
            while (beforeEnd > start && afterEnd > start && before[beforeEnd - 1] == after[afterEnd - 1])
            {
                beforeEnd--;
                afterEnd--;
            }

            return new TextDiff(start, beforeEnd - start, after.Substring(start, afterEnd - start));
        }

        /// <summary>
        /// The ops that make the paragraph at <paramref name="start"/> read as the diff says.
        /// The new characters take the look of the text they replace or follow.
        /// </summary>
        public static List<Op> ToOps(Flow flow, int start, TextDiff diff, SpecTable specs, Ids ids)
        {
            var ops = new List<Op>();
            var added = diff.Inserted.Length;
            var at = ParaText.ToModel(flow, start, diff.Start, specs);
            var last = ParaText.ToModel(flow, start, diff.Start + diff.Removed, specs);
            if (added > 0)
            {
                ops.Add(new InsertOp(flow.Path, at, Item.Chars(diff.Inserted, ParaText.Look(flow, at, last, specs))));
            }

            if (diff.Removed > 0)
            {
                // From the first removed character to the last, as they sit once the insert is in.
                var first = ParaText.ToModel(flow, start, diff.Start + 1, specs) - 1;
                ops.Add(new SetOp(flow.Path, first + added, last + added, specs.HideKey(ids.Next()), SpecTable.On));
            }

            return ops;
        }

        /// <summary>
        /// The model offset of a caret at <paramref name="caret"/> characters into the new text,
        /// as it will be once the ops of <see cref="ToOps"/> are applied. Call it before they are.
        /// </summary>
        public static int CaretAfter(Flow flow, int start, TextDiff diff, SpecTable specs, int caret)
        {
            var added = diff.Inserted.Length;
            if (caret < diff.Start) return ParaText.ToModel(flow, start, caret, specs);
            if (caret <= diff.Start + added) return ParaText.ToModel(flow, start, diff.Start, specs) + caret - diff.Start;
            return ParaText.ToModel(flow, start, caret - added + diff.Removed, specs) + added;
        }

        /// <summary>Items as text, one character each: "\n" for a break, <see cref="ParaText.Island"/> for an object, else the character.</summary>
        public static string Content(List<Item> items)
        {
            var content = new Chunks();
            for (var i = 0; i < items.Count; i++) content.Add(items[i].Kind == ItemKind.Break ? "\n" : items[i].Kind == ItemKind.Object ? ParaText.Island : items[i].Text);
            return content.Text;
        }

        /// <summary>
        /// An object a format read, as a new one in the flow at <paramref name="path"/>: a new id,
        /// and an Insert of its source, if any, cleaned as typed text or kept as written when locked (ParaText.Stored), into the flow it then owns, added to
        /// <paramref name="owned"/>. A paste and an Edit add objects so.
        /// </summary>
        public static Item Adopt(string path, Item item, Ids ids, List<Op> owned)
        {
            var id = ids.Next();
            var text = ParaText.Stored(item);
            if (text.Length > 0) owned.Add(new InsertOp(path + "/" + id, 1, Item.Chars(text, Props.Empty)));
            return Item.OfObject(id, item.Type, item.Props);
        }

        /// <summary>
        /// A table a format read, as a new one in the flow at <paramref name="path"/> (a file's text
        /// or a paste adds one; KeepsTables lets no other Edit): a new id, one Insert of its row and
        /// column objects into the flow it owns, and each cell's content from its code in the source
        /// (TableGrid.Code): an Insert of its paragraphs, text and objects (each taken as new, by
        /// <see cref="Take"/>, its own ops after the cell's Insert, so no flow gets ops before the object
        /// that owns it), and a Set of each row of the first paragraph's shape on the break the cell is
        /// born with. A cell with nothing makes no op.
        /// </summary>
        public static Item Grid(string path, Item item, Ids ids, List<Op> owned)
        {
            var id = ids.Next();
            var rows = item.Text.Split('\n');
            var width = rows[0].Split('\t').Length;
            var parts = new Item[rows.Length + width];
            for (var i = 0; i < parts.Length; i++)
            {
                var size = i < rows.Length ? TableGrid.At(item.Props.Get("rows"), i) : TableGrid.At(item.Props.Get("cols"), i - rows.Length);
                parts[i] = Item.OfObject(ids.Next(), i < rows.Length ? TableGrid.Row : TableGrid.Col, Props.Empty.With(TableGrid.SizeKey, size));
            }

            owned.Add(new InsertOp(path + "/" + id, 1, parts));
            for (var r = 0; r < rows.Length; r++)
            {
                var cells = rows[r].Split('\t');
                for (var c = 0; c < width && c < cells.Length; c++)
                {
                    var cell = TableGrid.Cell(path + "/" + id, parts[r].Id, parts[rows.Length + c].Id);
                    var items = TableGrid.Items(cells[c]);
                    var rest = new Item[items.Count - 1];
                    var inner = new List<Op>();
                    for (var k = 1; k < items.Count; k++) rest[k - 1] = items[k].Kind == ItemKind.Char ? Item.OfChar(ParaText.Plain(ParaText.Clean(items[k].Text)), items[k].Props) : items[k].Kind == ItemKind.Object ? Take(cell, items[k], ids, inner) : items[k];
                    if (rest.Length > 0) owned.Add(new InsertOp(cell, 1, rest));
                    owned.AddRange(inner);
                    for (var p = 0; p < items[0].Props.Count; p++) owned.Add(new SetOp(cell, 0, 1, items[0].Props.KeyAt(p), items[0].Props.ValueAt(p)));
                }
            }

            return Item.OfObject(id, item.Type, item.Props.With("cols", null).With("rows", null));
        }

        /// <summary>An object a format read, as a new one: a table by <see cref="Grid"/>, any other by <see cref="Adopt"/>.</summary>
        public static Item Take(string path, Item item, Ids ids, List<Op> owned)
        {
            return item.Type == TableGrid.Type ? Grid(path, item, ids, owned) : Adopt(path, item, ids, owned);
        }

        private static bool IsSizes(string key)
        {
            return key == "cols" || key == "rows";
        }

        // A changed "cols" or "rows" of a kept table: a Set of the size of each of its columns or
        // rows that shows, by position, where it differs. Auto takes the size off.
        private static void Sizes(Doc doc, string own, Props was, Props now, SpecTable specs, List<Op> ops)
        {
            var grid = TableGrid.Of(doc, own, specs);
            var items = doc.Open(own).Items;
            foreach (var key in new[] { "cols", "rows" })
            {
                if (was.Get(key) == now.Get(key)) continue;
                var ids = key == "cols" ? grid.Cols : grid.Rows;
                for (var i = 0; i < ids.Count; i++)
                {
                    var size = TableGrid.At(now.Get(key), i);
                    for (var at = 0; at < items.Count; at++) if (items[at].Kind == ItemKind.Object && items[at].Id == ids[i] && items[at].Props.Get(TableGrid.SizeKey) != size) ops.Add(new SetOp(own, at, at + 1, TableGrid.SizeKey, size));
                }
            }
        }

        /// <summary>
        /// The ops that turn the items of <paramref name="flow"/> that read as
        /// <paramref name="before"/> into ones that read as <paramref name="after"/>: a Set for
        /// each property that differs on a kept item, then an Insert of the new items, then a Set
        /// that hides the removed ones. Items line up by content, so both lists must start with a
        /// break. <paramref name="map"/> holds the model offset of each item of before, and is
        /// changed to hold that of each item of after. A new character takes what the text shows
        /// of it, and the look of what it replaces that the text cannot show
        /// (<paramref name="shows"/> false), as typed text would. An object lines up only with
        /// one of its type. A kept one whose source differs gets the ops that retype the flow it owns
        /// in <paramref name="doc"/>, both sources cleaned as stored; a new one is adopted (<see cref="Adopt"/>).
        /// </summary>
        public static void Replay(Flow flow, List<int> map, List<Item> before, List<Item> after, SpecTable specs, Ids ids, List<Op> ops, Func<string, bool> shows, Doc doc = null)
        {
            var path = flow.Path;
            var types = new List<string>();
            var oldText = Units(before, types);
            var newText = Units(after, types);
            var diff = AtBoundary(Diff(oldText, newText), oldText, newText);
            var added = diff.Inserted.Length;
            for (var k = 0; k < before.Count; k++)
            {
                if (k >= diff.Start && k < diff.Start + diff.Removed) continue;

                var kept = after[k < diff.Start ? k : k - diff.Removed + added];
                var now = kept.Props;
                var was = before[k].Props;
                var table = kept.Type == TableGrid.Type;
                var source = table ? kept.Text : ParaText.Stored(kept);
                var stored = table ? before[k].Text : ParaText.Stored(before[k]);
                if (before[k].Kind == ItemKind.Object && doc != null && source != stored)
                {
                    var own = path + "/" + flow.Items[map[k]].Id;
                    if (table) Cells(doc, own, before[k].Text, source, specs, ids, ops, shows);
                    else ops.AddRange(ToOps(doc.Open(own), 0, Diff(stored, source), specs, ids));
                }

                // A table's "cols" and "rows" (TableGrid.Read) are the sizes of its column and row objects.
                if (table && doc != null) Sizes(doc, path + "/" + flow.Items[map[k]].Id, was, now, specs, ops);
                for (var p = 0; p < was.Count; p++)
                {
                    if (table && IsSizes(was.KeyAt(p))) continue;
                    if (now.Get(was.KeyAt(p)) != was.ValueAt(p)) SetOne(path, map[k], was.KeyAt(p), now.Get(was.KeyAt(p)), ops);
                }

                for (var p = 0; p < now.Count; p++)
                {
                    if (table && IsSizes(now.KeyAt(p))) continue;
                    if (was.Get(now.KeyAt(p)) == null) SetOne(path, map[k], now.KeyAt(p), now.ValueAt(p), ops);
                }
            }

            // The paragraph after the change keeps the shape the text cannot show, on the break that
            // now starts it. One made of new text only has none; a joined one keeps the first's.
            var head = diff.Start - 1;
            while (before[head].Kind != ItemKind.Break) head--;
            var tail = LastBreak(before, diff.Start, diff.Removed, head);
            var newHead = LastBreak(after, diff.Start, added, -1);
            var ownText = head < diff.Start - 1;
            var rows = Unshown(flow, map[tail], specs, shows);
            if (!ownText && newHead < 0 && tail != head) Reshape(path, map[head], Unshown(flow, map[head], specs, shows), rows, ops);
            if (!ownText && newHead >= 0 && tail == head) Reshape(path, map[head], rows, Props.Empty, ops);

            // New text goes in just after the kept item ahead of it; the removed items then sit after it.
            var at = map[diff.Start - 1] + 1;
            var look = ParaText.Look(flow, at, diff.Removed > 0 ? map[diff.Start + diff.Removed - 1] + 1 : at, specs);
            var items = new Item[added];
            var owned = new List<Op>();
            for (var k = 0; k < added; k++)
            {
                var item = after[diff.Start + k];
                items[k] = item.Kind == ItemKind.Object ? Take(path, item, ids, owned) : Unseen(item, item.Kind != ItemKind.Break ? look : diff.Start + k == newHead ? rows : Props.Empty, shows);
            }
            // A new block goes after the removed items and the hidden ones that end the paragraph:
            // text anchored to them stays in the paragraph.
            var block = added > 0 && items[0].Kind == ItemKind.Break;
            var place = block && diff.Removed > 0 ? map[diff.Start + diff.Removed - 1] + 1 : at;
            while (block && place < flow.Items.Count && specs.IsHidden(flow.Items[place].Props)) place++;
            var shift = place > at ? 0 : added;
            if (added > 0) ops.Add(new InsertOp(path, place, items));
            ops.AddRange(owned);
            if (diff.Removed > 0)
            {
                ops.Add(new SetOp(path, map[diff.Start] + shift, map[diff.Start + diff.Removed - 1] + 1 + shift, specs.HideKey(ids.Next()), SpecTable.On));
            }

            var next = new List<int>();
            for (var k = 0; k < diff.Start; k++) next.Add(map[k]);
            for (var k = 0; k < added; k++) next.Add(place + k);
            for (var k = diff.Start + diff.Removed; k < map.Count; k++) next.Add(map[k] + added);
            map.Clear();
            map.AddRange(next);
        }

        /// <summary>
        /// False when Replay would turn before into after by adding a table (unless mayAdd: a file's
        /// text, s7k) or by giving a table it keeps another number of rows or columns, in the body or
        /// in a cell at any depth: an Edit changes the text, looks and objects of cells, not the grids.
        /// </summary>
        public static bool KeepsTables(List<Item> before, List<Item> after, bool mayAdd)
        {
            var types = new List<string>();
            var oldText = Units(before, types);
            var newText = Units(after, types);
            var diff = AtBoundary(Diff(oldText, newText), oldText, newText);
            for (var k = 0; !mayAdd && k < diff.Inserted.Length; k++) if (after[diff.Start + k].Type == TableGrid.Type) return false;
            for (var k = 0; k < before.Count; k++)
            {
                var gone = k >= diff.Start && k < diff.Start + diff.Removed;
                var kept = k < diff.Start ? k : k - diff.Removed + diff.Inserted.Length;
                if (gone || before[k].Type != TableGrid.Type) continue;
                if (TableGrid.Shape(before[k].Text) != TableGrid.Shape(after[kept].Text)) return false;

                // Cell by cell, as Cells replays them: a table nested in one keeps its shape too.
                var was = TableGrid.Codes(before[k].Text);
                var now = TableGrid.Codes(after[kept].Text);
                for (var c = 0; c < was.Count; c++) if (was[c] != now[c] && !KeepsTables(TableGrid.Items(was[c]), TableGrid.Items(now[c]), mayAdd)) return false;
            }

            return true;
        }

        // The ops of each cell an Edit changed in the table whose flow is at table, by row and
        // column among those that show; the grids have one shape (KeepsTables). Each cell's code
        // before and after is replayed into its flow as a paragraph's text is: its paragraphs,
        // text and looks. A cell nobody typed in is not opened: its ops make it on every seat.
        private static void Cells(Doc doc, string table, string before, string after, SpecTable specs, Ids ids, List<Op> ops, Func<string, bool> shows)
        {
            var grid = TableGrid.Of(doc, table, specs);
            var was = before.Split('\n');
            var now = after.Split('\n');
            for (var r = 0; r < was.Length; r++)
            {
                var old = was[r].Split('\t');
                var cells = now[r].Split('\t');
                for (var c = 0; c < old.Length; c++)
                {
                    if (old[c] == cells[c]) continue;
                    var path = TableGrid.Cell(table, grid.Rows[r], grid.Cols[c]);
                    var cell = TableGrid.Find(doc, path) ?? new Flow(path);
                    Replay(cell, TableGrid.CellMap(cell, specs), TableGrid.Items(old[c]), TableGrid.Items(cells[c]), specs, ids, ops, shows, doc);
                }
            }
        }

        // Items as text for Replay, as Content gives them but with each object type its own
        // character, from a private-use table shared by both sides. A character of that table is
        // U+FFFC, which no text holds (Plain), so it never lines up with an object. Types past the
        // table throw.
        private static string Units(List<Item> items, List<string> types)
        {
            var units = new Chunks();
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Kind == ItemKind.Object && types.IndexOf(item.Type) < 0) types.Add(item.Type);
                if (types.Count > TypeUnits.Length) throw new NotSupportedException("Replay lines up at most " + TypeUnits.Length + " object types.");
                units.Add(item.Kind == ItemKind.Object ? TypeUnits.Substring(types.IndexOf(item.Type), 1) : item.Kind == ItemKind.Break ? "\n" : Ordinal.IndexOf(TypeUnits, item.Text, 0) >= 0 ? ParaText.Island : item.Text);
            }

            return units.Text;
        }

        // A change that adds or takes out a break, slid back over the letters it shares with the
        // text ahead of it, as far as the start of that text's paragraph. The diff puts it
        // as late as it can: a paragraph added above one that starts with the same letters would
        // otherwise begin inside the kept one, and its break would take the kept one's shape.
        // A change that already starts at a paragraph's end, as one that adds or takes out the
        // last paragraph does, stays there: the letters before it are the kept paragraph's.
        private static TextDiff AtBoundary(TextDiff diff, string before, string after)
        {
            var start = diff.Start;
            var removed = diff.Removed;
            var added = diff.Inserted.Length;
            if (before.Substring(start, removed).IndexOf('\n') < 0 && diff.Inserted.IndexOf('\n') < 0) return diff;
            if (start == before.Length || before[start] == '\n') return diff;

            while (before[start - 1] != '\n'
                && (removed == 0 || before[start + removed - 1] == before[start - 1])
                && (added == 0 || after[start + added - 1] == after[start - 1]))
            {
                start--;
            }

            return new TextDiff(start, removed, after.Substring(start, added));
        }

        // An item with the rows of look the text cannot show added: a character takes those of
        // the text it replaces, a break those of the paragraph it now starts.
        private static Item Unseen(Item item, Props look, Func<string, bool> shows)
        {
            if (item.Kind == ItemKind.Object) return item;
            var props = item.Props;
            for (var p = 0; p < look.Count; p++) if (!shows(look.KeyAt(p))) props = props.With(look.KeyAt(p), look.ValueAt(p));
            return item.Kind == ItemKind.Break ? Item.OfBreak(props) : Item.OfChar(item.Text, props);
        }

        // The last break of count items from start, or none.
        private static int LastBreak(List<Item> items, int start, int count, int none)
        {
            for (var k = start + count - 1; k >= start; k--) if (items[k].Kind == ItemKind.Break) return k;
            return none;
        }

        // The paragraph rows the text cannot show, of the break at this model offset. None at -1:
        // the line ahead of a hidden first break has no break of its own.
        private static Props Unshown(Flow flow, int offset, SpecTable specs, Func<string, bool> shows)
        {
            var rows = Props.Empty;
            var props = offset < 0 ? Props.Empty : specs.Paragraph(flow.Items[offset].Props);
            for (var p = 0; p < props.Count; p++) if (!shows(props.KeyAt(p))) rows = rows.With(props.KeyAt(p), props.ValueAt(p));
            return rows;
        }

        // Sets that give the break at this model offset rows in place of was.
        private static void Reshape(string path, int offset, Props was, Props rows, List<Op> ops)
        {
            if (offset < 0) return;
            for (var p = 0; p < was.Count; p++) if (rows.Get(was.KeyAt(p)) == null) SetOne(path, offset, was.KeyAt(p), null, ops);
            for (var p = 0; p < rows.Count; p++) if (was.Get(rows.KeyAt(p)) != rows.ValueAt(p)) SetOne(path, offset, rows.KeyAt(p), rows.ValueAt(p), ops);
        }

        // A Set of one item. It joins the last op when that sets the same value on the item just ahead.
        private static void SetOne(string path, int offset, string key, string value, List<Op> ops)
        {
            var last = ops.Count > 0 ? ops[ops.Count - 1] as SetOp : null;
            if (last != null && last.Path == path && last.To == offset && last.Key == key && last.Value == value && !last.Yields)
            {
                ops[ops.Count - 1] = new SetOp(path, last.From, offset + 1, key, value);
            }
            else
            {
                ops.Add(new SetOp(path, offset, offset + 1, key, value));
            }
        }
    }
}
