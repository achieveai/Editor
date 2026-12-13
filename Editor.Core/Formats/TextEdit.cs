namespace Editor.Core.Formats
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;

    /// <summary>What a Read gives: the seat's view as text, the blocks others changed since its last Read, and what the text does not show.</summary>
    public sealed class ReadResult
    {
        public readonly string Text;

        /// <summary>Block numbers, counted from 1 as in <see cref="Text"/>. Empty when nothing changed.</summary>
        public readonly List<int> Changed;

        /// <summary>The looks of the view the text does not show, as in <see cref="Written.Losses"/>.</summary>
        public readonly List<string> Losses;

        public ReadResult(string text, List<int> changed, List<string> losses)
        {
            this.Text = text;
            this.Changed = changed;
            this.Losses = losses;
        }
    }

    /// <summary>One edit of an Edit call: text quoted from the seat's view, and the text that replaces it. An empty quote is the whole text.</summary>
    public sealed class FindReplace
    {
        public readonly string Find;
        public readonly string Replace;

        public FindReplace(string find, string replace)
        {
            this.Find = find;
            this.Replace = replace;
        }
    }

    /// <summary>
    /// What an Edit gives. A refused one names its error, the pair it is about (counted from 1),
    /// the blocks the error points at and, for a quote not found, the text nearest it; nothing
    /// of it was applied. Otherwise <see cref="Changed"/> names the blocks the edit changed.
    /// Either way <see cref="Unseen"/> names the blocks others changed that the seat has not read.
    /// </summary>
    public sealed class EditResult
    {
        public const string NotFound = "not_found";
        public const string FoundTwice = "found_twice";

        /// <summary>The pair changes the paragraph type of block 1, which sits ahead of a hidden first break.</summary>
        public const string TypeFixed = "type_fixed";

        /// <summary>The final text has a look the document has no place for, which its first text did not have.</summary>
        public const string NotKept = "not_kept";

        /// <summary>A pair adds or deletes rows or columns of a table, adds a table, or puts one beside other content in its paragraph: only its cells' text may change.</summary>
        public const string TableShape = "table_shape";

        /// <summary>The seat has made every id it can (Ids.Max): nothing applied. A new seat on the document has ids again.</summary>
        public const string NoIds = "no_ids";

        /// <summary>Null when the edit was made.</summary>
        public readonly string Error;

        /// <summary>The refused pair, counted from 1. 0 when the edit was made.</summary>
        public readonly int Pair;

        /// <summary>
        /// For a quote not found: the text nearest it, in the text its pair met. Its block is
        /// in <see cref="Blocks"/>. "" otherwise, and when that text holds no character of the quote.
        /// </summary>
        public readonly string Nearest;

        /// <summary>The block of each match of a quote found twice, in order, or the block of <see cref="Nearest"/>. Empty otherwise.</summary>
        public readonly List<int> Blocks;

        /// <summary>Block numbers as the view now has them. Empty for a refused edit or one that changed nothing.</summary>
        public readonly List<int> Changed;

        /// <summary>
        /// The blocks the seat's held ops touch, numbered as the next Read will number them: the
        /// blocks that Read will name as changed. Empty when the seat holds nothing.
        /// </summary>
        public readonly List<int> Unseen;

        /// <summary>
        /// The rows the seat's held ops set that the call's format does not write, by name, each
        /// once: the next Read in that format will not show them either. Empty when there are none.
        /// </summary>
        public readonly List<string> UnseenLooks;

        /// <summary>For <see cref="NotKept"/>: the looks the document has no place for, as in <see cref="Parsed.Losses"/>. For a table kept alone (<see cref="TableShape"/>): why. Empty otherwise.</summary>
        public readonly List<string> Lost;

        internal readonly List<Op> Ops;

        /// <summary>Why the edit was refused, in one line the AI can read. "" when the code says it all.</summary>
        public string Reason
        {
            get
            {
                if (this.Error == TypeFixed) return "block 1 has no paragraph break of its own; its type cannot change";
                if (this.Error == TableShape && this.Lost.Count == 0) return "add or delete rows and columns on screen";
                if (this.Error == NoIds) return "this seat has made every id it can; nothing changed";
                var lost = "";
                for (var i = 0; i < this.Lost.Count; i++) lost += (i == 0 ? "" : "; ") + this.Lost[i];
                return lost;
            }
        }

        internal EditResult(string error, int pair, string nearest, List<int> blocks, List<int> changed, List<int> unseen, List<string> unseenLooks, List<string> lost, List<Op> ops)
        {
            this.Error = error;
            this.Pair = pair;
            this.Nearest = nearest;
            this.Blocks = blocks;
            this.Changed = changed;
            this.Unseen = unseen;
            this.UnseenLooks = unseenLooks;
            this.Lost = lost;
            this.Ops = ops;
        }
    }

    /// <summary>Find and replace on a flow written as text, turned into ops.</summary>
    public static class TextEdit
    {
        // The loss line of an Edit that adds struck text.
        private const string Struck = "struck text comes only from a delete";

        // The reason of an Edit that puts a table beside other content in its paragraph.
        private const string Alone = "a table stands alone in its paragraph: keep the paragraphs around it apart, and put new text in a paragraph of its own";

        /// <summary>
        /// The ops that make <paramref name="view"/>, written as <paramref name="format"/>, read as
        /// the pairs say, each pair applied to the text the one before it left. Every quote is
        /// checked before an op is made: one that is not found, or is found more than once,
        /// refuses the whole call, and no id is used.
        /// </summary>
        public static EditResult Plan(Flow view, SpecTable specs, Ids ids, List<FindReplace> pairs, ITextFormat format)
        {
            var doc = new Doc();
            doc.Flows[0] = view;
            return Plan(view, specs, ids, pairs, format, doc);
        }

        /// <summary>
        /// As <see cref="Plan(Flow, SpecTable, Ids, List{FindReplace}, ITextFormat)"/>, with the
        /// document that holds the flows the view's objects own: an Edit reads and retypes their
        /// sources, and gives a new object a flow of its own.
        /// </summary>
        public static EditResult Plan(Flow view, SpecTable specs, Ids ids, List<FindReplace> pairs, ITextFormat format, Doc doc)
        {
            // A picture's data stays out of the text: the view's resources go with each read of it.
            var written = format.Write(view, specs, doc);
            var back = format.Read(Markdown.WithResources(written.Text, written.Resources)).Items;

            // A file reads a block's trailing spaces as layout, and a seat may be typing them:
            // they leave the content and the map, so they read back and Replay leaves them be.
            var content = written.Content;
            var kept = new List<int>();
            kept.AddRange(written.Map);
            // A paragraph of spaces only, with no markers, writes a blank line and reads as none: its break goes too.
            for (var c = content.Length - 1; c > 0 && format.Name == Markdown.File; c--)
            {
                if (content[c] != ' ' || (c + 1 < content.Length && content[c + 1] != '\n')) continue;
                var gone = c > 1 && content[c - 1] == '\n' && content.Length == kept.Count && Markdown.Prefix(view.Items[kept[c - 1]].Props).Length == 0 ? 2 : 1;
                for (var g = 0; g < gone && content.Length == kept.Count + g; g++) kept.RemoveAt(c + 1 - gone);
                content = content.Substring(0, c + 1 - gone) + content.Substring(c + 1);
                c -= gone - 1;
            }

            // Text the format cannot hold as it is refuses the call: the caller sees why.
            var refused = new List<string> { "flow " + view.Path + " holds text its " + format.Name + " does not read back as" };
            if (Reconcile.Content(back) != content || !Same(back, written.Objects, format)) return new EditResult(EditResult.NotKept, 1, "", new List<int>(), new List<int>(), new List<int>(), new List<string>(), refused, new List<Op>());

            // The quotes. Each pair quotes the text the pair before it left.
            var texts = new List<string>();
            texts.Add(written.Text);
            for (var p = 0; p < pairs.Count; p++)
            {
                var text = texts[p];
                var find = pairs[p].Find;
                var at = 0;
                if (find.Length > 0)
                {
                    var found = Quote.Matches(text, find);
                    if (found.Count != 1) return Refused(p + 1, text, find, found, format);
                    at = found[0];
                }

                var length = find.Length == 0 ? text.Length : find.Length;
                texts.Add(text.Substring(0, at) + pairs[p].Replace + text.Substring(at + length));
            }

            // A look the final text gives that the document has no place for refuses the call
            // (not_kept), unless the first text gave it too. It is named by the first pair whose
            // text has it.
            var reads = new List<Parsed>();
            for (var p = 0; p < texts.Count; p++) reads.Add(format.Read(Markdown.WithResources(texts[p], written.Resources)));
            var lost = new List<string>();
            var losses = reads[texts.Count - 1].Losses;
            for (var i = 0; i < losses.Count; i++) if (!reads[0].Losses.Contains(losses[i])) lost.Add(losses[i]);

            // Struck text reads back plain, so more of it than the first text held is text an
            // Edit struck by hand: refused, named by the first pair whose text has more.
            if (lost.Count == 0 && reads[texts.Count - 1].Struck > reads[0].Struck)
            {
                var first = 1;
                while (reads[first].Struck <= reads[0].Struck) first++;
                return new EditResult(EditResult.NotKept, first, "", new List<int>(), new List<int>(), new List<int>(), new List<string>(), new List<string> { Struck }, new List<Op>());
            }

            if (lost.Count > 0)
            {
                var first = 1;
                while (!reads[first].Losses.Contains(lost[0])) first++;
                return new EditResult(EditResult.NotKept, first, "", new List<int>(), new List<int>(), new List<int>(), new List<string>(), lost, new List<Op>());
            }

            // Block 1 ahead of a hidden first break has no break of its own (-1) to carry a type,
            // so a pair that changes its type refuses the call, before any op or id is made.
            for (var p = 1; p < texts.Count && written.Map[0] < 0; p++)
            {
                if (!reads[p].Items[0].Props.SameAs(reads[p - 1].Items[0].Props))
                {
                    return new EditResult(EditResult.TypeFixed, p, "", new List<int> { 1 }, new List<int>(), new List<int>(), new List<string>(), new List<string>(), new List<Op>());
                }
            }

            // A table keeps its rows and columns, and none is added but from a file, before any op or id is made.
            for (var p = 1; p < texts.Count; p++)
            {
                if (!Reconcile.KeepsTables(reads[p - 1].Items, reads[p].Items, format.Name == Markdown.File))
                {
                    return new EditResult(EditResult.TableShape, p, "", new List<int>(), new List<int>(), new List<int>(), new List<string>(), new List<string>(), new List<Op>());
                }
            }

            // The ops, pair by pair, each made on the items the one before it left. A copy of the
            // view takes each pair's ops, so the next pair reads its look where this one left it.
            // A first run, with ids of no seat, refuses a pair that puts a table that was alone in
            // its paragraph beside anything else (s6 step 1 ruling), before any op or id is made.
            var crowded = Crowded(doc, view, specs);
            var ops = new List<Op>();
            for (var run = 0; run < 2; run++)
            {
                var trial = run == 0 ? new Ids("") : ids;
                var map = new List<int>();
                map.AddRange(kept);
                var copy = doc.Clone();
                var flow = copy.Open(view.Path);
                ops = new List<Op>();
                for (var p = 1; p < texts.Count; p++)
                {
                    var made = ops.Count;
                    Reconcile.Replay(flow, map, reads[p - 1].Items, reads[p].Items, specs, trial, ops, format.Shows, copy);
                    for (var o = made; o < ops.Count; o++) ops[o].Apply(copy, specs, null);
                    if (!Within(Crowded(copy, flow, specs), crowded)) return new EditResult(EditResult.TableShape, p, "", new List<int>(), new List<int>(), new List<int>(), new List<string>(), new List<string> { Alone }, new List<Op>());
                }
            }

            return new EditResult(null, 0, "", new List<int>(), new List<int>(), new List<int>(), new List<string>(), new List<string>(), ops);
        }

        // The ids of the tables that show in a paragraph with anything else that shows, in the view
        // and in every flow of the document: a table stands in the body or in a cell, at any depth.
        // Ids, not a count: a pair that crowds a table that was alone is refused even after an
        // earlier pair left another one alone. No document: the view only.
        private static List<string> Crowded(Doc doc, Flow view, SpecTable specs)
        {
            var crowded = new List<string>();
            var flows = new List<Flow> { view };
            for (var f = 0; doc != null && f < doc.Flows.Count; f++) if (doc.Flows[f].Path != view.Path) flows.Add(doc.Flows[f]);
            foreach (var flow in flows)
            {
                var starts = ParaText.Starts(flow, specs);
                for (var b = 0; b < starts.Count; b++)
                {
                    var end = ParaText.End(flow, starts[b], specs);
                    var more = ParaText.Text(flow, starts[b], specs).Length > 1;
                    for (var i = starts[b] + 1; more && i < end; i++) if (flow.Items[i].Type == TableGrid.Type && !specs.IsHidden(flow.Items[i].Props)) crowded.Add(flow.Items[i].Id);
                }
            }

            return crowded;
        }

        // True when every id of some is one of all.
        private static bool Within(List<string> some, List<string> all)
        {
            for (var i = 0; i < some.Count; i++) if (!all.Contains(some[i])) return false;
            return true;
        }

        // The objects of items against those written, in order (Content matched their places):
        // type, source, and each prop the format shows. A table's cells match by their text
        // (TableGrid.Text): Replay lines a cell's items up with its flow by that.
        private static bool Same(List<Item> items, List<Item> written, ITextFormat format)
        {
            var n = 0;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Kind != ItemKind.Object) continue;
                var was = written[n++];
                var table = was.Type == TableGrid.Type && items[i].Type == TableGrid.Type && items[i].Text != null && was.Text != null;
                if (items[i].Type != was.Type || (table ? TableGrid.Text(items[i].Text) != TableGrid.Text(was.Text) : items[i].Text != was.Text)) return false;
                if (table && !SameCells(items[i].Text, was.Text, format)) return false;
                foreach (var key in new[] { "src", "alt", "width" }) if (format.Shows(key) && items[i].Props.Get(key) != was.Props.Get(key)) return false;
            }

            return true;
        }

        // The objects of each cell of a table against those of the written one's, as Same matches the
        // body's: a nested table's cells too, at any depth. Same text (TableGrid.Text), so the same grid.
        private static bool SameCells(string source, string written, ITextFormat format)
        {
            var cells = TableGrid.Codes(source);
            var was = TableGrid.Codes(written);
            for (var c = 0; c < cells.Count; c++)
            {
                var objects = new List<Item>();
                foreach (var item in TableGrid.Items(was[c])) if (item.Kind == ItemKind.Object) objects.Add(item);
                if (!Same(TableGrid.Items(cells[c]), objects, format)) return false;
            }

            return true;
        }

        private static EditResult Refused(int pair, string text, string find, List<int> found, ITextFormat format)
        {
            var parsed = format.Read(text);
            var blocks = new List<int>();
            for (var i = 0; i < found.Count; i++) blocks.Add(parsed.BlockOf(found[i]));
            var nearest = found.Count == 0 ? Nearest(parsed, text, find, blocks) : "";
            var error = found.Count == 0 ? EditResult.NotFound : EditResult.FoundTwice;
            return new EditResult(error, pair, nearest, blocks, new List<int>(), new List<int>(), new List<string>(), new List<string>(), new List<Op>());
        }

        // For a quote not found: a window of the quote's length on the longest start or end of it
        // that the text holds (the start on a tie), widened by up to 10 characters each side and
        // kept inside the block where that start or end is. Adds the block to blocks. "" with no
        // block when the text holds no character of the quote.
        private static string Nearest(Parsed parsed, string text, string find, List<int> blocks)
        {
            var head = Quote.Longest(text, find, false);
            var tail = Quote.Longest(text, find, true);
            if (head == 0 && tail == 0) return "";

            var at = head >= tail ? Ordinal.IndexOf(text, find.Substring(0, head), 0) : Ordinal.IndexOf(text, find.Substring(find.Length - tail), 0);
            var block = parsed.BlockOf(at);
            blocks.Add(block);
            var from = parsed.BlockAt[block - 1];
            var to = block < parsed.BlockAt.Count ? parsed.BlockAt[block] : text.Length;
            while (to > from && text[to - 1] == '\n') to--;

            var start = head >= tail ? at : at + tail - find.Length;
            var first = Math.Max(start - 10, from);
            var last = Math.Max(Math.Min(start + find.Length + 10, to), first);
            return text.Substring(first, last - first);
        }
    }
}
