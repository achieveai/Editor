namespace Editor.Core.Formats
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Sync;

    /// <summary>
    /// Writes a document as JSON: each flow as runs of items with their properties. Two equal
    /// documents give the same string on both runtimes, so dumps can be compared as text.
    /// Hidden items are in it. <see cref="DocJson.Read"/> reads it back. It also writes a batch,
    /// the wire form between a seat and the authority (<see cref="WriteBatch"/>).
    /// </summary>
    public static class DocDump
    {
        private const string Hex = "0123456789abcdef";

        public static string Write(Doc doc)
        {
            var flows = ByPath(doc);
            var text = "{\"flows\":[";
            for (var i = 0; i < flows.Count; i++) text += (i == 0 ? "\n " : ",\n ") + WriteFlow(flows[i]);
            return text + "\n]}";
        }

        /// <summary>
        /// A batch as one line of JSON, which <see cref="DocJson.ReadBatch"/> reads back as an equal
        /// batch: its id, seat, user, base version, origin, selections and ops, each op whole. It
        /// holds document text: never send it to a server log.
        /// </summary>
        public static string WriteBatch(Batch batch)
        {
            var text = "{\"id\":" + Quote(batch.Id) + ",\"seat\":" + Quote(batch.Seat) + ",\"user\":" + Quote(batch.User)
                + ",\"base\":" + batch.BaseVersion + ",\"origin\":" + Quote(batch.Origin)
                + ",\"before\":" + WriteSel(batch.SelBefore) + ",\"after\":" + WriteSel(batch.SelAfter) + ",\"ops\":[";
            for (var i = 0; i < batch.Ops.Length; i++) text += (i == 0 ? "" : ",") + WriteOp(batch.Ops[i]);
            return text + "]}";
        }

        /// <summary>
        /// Items as one line of JSON runs, which <see cref="DocJson.ReadItems"/> reads back as equal
        /// items: the code of a table cell's content (TableGrid.Code). It holds no tab and no line feed.
        /// </summary>
        public static string WriteItems(List<Item> items)
        {
            return "[" + WriteRuns(items, true, "", ",") + "]";
        }

        private static string WriteSel(Sel sel)
        {
            return "{\"anchor\":" + WritePos(sel.Anchor) + ",\"head\":" + WritePos(sel.Head) + "}";
        }

        private static string WritePos(Pos pos)
        {
            return "{\"path\":" + Quote(pos.Path) + ",\"offset\":" + pos.Offset + ",\"bias\":" + (pos.Bias == Bias.After ? "1" : "0") + "}";
        }

        // One op: {"insert":path,"at":n,"items":[runs]}, {"set":path,"from":n,"to":n,"key":k,"value":v or null,
        // "yields":0 or 1,"objects":null or [ids]} or {"move":path,"start":n,"end":n,"target":n}.
        private static string WriteOp(Op op)
        {
            var insert = op as InsertOp;
            if (insert != null)
            {
                var items = new List<Item>(insert.Items);
                return "{\"insert\":" + Quote(op.Path) + ",\"at\":" + insert.At + ",\"items\":[" + WriteRuns(items, true, "", ",") + "]}";
            }

            var set = op as SetOp;
            if (set != null)
            {
                var objects = "null";
                if (set.Objects != null)
                {
                    objects = "[";
                    for (var i = 0; i < set.Objects.Length; i++) objects += (i == 0 ? "" : ",") + Quote(set.Objects[i]);
                    objects += "]";
                }

                return "{\"set\":" + Quote(op.Path) + ",\"from\":" + set.From + ",\"to\":" + set.To
                    + ",\"key\":" + Quote(set.Key) + ",\"value\":" + Quote(set.Value) + ",\"yields\":" + (set.Yields ? "1" : "0")
                    + ",\"objects\":" + objects + "}";
            }

            var move = op as MoveOp;
            if (move == null) throw new NotSupportedException("A batch cannot carry an op of kind " + op.Kind + ".");
            return "{\"move\":" + Quote(op.Path) + ",\"start\":" + move.Start + ",\"end\":" + move.End + ",\"target\":" + move.Target + "}";
        }

        private static List<Flow> ByPath(Doc doc)
        {
            var sorted = new List<Flow>();
            for (var i = 0; i < doc.Flows.Count; i++)
            {
                // From the end: flows are mostly added in path order, so this is one step each.
                var at = sorted.Count;
                while (at > 0 && string.CompareOrdinal(sorted[at - 1].Path, doc.Flows[i].Path) > 0) at--;
                sorted.Insert(at, doc.Flows[i]);
            }

            return sorted;
        }

        private static string WriteFlow(Flow flow)
        {
            return "{\"path\":" + Quote(flow.Path) + ",\"runs\":[" + WriteRuns(flow.Items, false, "\n  ", ",\n  ") + "\n ]}";
        }

        private static string WriteRuns(List<Item> items, bool sources, string first, string next)
        {
            var text = "";
            var from = 0;
            while (from < items.Count)
            {
                var to = RunEnd(items, from);
                text += (from == 0 ? first : next) + WriteRun(items, from, to, sources);
                from = to;
            }

            return text;
        }

        // A run is characters with the same properties, or one break, or one object.
        private static int RunEnd(List<Item> items, int from)
        {
            var first = items[from];
            var to = from + 1;
            while (first.Kind == ItemKind.Char && to < items.Count
                && items[to].Kind == ItemKind.Char && items[to].Props.SameAs(first.Props))
            {
                to++;
            }

            return to;
        }

        // With sources, an object that carries its source (Item.Text) writes it as "source": a batch is exact.
        private static string WriteRun(List<Item> items, int from, int to, bool sources)
        {
            var first = items[from];
            var chars = "";
            for (var i = from; i < to && first.Kind == ItemKind.Char; i++) chars += items[i].Text;

            var head = first.Kind == ItemKind.Char ? "\"text\":" + Quote(chars)
                : first.Kind == ItemKind.Break ? "\"break\":1"
                : "\"object\":" + Quote(first.Id) + ",\"type\":" + Quote(first.Type) + (sources && first.Text != null ? ",\"source\":" + Quote(first.Text) : "");

            var props = "";
            for (var i = 0; i < first.Props.Count; i++)
            {
                props += (i == 0 ? ",\"props\":{" : ",") + Quote(first.Props.KeyAt(i)) + ":" + Quote(first.Props.ValueAt(i));
            }

            return "{" + head + props + (first.Props.Count > 0 ? "}" : "") + "}";
        }

        // A JSON string, or null for null.
        private static string Quote(string text)
        {
            if (text == null) return "null";

            // Runs of plain units go in whole, and the pieces join once (Chunks): a nested table's code is quoted again
            // at each level, so on .NET a += per unit would cost the square of its length.
            var quoted = new Chunks();
            quoted.Add("\"");
            var run = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var code = text[i];
                if (code != '"' && code != '\\' && code >= 32) continue;
                quoted.Add(text.Substring(run, i - run));
                run = i + 1;
                if (code == '"' || code == '\\') quoted.Add("\\" + text.Substring(i, 1));
                else quoted.Add("\\u00" + Hex.Substring(code >> 4, 1) + Hex.Substring(code & 15, 1));
            }

            quoted.Add(text.Substring(run));
            quoted.Add("\"");
            return quoted.Text;
        }
    }
}
