namespace Editor.Tests.Shared
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// The laws, as seeded runs. Each returns null when the law held for the seed, or what
    /// broke, with the seed. Only <see cref="Rng"/> decides what a seed does, so a seed is the
    /// same run on .NET and in the browser.
    /// </summary>
    public static class Laws
    {
        /// <summary>A reach that no document here outgrows: a selection or a Set can cover all of it.</summary>
        public const int Whole = 1000000;

        /// <summary>The seed <see cref="Print"/> is pinned for.</summary>
        public const int PrintSeed = 7;

        /// <summary>
        /// What <see cref="Print"/> gives for that seed, on .NET and in the browser. A change to
        /// Core or to the run changes it: take the new value from the .NET fact that fails,
        /// and the browser test then tells whether the browser agrees.
        /// </summary>
        public const string Printed = "2509:702494145";

        // A flow no object owns, for a body with no object yet.
        private const string Unowned = "b/o1/c";

        /// <summary>
        /// The order law. Two or three seats edit, undo and redo, while their batches and what
        /// the authority sends back are handed over in a random order, for
        /// <paramref name="steps"/> steps. In one seed of three, one seat is slow: what is sent
        /// to it waits on the wire, and it catches up only now and then. At the end every seat
        /// must hold the authority's document.
        /// </summary>
        /// <param name="reach">
        /// The most items one selection or one Set covers. A long run needs a short reach, as
        /// real edits have: every unseen insert inside a delete adds a Set.
        /// </param>
        public static string Order(int seed, int steps, int reach)
        {
            try
            {
                var verdict = Run(seed, steps, reach, null).Verdict();
                return verdict == null ? null : "order law, seed " + seed + ": " + verdict;
            }
            catch (Exception error)
            {
                return "order law, seed " + seed + ": " + error.Message;
            }
        }

        /// <summary>
        /// The order law's run, for a caller that watches the seats while they change:
        /// <paramref name="ready"/> is given the relay before the first step.
        /// </summary>
        public static Relay Run(int seed, int steps, int reach, Action<Relay> ready)
        {
            return Mixed(Seeded(seed), steps, reach, ready);
        }

        /// <summary>
        /// A print of the document a short run of the order law ends with: the length of its
        /// dump, and a hash of it. Runtimes that give the same print did the same run.
        /// </summary>
        public static string Print(int seed)
        {
            var dump = DocDump.Write(Run(seed, 100, Whole, null).Authority.Doc);
            var hash = 0;
            for (var i = 0; i < dump.Length; i++) hash = (hash << 5) ^ ((hash >> 27) & 31) ^ dump[i];
            return dump.Length + ":" + (hash & 0x7FFFFFFF);
        }

        /// <summary>
        /// The undo law. Seats type, each its own letter, move their carets, delete, press Enter,
        /// accept or keep struck pieces, insert tables, type in their cells and add or delete their
        /// rows and columns, and now and then take a step back or bring one back, on the
        /// order law's wire. Then every seat takes
        /// back all it did. The live text that is left, paragraph breaks and cell text too, is the
        /// text the document started with (one paragraph or three):
        /// each letter is hidden by its own seat's undo, or struck inside text another seat
        /// took back. And it is the same again once every seat has brought all of it back and
        /// taken it back a second time.
        /// </summary>
        public static string Undo(int seed)
        {
            try
            {
                var rng = Seeded(seed);
                var seats = 2 + rng.Next(2);
                var pick = rng.Next(3);
                var relay = new Relay(pick == 0 ? "" : pick == 1 ? "Hello big world" : "Hello\nbig\nworld", seats);
                var text = Live(relay.Authority.Doc, relay.Specs);
                for (var step = 0; step < 80; step++)
                {
                    var index = rng.Next(seats);
                    var seat = relay.Seats[index];
                    var roll = rng.Next(13);
                    if (roll == 12) TableStep(seat, rng, "abcd".Substring(index, 1));
                    else if (roll < 4) seat.Execute(Commands.Type("abcd".Substring(index, 1)), Origins.Typed);
                    else if (roll == 4) seat.Select(Sel.Caret(Doc.Body, 1 + rng.Next(seat.Doc.Open(Doc.Body).Items.Count)));
                    else if (roll == 5) Replay(seat, rng.Next(3) == 0);
                    else if (roll < 8) relay.StepUp(index);
                    else if (roll < 10) relay.StepDown(index);
                    else Press(seat, rng);
                }

                All(relay, rng, false);
                var verdict = Left(relay, text, "took back all it did");
                if (verdict == null)
                {
                    All(relay, rng, true);
                    All(relay, rng, false);
                    verdict = Left(relay, text, "brought all of it back and took it back again");
                }

                return verdict == null ? null : "undo law, seed " + seed + ": " + verdict;
            }
            catch (Exception error)
            {
                return "undo law, seed " + seed + ": " + error.Message;
            }
        }

        /// <summary>
        /// The hold law. One seat holds now and then, as the LLM seat does between two Reads,
        /// and Reads at random points, while every seat edits, undoes and redoes on the order
        /// law's wire. Half the holding seat's edits are Edit calls: find and replace on its
        /// Markdown, headings too. It takes back through UndoEdit, as the AI does. A Read, or
        /// switching the hold off, leaves the seat holding nothing. At the
        /// end, once the seat has Read, every seat holds the authority's document. No edit
        /// reaches ahead of the body's first break: the Markdown writer needs that break, and no
        /// command puts text there.
        /// </summary>
        public static string Hold(int seed)
        {
            try
            {
                var rng = Seeded(seed);
                var seats = 2 + rng.Next(2);
                var relay = new Relay(rng.Next(3) == 0 ? "" : "Hello big world", seats);
                var reader = relay.Seats[rng.Next(seats)];
                reader.Hold = true;
                var ids = new List<Ids>();
                for (var i = 0; i < seats; i++) ids.Add(new Ids("f" + i));

                for (var step = 0; step < 100; step++)
                {
                    var index = rng.Next(seats);
                    var seat = relay.Seats[index];
                    var roll = rng.Next(12);
                    if (roll == 0)
                    {
                        var redo = rng.Next(3) == 0;
                        if (seat == reader && !redo) reader.UndoEdit();
                        else Replay(seat, redo);
                    }
                    else if (roll < 5 && seat == reader && rng.Next(2) == 0) Replace(seat, rng);
                    else if (roll < 5) Edit(seat, rng, ids[index], "abcd".Substring(index, 1), Whole, 1);
                    else if (roll < 7) relay.StepUp(index);
                    else if (roll < 9) relay.StepDown(index);
                    else if (roll < 11)
                    {
                        reader.Hold = rng.Next(2) == 0;
                        if (!reader.Hold && reader.Held != 0) return "hold law, seed " + seed + ", step " + step + ": seat " + reader.Seat + " holds " + reader.Held + " ops after its hold was switched off";
                    }
                    else
                    {
                        reader.Read(Markdown.Format);
                        if (reader.Held != 0) return "hold law, seed " + seed + ", step " + step + ": seat " + reader.Seat + " holds " + reader.Held + " ops after a Read";
                    }
                }

                relay.Drain();
                reader.Read(Markdown.Format);
                relay.Drain(); // A Read can now send a correction (D5-1).
                var verdict = relay.Verdict();
                return verdict == null ? null : "hold law, seed " + seed + ": " + verdict;
            }
            catch (Exception error)
            {
                return "hold law, seed " + seed + ": " + error.Message;
            }
        }

        /// <summary>
        /// The op laws. On a random document, an Insert or a Set and then its inverse leave
        /// the same visible document.
        /// </summary>
        public static string Ops(int seed)
        {
            try
            {
                var rng = Seeded(seed);
                var relay = Mixed(rng, 60, Whole, null);
                var doc = relay.Authority.Doc;
                var ids = new Ids("law");
                for (var round = 0; round < 20; round++)
                {
                    var ops = RawOps(doc, rng.Next(6) == 0 ? Owned(doc, rng) : Doc.Body, rng, ids, relay.Specs, "k", Whole, 0);
                    var before = Visible(doc, relay.Specs);
                    var inverses = new List<List<Op>>();
                    for (var i = 0; i < ops.Count; i++) inverses.Add(ops[i].Apply(doc, relay.Specs, "law.u." + round));
                    for (var i = inverses.Count - 1; i >= 0; i--)
                    {
                        for (var k = 0; k < inverses[i].Count; k++) inverses[i][k].Apply(doc, relay.Specs, null);
                    }

                    if (Visible(doc, relay.Specs) != before) return "op law, seed " + seed + ", round " + round + ": " + ops[0].Describe() + " and its inverse changed what shows";
                }

                return null;
            }
            catch (Exception error)
            {
                return "op law, seed " + seed + ": " + error.Message;
            }
        }

        /// <summary>
        /// The crossing law (s3-arch A4), on ops alone. On a document of three to six paragraphs,
        /// two lists of one to three edits each are drawn, moves of whole paragraphs among them.
        /// Whichever list counts as first, either list applied and then the other as Cross made
        /// it current give the same document. Ten pairs a seed.
        /// </summary>
        public static string Crossing(int seed)
        {
            var pair = 0;
            try
            {
                var rng = Seeded(seed);
                var specs = SpecTable.Standard();
                for (; pair < 10; pair++)
                {
                    var doc = Paragraphs(rng);
                    var ids = new Ids("law");
                    var a = Draws(doc, rng, ids, specs, "a");
                    var b = Draws(doc, rng, ids, specs, "b");
                    var verdict = Crossed(doc, a, b, specs) ?? Crossed(doc, b, a, specs);
                    if (verdict != null) return "crossing law, seed " + seed + ", pair " + pair + ": " + verdict;
                }

                return null;
            }
            catch (Exception error)
            {
                return "crossing law, seed " + seed + ", pair " + pair + ": " + error.Message;
            }
        }

        // Small seeds start xorshift with few bits set, so their first numbers are alike: skip those.
        private static Rng Seeded(int seed)
        {
            var rng = new Rng(seed);
            for (var i = 0; i < 8; i++) rng.Next(2);
            return rng;
        }

        // Seats that edited, undid and redid while the wire handed their messages over in a
        // random order, and then caught up.
        private static Relay Mixed(Rng rng, int steps, int reach, Action<Relay> ready)
        {
            var seats = 2 + rng.Next(2);
            var relay = new Relay(rng.Next(3) == 0 ? "" : "Hello big world", seats);
            if (ready != null) ready(relay);
            var holds = rng.Next(3) == 0 ? rng.Next(seats) : -1;
            var ids = new List<Ids>();
            for (var i = 0; i < seats; i++) ids.Add(new Ids("f" + i));

            for (var step = 0; step < steps; step++)
            {
                var index = rng.Next(seats);
                var seat = relay.Seats[index];
                var roll = rng.Next(10);
                if (roll == 0) Replay(seat, rng.Next(3) == 0);
                else if (roll < 5) Edit(seat, rng, ids[index], "abcd".Substring(index, 1), reach, 0);
                else if (roll < 7) relay.StepUp(index);
                else if (index != holds) relay.StepDown(index);
                else if (rng.Next(20) == 0) CatchUp(relay, index);
            }

            relay.Drain();
            return relay;
        }

        private static void CatchUp(Relay relay, int seat)
        {
            while (relay.StepDown(seat))
            {
            }
        }

        private static void Replay(Session seat, bool redo)
        {
            if (redo) seat.Redo();
            else seat.Undo();
        }

        // Every seat undoes, or redoes, all it can, while the wire goes on handing messages over.
        private static void All(Relay relay, Rng rng, bool redo)
        {
            for (var i = 0; i < relay.Seats.Count; i++)
            {
                var seat = relay.Seats[i];
                while ((redo ? seat.RedoDepth : seat.UndoDepth) > 0)
                {
                    Replay(seat, redo);
                    relay.StepUp(rng.Next(relay.Seats.Count));
                    relay.StepDown(rng.Next(relay.Seats.Count));
                }
            }
        }

        // Once the wire is empty: what the seats differ on, or the live text that should not be there.
        private static string Left(Relay relay, string text, string when)
        {
            relay.Drain();
            var verdict = relay.Verdict();
            var live = Live(relay.Authority.Doc, relay.Specs);
            return verdict != null || live == text ? verdict : "\"" + live + "\" is live text after every seat " + when;
        }

        // One edit: a command on a random selection of the body, or raw ops at random places.
        // Nothing reaches ahead of item floor: 0 is anywhere, 1 is behind a flow's first break.
        private static void Edit(Session seat, Rng rng, Ids ids, string letter, int reach, int floor)
        {
            if (rng.Next(4) > 0)
            {
                var path = rng.Next(6) == 0 ? Owned(seat.Doc, rng) : Doc.Body;
                seat.ApplyLocal(RawOps(seat.Doc, path, rng, ids, seat.Specs, letter, reach, floor), Origin(rng), seat.Selection);
                return;
            }

            var count = seat.Doc.Open(Doc.Body).Items.Count;
            var one = floor + rng.Next(count + 1 - floor);
            var other = rng.Next(3) == 0 ? one : End(rng, one, count + 1, reach) - 1;
            var forward = rng.Next(2) == 0;
            seat.Select(new Sel(new Pos(Doc.Body, forward ? one : other, Bias.Before), new Pos(Doc.Body, forward ? other : one, Bias.Before)));

            var pick = rng.Next(8);
            seat.Execute(
                pick == 0 ? Commands.Enter : pick == 1 ? Commands.Backspace : pick == 2 ? Commands.Delete : pick == 3 ? Commands.Type("q")
                : pick == 6 ? Commands.Accept : pick == 7 ? Commands.Keep : Commands.Toggle(SpecTable.Bold),
                pick == 3 ? Origin(rng) : Origins.Command);

            // Bold at a caret is a pending look: the next typed text takes it.
            if (pick == 5) seat.Execute(Commands.Type("m"), Origin(rng));
        }

        // A command other than typing, on a random selection of the body: a caret one time in
        // three. Keep only while every strike is the seat's own delete, and no move: else
        // "everyone took back all" does not mean the start text. An undo gives way to another
        // seat's Keep (plan §9, the known corner's family), and a move step that another seat's
        // move crossed is a dead press (QM1, M13).
        private static void Press(Session seat, Rng rng)
        {
            var count = seat.Doc.Open(Doc.Body).Items.Count;
            var one = 1 + rng.Next(count);
            var other = rng.Next(3) == 0 ? one : 1 + rng.Next(count);
            seat.Select(new Sel(new Pos(Doc.Body, one, Bias.Before), new Pos(Doc.Body, other, Bias.Before)));
            var commands = new Command[] { Commands.Delete, Commands.Backspace, Commands.Enter, Commands.Accept, Commands.Keep };
            var pick = rng.Next(commands.Length);
            if (pick < 4 || OwnStrikes(seat)) seat.Execute(commands[pick]);
        }

        // True when every struck item of the body is struck by deletes of the seat's own.
        private static bool OwnStrikes(Session seat)
        {
            var own = seat.Specs.HideKey(seat.Seat + ".");
            var items = seat.Doc.Open(Doc.Body).Items;
            for (var i = 0; i < items.Count; i++)
            {
                var keys = seat.Specs.StruckBy(items[i].Props);
                for (var k = 0; k < keys.Count; k++) if (keys[k].Length < own.Length || keys[k].Substring(0, own.Length) != own) return false;
            }

            return true;
        }

        // One Edit call: one to four characters of the seat's Markdown, replaced by a letter, a
        // bold letter, a new block, an escaped star, a heading's #, a new heading block or
        // nothing. A quote found twice is refused. A quote of a heading's # takes the level
        // away or changes it. The Markdown holds each object's source, so a pipe table too: a
        // quote inside it retypes cells, or is refused for a new shape (table_shape).
        private static void Replace(Session seat, Rng rng)
        {
            var text = Markdown.Write(seat.Doc.Open(Doc.Body), seat.Specs, seat.Doc).Text;
            var from = rng.Next(text.Length);
            var length = 1 + rng.Next(4);
            if (from + length > text.Length) length = text.Length - from;
            var replaces = new string[] { "", "e", "**e**", "\n\ne", "e\\*", "# e", "\n\n## e" };
            var pairs = new List<FindReplace>();
            pairs.Add(new FindReplace(text.Substring(from, length), replaces[rng.Next(replaces.Length)]));
            seat.Edit(Markdown.Format, pairs);
        }

        // The flow a random object of the body or of a cell, at any depth, owns, so an edit there
        // meets a hide over the object (the cross-flow meet). Unowned while there is no object. For
        // a table, two times in three one of its cells, by any row and column it holds, hidden ones
        // too, so typing meets a delete of a row, a column or the table (s6-arch step 5).
        private static string Owned(Doc doc, Rng rng)
        {
            doc.Open(Doc.Body);
            var objects = new List<string>();
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                var items = doc.Flows[f].Items;
                var holder = doc.Flows[f].Path == Doc.Body || TableOf(doc, Up(doc.Flows[f].Path, 2));
                for (var i = 0; holder && i < items.Count; i++) if (items[i].Kind == ItemKind.Object) objects.Add(doc.Flows[f].Path + "/" + items[i].Id);
            }

            if (objects.Count == 0) return Unowned;
            var path = objects[rng.Next(objects.Count)];
            var rows = new List<string>();
            var cols = new List<string>();
            Flow flow = null;
            for (var f = 0; f < doc.Flows.Count; f++) if (doc.Flows[f].Path == path) flow = doc.Flows[f];
            for (var i = 0; flow != null && i < flow.Items.Count; i++)
            {
                if (flow.Items[i].Type == TableGrid.Row) rows.Add(flow.Items[i].Id);
                if (flow.Items[i].Type == TableGrid.Col) cols.Add(flow.Items[i].Id);
            }

            return rows.Count == 0 || cols.Count == 0 || rng.Next(3) == 0 ? path : TableGrid.Cell(path, rows[rng.Next(rows.Count)], cols[rng.Next(cols.Count)]);
        }

        // One table step of the undo law, as a person makes it: with no table showing, a table at
        // the caret; else the seat's letter typed at the end of a cell, a row or column added
        // beside one, or one deleted.
        private static void TableStep(Session seat, Rng rng, string letter)
        {
            var items = seat.Doc.Open(Doc.Body).Items;
            string table = null;
            for (var i = 0; i < items.Count; i++) if (items[i].Type == TableGrid.Type && !seat.Specs.IsHidden(items[i].Props)) table = Doc.Body + "/" + items[i].Id;
            var grid = table == null ? null : TableGrid.Of(seat.Doc, table, seat.Specs);
            if (grid == null || grid.Rows.Count == 0 || grid.Cols.Count == 0)
            {
                seat.Execute(Commands.Table(1 + rng.Next(2), 1 + rng.Next(2)));
                return;
            }

            var r = rng.Next(grid.Rows.Count);
            var c = rng.Next(grid.Cols.Count);
            var pick = rng.Next(7);
            if (pick < 2) seat.Execute(Commands.Retext(TableGrid.Cell(table, grid.Rows[r], grid.Cols[c]), grid.Text(r, c) + letter), Origins.Typed);
            else if (pick == 2) seat.Execute(rng.Next(2) == 0 ? Commands.AddRow(table, grid.Rows[r], rng.Next(2) == 0) : Commands.AddColumn(table, grid.Cols[c], rng.Next(2) == 0));
            else if (pick == 5) seat.Execute(Commands.Merge(table, grid.Rows[r], grid.Cols[c], rng.Next(2) == 0));
            else if (pick == 6) seat.Execute(Commands.Split(table, grid.Rows[r], grid.Cols[c]));
            else seat.Execute(pick == 3 ? Commands.DeleteRow(table, grid.Rows[r]) : Commands.DeleteColumn(table, grid.Cols[c]));
        }

        private static string Origin(Rng rng)
        {
            return rng.Next(2) == 0 ? Origins.Typed : Origins.Command;
        }

        // One time in eight in the body, a move of whole paragraphs, where there is room for one.
        // Else an Insert of text, a break or an object: in the body or a cell one time in four a
        // table with a row and a column (a cell holds what the body holds), in a table's flow a row
        // or a column; no break in a cell. Or a Set that hides a range or changes its
        // bold, one time in four as text typed over the range: an Insert, then the Set on what
        // followed it; in a table's flow the bold-off Set is a merge or split instead (Span). Every place is random from item floor on: with floor 0, the one ahead of a
        // flow's first break too. A flow with no item from floor on gets an Insert.
        private static List<Op> RawOps(Doc doc, string path, Rng rng, Ids ids, SpecTable specs, string letter, int reach, int floor)
        {
            var count = doc.Open(path).Items.Count;
            var ops = path == Doc.Body && rng.Next(8) == 0 ? Move(doc, path, rng) : new List<Op>();
            if (ops.Count > 0) return ops;

            var kind = rng.Next(10);
            if (kind < 5 || count <= floor)
            {
                var roll = rng.Next(8);
                var cell = TableOf(doc, Up(path, 2));
                var table = TableOf(doc, path);
                var items = roll == 0 && !cell ? new[] { Item.OfBreak(Props.Empty) }
                    : roll == 1 && table ? new[] { Item.OfObject("o" + ids.Next(), rng.Next(2) == 0 ? TableGrid.Row : TableGrid.Col, Props.Empty) }
                    : roll == 1 ? new[] { Item.OfObject("o" + ids.Next(), (path == Doc.Body || cell) && rng.Next(4) == 0 ? TableGrid.Type : "eq", Props.Empty) }
                    : Item.Chars(letter + (roll > 5 ? "!" : ""), roll == 7 ? Props.Empty.With(SpecTable.Bold, SpecTable.On) : Props.Empty);
                ops.Add(new InsertOp(path, floor + rng.Next(count + 1 - floor), items));
                if (items[0].Type != TableGrid.Type) return ops;

                // The table's flow is opened first, as the flow of any draw is (count above).
                doc.Open(path + "/" + items[0].Id);
                ops.Add(new InsertOp(path + "/" + items[0].Id, 1, new[] { Item.OfObject("o" + ids.Next(), TableGrid.Row, Props.Empty), Item.OfObject("o" + ids.Next(), TableGrid.Col, Props.Empty) }));
                return ops;
            }

            var from = floor + rng.Next(count - floor);
            var to = End(rng, from, count, reach);
            if (kind == 9 && TableOf(doc, path)) return Span(doc.Open(path), from, rng);
            var typed = rng.Next(4) == 0 ? 1 : 0;
            if (typed == 1) ops.Add(new InsertOp(path, from, Item.Chars("z", Props.Empty)));
            ops.Add(kind < 8
                ? new SetOp(path, from + typed, to + typed, specs.HideKey(ids.Next()), SpecTable.On)
                : new SetOp(path, from + typed, to + typed, SpecTable.Bold, kind == 8 ? SpecTable.On : null));
            return ops;
        }

        // In a table's flow, a merge Set on the item at from (s7-arch rule T): span: and any column's
        // id, and a corner of any row and column the flow holds, hidden ones too, or one time in
        // three a split. On an item that is no row, or a corner before its anchor, the grid clips it.
        private static List<Op> Span(Flow flow, int from, Rng rng)
        {
            var ids = new List<string>();
            for (var i = 0; i < flow.Items.Count; i++) if (flow.Items[i].Kind == ItemKind.Object) ids.Add(flow.Items[i].Id);
            var ops = new List<Op>();
            if (ids.Count == 0) return ops;
            var corner = rng.Next(3) == 0 ? null : TableGrid.Corner(ids[rng.Next(ids.Count)], ids[rng.Next(ids.Count)]);
            ops.Add(new SetOp(flow.Path, from, from + 1, SpecTable.Span + ids[rng.Next(ids.Count)], corner));
            return ops;
        }

        // True when path is the flow a table owns, in the body or a cell at any depth.
        private static bool TableOf(Doc doc, string path)
        {
            for (var f = 0; path != null && f < doc.Flows.Count; f++)
            {
                var items = doc.Flows[f].Items;
                for (var i = 0; i < items.Count; i++) if (items[i].Kind == ItemKind.Object && doc.Flows[f].Path + "/" + items[i].Id == path) return items[i].Type == TableGrid.Type;
            }

            return false;
        }

        // The path n segments up (a cell's table is two up: table/row/col); null past the top.
        private static string Up(string path, int n)
        {
            for (; n > 0 && path != null; n--) path = path.LastIndexOf('/') < 0 ? null : path.Substring(0, path.LastIndexOf('/'));
            return path;
        }

        // A move of whole paragraphs (s3-arch A4): from a break, hidden or not, to the break one
        // or two breaks on or the flow's end, to before a break outside that block or the flow's
        // end. None when the flow has nowhere else to put it.
        private static List<Op> Move(Doc doc, string path, Rng rng)
        {
            var items = doc.Open(path).Items;
            var breaks = new List<int>();
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Kind == ItemKind.Break) breaks.Add(i);
            }

            breaks.Add(items.Count);
            var ops = new List<Op>();
            var start = rng.Next(breaks.Count - 1);
            var end = start + 1 + rng.Next(2);
            if (end > breaks.Count - 1) end = breaks.Count - 1;
            var places = breaks.Count - (end - start + 1);
            if (places == 0) return ops;

            var target = rng.Next(places);
            ops.Add(new MoveOp(path, breaks[start], breaks[end], breaks[target < start ? target : target + end - start + 1]));
            return ops;
        }

        // A body of three to six paragraphs, "A" to "F", each with up to two more letters. The
        // flow's own break starts the first.
        private static Doc Paragraphs(Rng rng)
        {
            var doc = new Doc();
            var items = doc.Open(Doc.Body).Items;
            var count = 3 + rng.Next(4);
            for (var p = 0; p < count; p++)
            {
                if (p > 0) items.Add(Item.OfBreak(Props.Empty));
                items.AddRange(Item.Chars("ABCDEF".Substring(p, 1) + "xy".Substring(0, rng.Next(3)), Props.Empty));
            }

            return doc;
        }

        // One to three edits drawn on a copy of the document, each on what the ones before it left.
        private static List<Op> Draws(Doc doc, Rng rng, Ids ids, SpecTable specs, string letter)
        {
            var copy = doc.Clone();
            var ops = new List<Op>();
            for (var n = 1 + rng.Next(3); n > 0; n--)
            {
                var drawn = rng.Next(2) == 0 ? Move(copy, Doc.Body, rng) : RawOps(copy, Doc.Body, rng, ids, specs, letter, Whole, 0);
                for (var i = 0; i < drawn.Count; i++)
                {
                    drawn[i].Apply(copy, specs, "law");
                    ops.Add(drawn[i]);
                }
            }

            return ops;
        }

        // first, then later as Cross made it current; and later, then first as Cross made it current.
        private static string Crossed(Doc doc, List<Op> first, List<Op> later, SpecTable specs)
        {
            var laterOut = new List<Op>();
            var firstOut = OpLists.Cross(first, later, laterOut, specs);
            var one = Applied(doc, first, laterOut, specs);
            var other = Applied(doc, later, firstOut, specs);
            return one == other ? null : Described(first) + " first, " + Described(later) + " later: " + one + " but " + other;
        }

        private static string Applied(Doc doc, List<Op> ops, List<Op> more, SpecTable specs)
        {
            var copy = doc.Clone();
            for (var i = 0; i < ops.Count; i++) ops[i].Apply(copy, specs, "law");
            for (var i = 0; i < more.Count; i++) more[i].Apply(copy, specs, "law");
            return DocDump.Write(copy);
        }

        private static string Described(List<Op> ops)
        {
            var line = "";
            for (var i = 0; i < ops.Count; i++) line += (i == 0 ? "[" : "; ") + ops[i].Describe();
            return line + "]";
        }

        // Where a range that starts at from ends: 1 to reach items on, and not past count.
        private static int End(Rng rng, int from, int count, int reach)
        {
            return from + 1 + rng.Next(count - from < reach ? count - from : reach);
        }

        // The body's text and paragraph breaks that are neither hidden nor struck, a break as ¶
        // (N-1); then each other flow's text of that kind, after its path ("b/t/r/c:x").
        private static string Live(Doc doc, SpecTable specs)
        {
            var text = "";
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                var items = doc.Flows[f].Items;
                var flow = "";
                for (var i = 0; i < items.Count; i++)
                {
                    var props = items[i].Props;
                    if (specs.IsHidden(props) || specs.IsStruck(props)) continue;
                    if (items[i].Kind == ItemKind.Break && f == 0) flow += "¶";
                    else if (items[i].Kind == ItemKind.Char) flow += items[i].Text;
                }

                text += f == 0 ? flow : flow.Length > 0 ? " " + doc.Flows[f].Path + ":" + flow : "";
            }

            return text;
        }

        // The document as it shows: the dump of a copy without its hidden items.
        private static string Visible(Doc doc, SpecTable specs)
        {
            var copy = doc.Clone();
            for (var f = 0; f < copy.Flows.Count; f++)
            {
                var items = copy.Flows[f].Items;
                for (var i = items.Count - 1; i >= 0; i--)
                {
                    if (specs.IsHidden(items[i].Props)) items.RemoveAt(i);
                }
            }

            return DocDump.Write(copy);
        }
    }
}
