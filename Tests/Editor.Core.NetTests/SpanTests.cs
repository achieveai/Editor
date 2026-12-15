namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Slice 7c, table merge and split: a merge is one Set of span:<col> on the
    // anchor's row, naming the far corner by row and column ids; TableGrid clips it the same way
    // for every seat, the view, Markdown and HTML.
    public class SpanTests
    {
        private const string Table = "b/t";

        private static readonly SpecTable Specs = SpecTable.Standard();

        // Word-style cells (PR #229): HTML writes a table as a table element, a merge as its
        // colspan, so a copy carries it to Word; an html Edit elsewhere still reads back what it
        // wrote and applies. Fails if Html.Write leaves the table out, drops the merge, or writes
        // something an html Edit cannot read back.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_html_Edit_applies_beside_a_merged_table_and_a_copy_writes_its_table_element()
        {
            var room = Merged("r1/c2");
            var a = room.At("A");
            a.Html = new Html(AngleMarkup.Parse, Specs);
            var read = a.Read(Html.Format);
            var table = "<table>\n<tr><td colspan=\"2\"></td></tr>\n<tr><td></td><td></td></tr>\n</table>";
            Assert.Equal("<p>Hello</p>\n" + table, read.Text);
            Assert.Empty(read.Losses);

            Assert.Null(a.Edit(Html.Format, new List<FindReplace> { new FindReplace("Hello", "Hello!") }).Error);
            room.AllRead("Hello!¶", 2);

            a.Select(new Sel(new Pos(Doc.Body, 8, Bias.Before), new Pos(Doc.Body, 9, Bias.Before)));
            Assert.Equal(table, TableTests.Unstyled(a.Copy().Text));
        }

        // A copy's plain text writes a table one line per row, its cells by tab, a
        // covered cell empty; a selection of the whole body takes the text around it too.
        // Fails if the copy's content holds the island for a table rather than its grid.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_copy_writes_a_table_as_plain_text_one_line_per_row_and_a_tab_per_cell()
        {
            var a = Merged("r1/c2").At("A");
            a.Execute(Commands.Retext(Cell("r1", "c1"), "a"));
            a.Execute(Commands.Retext(Cell("r2", "c2"), "z"));
            a.Html = new Html(AngleMarkup.Parse, Specs);
            a.Select(new Sel(new Pos(Doc.Body, 7, Bias.Before), new Pos(Doc.Body, 8, Bias.Before)));
            Assert.Equal("a\t\n\tz", a.Copy().Content.Substring(1));
            a.Select(new Sel(new Pos(Doc.Body, 1, Bias.Before), new Pos(Doc.Body, 8, Bias.Before)));
            Assert.Equal("Hello\na\t\n\tz", a.Copy().Content.Substring(1));

            // PR #229 review: a line break in a cell is a space there, so the grid keeps its rows.
            a.Execute(Commands.Retext(Cell("r1", "c1"), "a" + ParaText.Line + "b"));
            a.Select(new Sel(new Pos(Doc.Body, 7, Bias.Before), new Pos(Doc.Body, 8, Bias.Before)));
            Assert.Equal("a b\t\n\tz", a.Copy().Content.Substring(1));
        }

        // Lead ruling after 7c: a copy leaves a cell's struck text out of both parts, as it does in
        // the body (struck text reads back plain, so a paste would make it live). "ab" in (r1, c2) is
        // deleted while "aZb" is typed inside it, then "q" typed after it.
        // Fails if the copy writes a cell's text with its struck items in the html or the plain text.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_copy_leaves_a_cell_s_struck_text_out_of_the_html_and_the_plain_text()
        {
            var seed = new List<Op>(Seed(1, 2, null, null, null));
            seed.Add(new InsertOp(Cell("r1", "c2"), 1, new[] { Item.OfChar("a", Props.Empty), Item.OfChar("b", Props.Empty) }));
            var room = new Room("Hello", seed.ToArray());
            Crossing(room, "A", s => s.Execute(Commands.Retext(Cell("r1", "c2"), "")), s => s.Execute(Commands.Retext(Cell("r1", "c2"), "aZb")));
            var a = room.At("A");
            a.Execute(Commands.Retext(Cell("r1", "c2"), "aZbq"));
            a.Html = new Html(AngleMarkup.Parse, Specs);
            a.Select(new Sel(new Pos(Doc.Body, 7, Bias.Before), new Pos(Doc.Body, 8, Bias.Before)));
            var copied = a.Copy();
            Assert.Equal("<table>\n<tr><td></td><td><p>q</p></td></tr>\n</table>", TableTests.Unstyled(copied.Text));
            Assert.Equal("\tq", copied.Content.Substring(1));
        }

        // A merge that would take in the anchor of another merge is refused, as one
        // that would take in a cell another merge covers: the other merge would vanish unseen. A merge
        // from a cell another merge covers (a stale popover) is refused the same way.
        // Fails if Commands.Merge checks only for covered cells, or merges from a covered one.
        [Fact]
        [Trait("Priority", "P1")]
        public void D1_a_merge_onto_the_anchor_of_another_merge_is_refused()
        {
            var room = new Room("Hello", Seed(3, 3, "r2", "c2", "r3/c3"));
            var a = room.At("A");
            foreach (var merge in new[] { Commands.Merge(Table, "r2", "c1", false), Commands.Merge(Table, "r1", "c2", true), Commands.Merge(Table, "r3", "c3", false) })
            {
                a.Execute(merge);
                Assert.Equal(Commands.MergeEdge, a.Status);
            }

            Assert.Empty(room.Committed);
        }

        // The grid rule on a corner that names an id the table lacks (a loaded document): that
        // side stays at the anchor, the other spans as named; a value with no slash is no merge.
        // Fails if TableGrid.Far spans past the anchor for an unknown id, or throws.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_corner_naming_an_id_the_table_lacks_spans_only_the_side_it_knows()
        {
            Assert.Equal("_ _ / _ _", Drawn(new Room("Hello", Seed(2, 2, "r1", "c1", "Z9/Z9")).At("A").Doc));
            Assert.Equal("_r2 _ / _", Drawn(new Room("Hello", Seed(2, 2, "r1", "c1", "r2/Z9")).At("A").Doc));
            Assert.Equal("_ _ / _ _", Drawn(new Room("Hello", Seed(2, 2, "r1", "c1", "garbage")).At("A").Doc));
        }

        // Merge-table rows. Each crossing runs in both commit orders, and every
        // seat ends with the same document and draws the same grid by that rule.
        // Fails if TableGrid clips a corner by position rather than by its row and column ids, or a
        // seat draws anything but the pure function of the document.
        [Fact]
        [Trait("Priority", "P0")]
        public void Merges_cross_typing_row_and_column_edits_and_each_other_and_every_seat_draws_one_grid()
        {
            foreach (var first in new[] { "A", "B" })
            {
                // Late typing into a cell the merge covers: the merge stops before it; cleared, it covers it again.
                var late = new Room("Hello", Seed(2, 2, null, null, null));
                Crossing(late, first, s => s.Execute(Commands.Merge(Table, "r1", "c1", false)), s => s.Execute(Commands.Retext(Cell("r1", "c2"), "z")));
                Agree(late, "_ z / _ _");
                late.At("B").Execute(Commands.Retext(Cell("r1", "c2"), ""));
                Agree(late, "_c2 / _ _");

                // Two overlapping merges: the first anchor in reading order covers the second, whose
                // span stays in the document, and a split of the first shows it again.
                var both = new Room("Hello", Seed(2, 2, null, null, null));
                Crossing(both, first, s => s.Execute(Commands.Merge(Table, "r1", "c1", false)), s => s.Execute(Commands.Merge(Table, "r1", "c2", true)));
                Agree(both, "_c2 / _ _");
                both.At("A").Execute(Commands.Split(Table, "r1", "c1"));
                Agree(both, "_ _r2 / _");

                // A merge down to r2 while r2 is deleted: the corner clips to r1, so nothing is merged.
                var gone = new Room("Hello", Seed(3, 2, null, null, null));
                Crossing(gone, first, s => s.Execute(Commands.Merge(Table, "r1", "c1", true)), s => s.Execute(Commands.DeleteRow(Table, "r2")));
                Agree(gone, "_ _ / _ _");

                // Inside a merge of r1-r3: a row deleted shrinks it, a row added grows it, a hidden
                // corner row clips to the last row that shows before it.
                var inside = new Room("Hello", Seed(3, 2, "r1", "c1", "r3/c1"));
                Crossing(inside, first, s => s.Execute(Commands.DeleteRow(Table, "r2")), s => s.Execute(Commands.AddRow(Table, "r1", true)));
                Agree(inside, "_r3 _ / _ / _");
                inside.At("A").Execute(Commands.DeleteRow(Table, "r3"));
                Agree(inside, "_r2 _ / _");

                // A merge right while its anchor's column is deleted: the anchor no longer shows, so no merge draws.
                var column = new Room("Hello", Seed(2, 2, null, null, null));
                Crossing(column, first, s => s.Execute(Commands.Merge(Table, "r1", "c1", false)), s => s.Execute(Commands.DeleteColumn(Table, "c1")));
                Agree(column, "_ / _");

                // A split and a merge down of one merge at once: one Set each of the same key, so the later commit wins.
                var split = new Room("Hello", Seed(2, 2, "r1", "c1", "r1/c2"));
                Crossing(split, first, s => s.Execute(Commands.Split(Table, "r1", "c1")), s => s.Execute(Commands.Merge(Table, "r1", "c1", true)));
                Agree(split, first == "A" ? "_r2c2 / " : "_ _ / _ _");
            }
        }

        // Struck text is text, so a merge never hides a piece someone must still
        // accept or keep. A delete of "ab" in (r1, c2) meets typing inside it: the cell holds only
        // struck text, so a merge over it is refused, and a merge stored over it clips before it on
        // every seat. A delete nobody met hides the text, and the cell counts as empty.
        // Fails if the grid or Merge counts struck text as empty, or hidden text as text.
        [Fact]
        [Trait("Priority", "P1")]
        public void N2_struck_text_stops_a_merge_and_hidden_text_does_not()
        {
            var seed = new List<Op>(Seed(2, 2, "r1", "c1", "r1/c2"));
            seed.Add(new InsertOp(Cell("r1", "c2"), 1, new[] { Item.OfChar("a", Props.Empty), Item.OfChar("b", Props.Empty) }));
            var room = new Room("Hello", seed.ToArray());
            Agree(room, "_ ab / _ _");
            Crossing(room, "A", s => s.Execute(Commands.Retext(Cell("r1", "c2"), "")), s => s.Execute(Commands.Retext(Cell("r1", "c2"), "aZb")));
            Assert.All(room.At("B").Doc.Open(Cell("r1", "c2")).Items.FindAll(i => i.Kind == ItemKind.Char), i => Assert.True(Specs.IsStruck(i.Props)));
            Agree(room, "_ aZb / _ _");
            room.At("A").Execute(Commands.Split(Table, "r1", "c1"));
            room.At("A").Execute(Commands.Merge(Table, "r1", "c1", false));
            Assert.Equal(Commands.MergeText, room.At("A").Status);

            room.At("B").Execute(Commands.Retext(Cell("r1", "c2"), ""));
            room.At("A").Execute(Commands.Merge(Table, "r1", "c1", false));
            Agree(room, "_c2 / _ _");
        }

        // A merge and a split are each one Set and one undo step; undo and redo bring the grid back on every seat.
        // Fails if Merge or Split makes more than one op, or the undo of a Set misses the span key.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_merge_and_a_split_are_one_set_each_and_undo_and_redo_on_every_seat()
        {
            var room = new Room("Hello", Seed(2, 2, null, null, null));
            var a = room.At("A");
            a.Execute(Commands.Merge(Table, "r1", "c1", true));
            Assert.EndsWith(" Set b/t 1..2 span:c1=r2/c1", room.Committed[0]);
            Agree(room, "_r2 _ / _");
            a.Undo();
            Agree(room, "_ _ / _ _");
            a.Redo();
            Agree(room, "_r2 _ / _");
            a.Execute(Commands.Split(Table, "r1", "c1"));
            Assert.EndsWith(" Set b/t 1..2 span:c1=null", room.Committed[room.Committed.Count - 1]);
            Agree(room, "_ _ / _ _");
            a.Execute(Commands.Split(Table, "r1", "c1"));
            Assert.Equal(4, room.Committed.Count);
        }

        // Markdown holds no span: a merged table is written plain, its covered cells empty, with the
        // loss line "table span"; an Edit of a cell still applies.
        // Fails if the writer drops the loss line or writes text into a covered cell.
        [Fact]
        [Trait("Priority", "P1")]
        public void Markdown_writes_a_merged_table_plain_with_the_loss_line_table_span()
        {
            var room = new Room("Hello", Seed(2, 2, "r1", "c1", "r2/c2"));
            var a = room.At("A");
            a.Execute(Commands.Retext(Cell("r1", "c1"), "a"));
            var read = a.Read(Markdown.Format);
            Assert.Equal("Hello\n\n| a |  |\n| --- | --- |\n|  |  |", read.Text);
            Assert.Equal(new List<string> { "table span: block 2" }, read.Losses);
            Assert.Null(a.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("| a |", "| ab |") }).Error);
            Agree(room, "abr2c2 / ");
        }

        // A's grid as drawn, row by row: each cell's text (_ for none) with r<n> and c<n> for a
        // span; a covered cell is left out. Both seats hold the authority's document.
        private static void Agree(Room room, string grid)
        {
            Assert.Equal(DocDump.Write(room.At("A").Doc), DocDump.Write(room.At("B").Doc));
            Assert.Null(room.At("A").InFlight);
            Assert.Null(room.At("B").InFlight);
            foreach (var seat in new[] { "A", "B" }) Assert.Equal(grid, Drawn(room.At(seat).Doc));
        }

        private static string Drawn(Doc doc)
        {
            var grid = TableGrid.Of(doc, Table, Specs);
            var rows = new List<string>();
            for (var r = 0; r < grid.Rows.Count; r++)
            {
                var cells = new List<string>();
                for (var c = 0; c < grid.Cols.Count; c++)
                {
                    if (grid.Down(r, c) == 0) continue;
                    var text = grid.Text(r, c);
                    cells.Add((text.Length == 0 ? "_" : text) + (grid.Down(r, c) > 1 ? "r" + grid.Down(r, c) : "") + (grid.Right(r, c) > 1 ? "c" + grid.Right(r, c) : ""));
                }

                rows.Add(string.Join(" ", cells));
            }

            return string.Join(" / ", rows);
        }

        private static string Cell(string row, string col)
        {
            return TableGrid.Cell(Table, row, col);
        }

        // first runs its part and commits; the other seat runs its own before that reaches it.
        private static void Crossing(Room room, string first, System.Action<Session> a, System.Action<Session> b)
        {
            var second = first == "A" ? "B" : "A";
            room.Stall(second);
            (first == "A" ? a : b)(room.At(first));
            (first == "A" ? b : a)(room.At(second));
            room.Unstall(second);
        }

        // "Hello", then table t alone in its paragraph: rows r1, r2 and columns c1, c2, r1 holding a
        // merge from (r1, c1) to corner. The body is break 0, "Hello" 1-5, a break 6 and the table 7.
        private static Room Merged(string corner)
        {
            return new Room("Hello", Seed(2, 2, "r1", "c1", corner));
        }

        // Table t after "Hello": rows r1.., columns c1.., and the row anchor holding span:col = corner.
        private static Op[] Seed(int rows, int cols, string anchor, string col, string corner)
        {
            var parts = new List<Item>();
            for (var r = 1; r <= rows; r++) parts.Add(Item.OfObject("r" + r, "row", "r" + r == anchor ? Props.Empty.With(SpecTable.Span + col, corner) : Props.Empty));
            for (var c = 1; c <= cols; c++) parts.Add(Item.OfObject("c" + c, "col", Props.Empty));
            return new Op[]
            {
                new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty), Item.OfObject("t", "table", Props.Empty) }),
                new InsertOp(Table, 1, parts.ToArray()),
            };
        }
    }
}
