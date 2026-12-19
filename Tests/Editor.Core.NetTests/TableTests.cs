namespace Editor.Core.NetTests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Slice 6 tables. A table is an object alone in its paragraph that owns the flow
    // "b/t", which holds its row and column objects; a cell is a flow of its own. The meet of a
    // delete and typing in a cell needs no Ops rule: the cell path names its row and column as
    // segments, so the owned-flow rule covers it.
    public class TableTests
    {
        private const string Table = "b/t";

        private static readonly SpecTable Specs = SpecTable.Standard();

        // Fact 1-F. Each part ends the same on every seat.
        // Fails if a cell path does not name its row and column as segments (TableGrid.Cell),
        // or if Session.Absorb sends a correction without its object list (part c2).
        [Fact]
        [Trait("Priority", "P0")]
        public void Fact_1F_a_delete_of_a_row_column_or_table_met_by_typing_in_a_cell_leaves_it_struck()
        {
            // a. A deletes row r1, column c1 or the table, while B, unseen, types zz in (r1, c1).
            // In both commit orders it is struck on both seats, zz shows; Accept hides it, Keep makes it plain.
            var cases = new[] { new[] { Table, "1", "r1" }, new[] { Table, "3", "c1" }, new[] { Doc.Body, "7", "t" } };
            foreach (var target in cases)
            {
                foreach (var first in new[] { "A", "B" })
                {
                    foreach (var accept in new[] { true, false })
                    {
                        var room = WithTable();
                        var at = int.Parse(target[1]);
                        Crossing(room, first, s => Delete(s, target[0], at), Type(TableGrid.Cell(Table, "r1", "c1"), "zz"));
                        Assert.Equal("struck", State(room, target[0], target[2]));
                        Assert.Equal("zz", Text(room, TableGrid.Cell(Table, "r1", "c1")));
                        room.AllRead("Hello¶", 3);

                        Select(room.At("A"), target[0], at, at);
                        room.At("A").Execute(accept ? (Command)Commands.Accept : Commands.Keep);
                        Assert.Equal(accept ? "hidden" : "live", State(room, target[0], target[2]));
                        room.AllRead("Hello¶", 4);
                    }
                }
            }

            // b. A undoes its own row insert while B, unseen, types in a cell of that row.
            var undo = WithTable();
            undo.At("A").Execute(AddRow(3));
            var row = undo.At("A").Doc.Open(Table).Items[3].Id;
            undo.AllRead("Hello¶", 2);
            Crossing(undo, "A", s => s.Undo(), Type(TableGrid.Cell(Table, row, "c1"), "n"));
            Assert.Equal("struck", State(undo, Table, row));
            Assert.Equal("n", Text(undo, TableGrid.Cell(Table, row, "c1")));
            undo.AllRead("Hello¶", 4);

            // c. Held, three seats: L holds; A adds a column, then deletes row r1; B, unseen by A,
            // types in (r1, c1); L undoes its own earlier edit while holding, then Reads.
            var held = WithTable();
            var l = held.Join("L");
            held.Selects("L", 6, 6);
            l.Execute(Commands.Type("!"));
            held.AllRead("Hello!¶", 2);
            l.Hold = true;
            held.Stall("B");
            held.At("A").Execute(AddColumn(5));
            Delete(held.At("A"), Table, 1);
            Type(TableGrid.Cell(Table, "r1", "c1"), "zz")(held.At("B"));
            held.Unstall("B");
            l.Undo();
            l.Read(Markdown.Format);
            Assert.Equal("struck", State(held, Table, "r1"));
            Assert.Equal("zz", Text(held, TableGrid.Cell(Table, "r1", "c1")));
            held.AllRead("Hello¶", 6);
            Assert.Equal(DocDump.Write(held.At("A").Doc), DocDump.Write(l.Doc));

            // c2. Keep against Keep on a struck row: r1 is struck; A holds; B Keeps r1, which
            // commits first; A, not having it, Keeps r1 and undoes that (a taken step); C types in
            // (r1, c1), unseen by A's next batch; A Reads. B's Keep meets the undo already sent, so
            // A sends a correction (UndoChain.Take), which lists r1; B's Keep wins on every seat.
            var keep = WithTable();
            var c = keep.Join("C");
            Crossing(keep, "A", s => Delete(s, Table, 1), Type(TableGrid.Cell(Table, "r1", "c1"), "zz"));
            keep.AllRead("Hello¶", 3);
            var a = keep.At("A");
            a.Hold = true;
            keep.Stall("A");
            Select(keep.At("B"), Table, 1, 1);
            keep.At("B").Execute(Commands.Keep);
            Select(a, Table, 1, 1);
            a.Execute(Commands.Keep);
            a.Undo();
            keep.Unstall("A");
            keep.Stall("A");
            Type(TableGrid.Cell(Table, "r1", "c1"), "zzc")(c);
            a.Read(Markdown.Format);
            var correction = Array.Find(keep.Sent("A").Ops, op => op is SetOp && ((SetOp)op).Key.StartsWith("deleted:", StringComparison.Ordinal) && ((SetOp)op).Value == null) as SetOp;
            Assert.NotNull(correction);
            Assert.Equal(new[] { "r1" }, correction.Objects);
            keep.Unstall("A");
            a.Hold = false;
            Assert.Equal("live", State(keep, Table, "r1"));
            Assert.Equal("zzc", Text(keep, TableGrid.Cell(Table, "r1", "c1")));
            Assert.Equal(DocDump.Write(a.Doc), DocDump.Write(c.Doc));
            keep.AllRead("Hello¶", 8);

            // d. Negative: a delete of row A.1 does not own the cells of row A.12.
            var near = new Room("Hello", Seed(new[] { "A.1", "A.12" }, new[] { "c1" }));
            Crossing(near, "A", s => Delete(s, Table, 1), Type(TableGrid.Cell(Table, "A.12", "c1"), "zz"));
            Assert.Equal("hidden", State(near, Table, "A.1"));
            Assert.Equal("live", State(near, Table, "A.12"));
            Assert.Equal("zz", Text(near, TableGrid.Cell(Table, "A.12", "c1")));
            near.AllRead("Hello¶", 3);
        }

        // A table's insert: the table alone in a paragraph of its own, then its rows
        // and columns in the flow it owns, in one edit with the caret after it; no cell is made.
        // Markdown writes it whole as a pipe table of empty cells (step 3), HTML as a table
        // element (PR #229), never half.
        // Fails if Commands.Table changes that shape or opens a cell, or a format writes part of it.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_table_goes_in_alone_with_its_rows_and_columns_and_a_format_writes_all_of_it_or_a_loss_line()
        {
            var room = new Room("Hello");
            var a = room.At("A");
            a.Html = new Html(AngleMarkup.Parse, Specs);
            room.Selects("A", 6, 6);
            a.Execute(Commands.Table(2, 3));

            room.AllRead("Hello¶", 2);
            Assert.EndsWith("Insert b@6 \"¶{table A.1}\"; Insert b/A.1@1 \"{row A.2}{row A.3}{col A.4}{col A.5}{col A.6}\"", room.Committed[0]);
            Assert.Equal("8..8", a.Selection.From + ".." + a.Selection.To);
            Assert.Equal(new[] { "b", "b/A.1" }, a.Doc.Flows.ConvertAll(f => f.Path).ToArray());
            var grid = TableGrid.Of(a.Doc, "b/A.1", Specs);
            Assert.Equal("2x3 ''", grid.Rows.Count + "x" + grid.Cols.Count + " '" + grid.Text(1, 2) + "'");

            var markdown = a.Read(Markdown.Format);
            Assert.Equal("Hello\n\n|  |  |  |\n| --- | --- | --- |\n|  |  |  |", markdown.Text);
            Assert.Empty(markdown.Losses);
            Assert.DoesNotContain(ParaText.Island, markdown.Text);
            Assert.Equal("<p>Hello</p>\n<table>\n<tr><td></td><td></td><td></td></tr>\n<tr><td></td><td></td><td></td></tr>\n</table>", a.Read(Html.Format).Text);
            Assert.Empty(a.Read(Html.Format).Losses);
        }

        // The row and column commands: each is one edit and one
        // undo step. A row or column goes in beside its anchor; a delete hides that one object, and
        // one already hidden changes nothing; the only row or column that shows takes the whole
        // table, and Undo brings it back with its cell text.
        // Fails if a command makes another op or puts the object elsewhere, or if the last delete
        // hides the row or column rather than the table.
        [Fact]
        [Trait("Priority", "P1")]
        public void Row_and_column_commands_are_one_edit_each_and_the_last_row_or_column_takes_the_table()
        {
            var room = WithTable();
            var a = room.At("A");
            room.Selects("A", 8, 8);
            var depth = a.UndoDepth;
            var steps = new[]
            {
                (Commands.AddRow(Table, "r1", true), @"Insert b/t@2 ""\{row A\.\d+\}"""),
                (Commands.AddRow(Table, "r1", false), @"Insert b/t@1 ""\{row A\.\d+\}"""),
                (Commands.AddColumn(Table, "c1", true), @"Insert b/t@6 ""\{col A\.\d+\}"""),
                (Commands.AddColumn(Table, "c1", false), @"Insert b/t@5 ""\{col A\.\d+\}"""),
                (Commands.DeleteRow(Table, "r2"), @"Set b/t 4\.\.5 deleted:A\.\d+=1"),
                (Commands.DeleteColumn(Table, "c2"), @"Set b/t 8\.\.9 deleted:A\.\d+=1"),
            };
            foreach (var (command, op) in steps)
            {
                a.Execute(command);
                Assert.Matches(" " + op + "$", room.Committed[room.Committed.Count - 1]);
            }

            a.Execute(Commands.DeleteRow(Table, "r2"));
            Assert.Equal(depth + 6, a.UndoDepth);
            Assert.Equal("8..8", a.Selection.From + ".." + a.Selection.To);
            var grid = TableGrid.Of(a.Doc, Table, Specs);
            Assert.Equal("3x3 r1 c1", grid.Rows.Count + "x" + grid.Cols.Count + " " + grid.Rows[1] + " " + grid.Cols[1]);
            room.AllRead("Hello¶", 7);

            foreach (var row in new[] { true, false })
            {
                var last = WithTable();
                var seat = last.At("A");
                Type(TableGrid.Cell(Table, "r2", "c2"), "zz")(seat);
                seat.Execute(row ? Commands.DeleteRow(Table, "r1") : Commands.DeleteColumn(Table, "c1"));
                seat.Execute(row ? Commands.DeleteRow(Table, "r2") : Commands.DeleteColumn(Table, "c2"));
                Assert.Matches(@" Set b 7\.\.8 deleted:A\.\d+=1$", last.Committed[last.Committed.Count - 1]);
                Assert.Equal("hidden live", State(last, Doc.Body, "t") == "hidden" ? "hidden " + State(last, Table, row ? "r2" : "c2") : "shown");
                seat.Undo();
                Assert.Equal("live zz", State(last, Doc.Body, "t") + " " + Text(last, TableGrid.Cell(Table, "r2", "c2")));
                last.AllRead("Hello¶", 5);
            }
        }

        // Lead ruling on the step-1 run: text typed right after a table or an image alone in
        // its paragraph takes a paragraph of its own, so the island stays alone and Markdown and
        // HTML keep reading it whole (a left-out object would make it a loss line). The break and the text are
        // one edit, and the letters after it go on with that undo step.
        // Fails if Type puts the text in the island's paragraph, or the break is a step of its own.
        [Fact]
        [Trait("Priority", "P0")]
        public void Text_typed_right_after_a_table_or_an_image_alone_in_its_paragraph_gets_a_paragraph_of_its_own()
        {
            var image = new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty), Item.OfObject("i", "image", Props.Empty.With("src", "images/a.png")) });
            foreach (var room in new[] { WithTable(), new Room("Hello", image) })
            {
                var a = room.At("A");
                room.Selects("A", 8, 8);
                var depth = a.UndoDepth;
                a.Execute(Commands.Type("x"), Origins.Typed);
                a.Execute(Commands.Type("y"), Origins.Typed);
                room.AllRead("Hello¶¶xy", 3);
                Assert.Equal(depth + 1, a.UndoDepth);

                a.Undo();
                room.AllRead("Hello¶", 4);
            }
        }

        // Lead ruling (step-1 re-test): text typed right before such an island, at its paragraph's
        // start, takes a paragraph of its own above it, so the island stays alone and keeps its own
        // break and shape. One Insert at that break; the letters after it go on with its undo step.
        // Fails if Type puts the text in the island's paragraph, or the break is a step of its own.
        [Fact]
        [Trait("Priority", "P0")]
        public void Text_typed_right_before_a_table_or_an_image_alone_in_its_paragraph_gets_a_paragraph_of_its_own()
        {
            var image = new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty), Item.OfObject("i", "image", Props.Empty.With("src", "images/a.png")) });
            foreach (var room in new[] { WithTable(), new Room("Hello", image) })
            {
                var a = room.At("A");
                room.Selects("A", 7, 7);
                var depth = a.UndoDepth;
                a.Execute(Commands.Type("x"), Origins.Typed);
                a.Execute(Commands.Type("y"), Origins.Typed);
                room.AllRead("Hello¶xy¶", 3);
                Assert.Contains("Insert b@6 \"¶x\"", room.Committed[0]);
                Assert.Equal(depth + 1, a.UndoDepth);

                a.Undo();
                room.AllRead("Hello¶", 4);
            }
        }

        // Text from outside goes in with each U+FFFC as U+FFFD, so Markdown
        // reads back what it wrote and a later Edit applies: a cell or an equation source typed in
        // its editor box (Commands.Retext), and text the browser types in the body (Commands.Type).
        // Fails if Retext or Type stores a literal U+FFFC: every later Markdown Edit then throws.
        [Fact]
        [Trait("Priority", "P0")]
        public void D6_3_text_typed_with_an_object_replacement_character_keeps_every_later_Edit_working()
        {
            var math = new InsertOp(Doc.Body, 6, new[] { Item.OfObject("m", "math", Props.Empty) });
            var rooms = new[] { WithTable(), new Room("Hello", math), new Room("Hello") };
            var paths = new[] { TableGrid.Cell(Table, "r1", "c1"), "b/m", null };
            for (var k = 0; k < rooms.Length; k++)
            {
                var a = rooms[k].At("A");
                if (paths[k] == null) rooms[k].Selects("A", 6, 6);
                a.Execute(paths[k] == null ? Commands.Type("x\uFFFCy") : Commands.Retext(paths[k], "x\uFFFCy"), Origins.Typed);
                Assert.Contains("x\uFFFDy", a.Read(Markdown.Format).Text);
                Assert.Null(a.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("Hello", "Hello!") }).Error);
            }
        }

        // The image alt: an alt typed in the prop box or pasted with a web image
        // goes in cleaned, its no-break space and tab as spaces and its U+FFFC as U+FFFD,
        // as Markdown reads it back, so a later Edit applies.
        // Fails if Commands.Prop or Html.Read stores the alt as given: every later Markdown Edit throws.
        [Fact]
        [Trait("Priority", "P0")]
        public void D6_3_an_image_alt_from_the_prop_box_or_a_paste_goes_in_cleaned_and_keeps_every_later_Edit_working()
        {
            var boxed = new Room("Hello", new InsertOp(Doc.Body, 6, new[] { Item.OfObject("i", "image", Props.Empty.With("src", "images/a.png")) }));
            boxed.At("A").Execute(Commands.Prop(Doc.Body, "i", "alt", "a\u00A0b\tc\uFFFCd"));
            var pasted = new Room("Hello");
            pasted.At("A").Html = new Html(AngleMarkup.Parse, Specs);
            pasted.Selects("A", 6, 6);
            pasted.At("A").Paste("<img src=\"images/a.png\" alt=\"a&nbsp;b&#9;c&#xFFFC;d\">", "");
            foreach (var room in new[] { boxed, pasted })
            {
                var a = room.At("A");
                Assert.Contains("![a b c\uFFFDd](images/a.png)", a.Read(Markdown.Format).Text);
                Assert.Null(a.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("Hello", "Hello!") }).Error);
            }
        }

        // Step 3 (rows 3-1 to 3-4): Markdown writes the table as a pipe table, and an Edit of it
        // retypes only the cells it changed, one op each, in the cell's own flow; a cell nobody
        // typed in gets one Insert that makes it. The table's block is the one that changed.
        // A new row, a new column or a new table is refused table_shape before any op; one more
        // cell on one row is a loss, refused not_kept. UndoEdit takes the last cell back.
        // Fails if Replay retypes the table's own flow or the paragraph, if KeepsTables lets a new
        // shape through, or if BlocksUnder misses a change inside a cell (Touched.Within).
        [Fact]
        [Trait("Priority", "P0")]
        public void An_Edit_of_a_pipe_table_retypes_only_the_cells_it_changed_and_refuses_a_new_shape()
        {
            var room = WithTable();
            var a = room.At("A");
            Type(TableGrid.Cell(Table, "r1", "c1"), "a")(a);
            Type(TableGrid.Cell(Table, "r2", "c1"), "c")(a);
            Assert.Equal("Hello\n\n| a |  |\n| --- | --- |\n| c |  |", a.Read(Markdown.Format).Text);

            var n = room.Committed.Count;
            var edit = a.Edit(Markdown.Format, Pair("| c |", "| cc |"));
            Assert.Null(edit.Error);
            Assert.Equal(new List<int> { 2 }, edit.Changed);
            Assert.Equal(n + 1, room.Committed.Count);
            Assert.EndsWith(" Insert b/t/r2/c1@2 \"c\"", room.Committed[n]);

            Assert.Equal("-", Text(room, TableGrid.Cell(Table, "r1", "c2")));
            a.Edit(Markdown.Format, Pair("| a |  |", "| a | z |"));
            Assert.EndsWith(" Insert b/t/r1/c2@1 \"z\"", room.Committed[n + 1]);
            room.AllRead("Hello¶", 5);
            Assert.Equal("z", Text(room, TableGrid.Cell(Table, "r1", "c2")));

            var dump = DocDump.Write(a.Doc);
            var shapes = new[] { Pair("| cc |  |", "| cc |  |\n| e | f |"), Pair("| a | z |\n| --- | --- |\n| cc |  |", "| a | z | x |\n| --- | --- | --- |\n| cc |  | y |"), Pair("Hello", "Hello\n\n| x |\n| --- |") };
            foreach (var pairs in shapes)
            {
                var refused = a.Edit(Markdown.Format, pairs);
                Assert.Equal(EditResult.TableShape, refused.Error);
                Assert.Equal("add or delete rows and columns on screen", refused.Reason);
            }

            var cells = a.Edit(Markdown.Format, Pair("| cc |  |", "| cc |  | e |"));
            Assert.Equal(EditResult.NotKept, cells.Error);
            Assert.Equal(new List<string> { Markdown.TableCells }, cells.Lost);
            Assert.Equal(dump, DocDump.Write(a.Doc));
            Assert.Equal(n + 2, room.Committed.Count);

            a.UndoEdit();
            room.AllRead("Hello¶", 6);
            Assert.Equal("", Text(room, TableGrid.Cell(Table, "r1", "c2")));
            Assert.Equal("cc", Text(room, TableGrid.Cell(Table, "r2", "c1")));
        }

        // Step 3: a struck row is written as a normal row; a table
        // with text beside it in its paragraph, or with no row that shows, is left out whole
        // with the loss line "table: block N", never written in part.
        // Fails if TableGrid.Source drops a struck row or writes a grid with no row, or if Form
        // writes a table that is not alone in its paragraph.
        // PR #249 review round 3 (InputRouter.cs:354): ArrowDown over a table puts the caret at the next paragraph's
        // start, where a Backspace hid the break and joined that text into the table's paragraph; the Markdown writer
        // then left the table out. A key on the break beside a table now picks the table, as one beside a locked block
        // does, and so does a caret just beside it in its own paragraph; the next press deletes it. A break whose
        // paragraph shows nothing still goes: it joins no text.
        // Fails if any of those keys joins text into the table's paragraph or deletes the table at once.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_key_on_the_break_beside_a_table_picks_the_table_and_never_joins_text_into_its_paragraph()
        {
            const string Written = "Hello\n\n|  |  |\n| --- | --- |\n|  |  |";
            Session Below(string text)
            {
                // Break 0, "Hello" 1-5, the table's break 6, the table 7, the next break 8, the text from 9.
                var a = WithTable().At("A");
                Select(a, Doc.Body, 8, 8);
                a.Execute(Commands.Type(text));
                return a;
            }

            void Picks(int at, Command key, string label)
            {
                var a = Below("World");
                Select(a, Doc.Body, at, at);
                a.Execute(key);
                Assert.True(a.Selection.From == 7 && a.Selection.To == 8, label + " picks the table: " + a.Selection.From + ".." + a.Selection.To);
                var read = a.Read(Markdown.Format);
                Assert.Equal(Written + "\n\nWorld", read.Text);
                Assert.Empty(read.Losses);
            }

            Picks(9, Commands.Backspace, "Backspace at World's start");
            Picks(8, Commands.Delete, "Delete at the end of the table's paragraph");
            Picks(8, Commands.Backspace, "Backspace right after the table");
            Picks(7, Commands.Backspace, "Backspace right before the table");

            // The next press deletes the picked table; World keeps its own paragraph.
            var picked = Below("World");
            Select(picked, Doc.Body, 9, 9);
            picked.Execute(Commands.Backspace);
            picked.Execute(Commands.Backspace);
            Assert.DoesNotContain("|", picked.Read(Markdown.Format).Text);
            Assert.EndsWith("\n\nWorld", picked.Read(Markdown.Format).Text);

            // An empty line under the table goes with one Backspace, and the table stays.
            var empty = Below("x");
            Select(empty, Doc.Body, 10, 10);
            empty.Execute(Commands.Backspace);
            empty.Execute(Commands.Backspace);
            Assert.Equal("8..8", empty.Selection.From + ".." + empty.Selection.To);
            Assert.True(Specs.IsHidden(empty.Doc.Open(Doc.Body).Items[8].Props), "the empty line's break is hidden");
            Assert.Equal(Written, empty.Read(Markdown.Format).Text);

            // Round 4 (thread at Commands.cs:829): a table that is the flow's first block (index 1), and one after an
            // empty first line. Backspace at the text after it picks it too.
            Session Leading(int lead)
            {
                var parts = new List<Item>();
                foreach (var row in new[] { "r1", "r2" }) parts.Add(Item.OfObject(row, "row", Props.Empty));
                foreach (var col in new[] { "c1", "c2" }) parts.Add(Item.OfObject(col, "col", Props.Empty));
                var first = new List<Item>();
                if (lead == 1) first.Add(Item.OfBreak(Props.Empty));
                first.Add(Item.OfObject("t", "table", Props.Empty));
                return new Room("", new InsertOp(Doc.Body, 1, first.ToArray()), new InsertOp(Table, 1, parts.ToArray())).At("A");
            }

            foreach (var lead in new[] { 0, 1 })
            {
                var a = Leading(lead);
                var table = 1 + lead;
                Select(a, Doc.Body, table + 1, table + 1);
                a.Execute(Commands.Type("World"));
                Select(a, Doc.Body, table + 2, table + 2);
                a.Execute(Commands.Backspace);
                var label = lead == 0 ? "first block" : "after an empty line";
                Assert.True(a.Selection.From == table && a.Selection.To == table + 1, label + ": picks the table: " + a.Selection.From + ".." + a.Selection.To);
                var read = a.Read(Markdown.Format);
                Assert.Contains("| --- | --- |", read.Text);
                Assert.EndsWith("|  |  |\n\nWorld", read.Text);
                Assert.Empty(read.Losses);
            }

            // Round 5: after an empty first line, Delete on that line and Backspace right before the table pick it too
            // (break 1 is beside it); the empty line stays, and so does the table.
            foreach (var key in new[] { "Delete", "Backspace" })
            {
                var a = Leading(1);
                Select(a, Doc.Body, key == "Delete" ? 1 : 2, key == "Delete" ? 1 : 2);
                a.Execute(key == "Delete" ? (Command)Commands.Delete : Commands.Backspace);
                Assert.True(a.Selection.From == 2 && a.Selection.To == 3, key + " after an empty first line picks the table: " + a.Selection.From + ".." + a.Selection.To);
                Assert.False(Specs.IsHidden(a.Doc.Open(Doc.Body).Items[1].Props), key + " keeps the table's break");
                Assert.Empty(a.Read(Markdown.Format).Losses);
            }
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void A_table_is_a_pipe_table_only_when_it_is_whole_and_alone_and_a_struck_row_writes_plainly()
        {
            var struck = WithTable();
            Crossing(struck, "A", s => Delete(s, Table, 1), Type(TableGrid.Cell(Table, "r1", "c1"), "zz"));
            Assert.Equal("struck", State(struck, Table, "r1"));
            var read = struck.At("A").Read(Markdown.Format);
            Assert.Equal("Hello\n\n| zz |  |\n| --- | --- |\n|  |  |", read.Text);
            Assert.Empty(read.Losses);

            var beside = WithTable();
            beside.At("A").ReadBack(Doc.Body, 6, ParaText.Island + "x", 2);
            read = beside.At("A").Read(Markdown.Format);
            Assert.Equal("Hello\n\nx", read.Text);
            Assert.Equal(new List<string> { "table: block 2" }, read.Losses);

            read = new Room("Hello", Seed(new string[0], new[] { "c1" })).At("A").Read(Markdown.Format);
            Assert.Equal("Hello\n\n" + Markdown.EmptyBlock, read.Text);
            Assert.Equal(new List<string> { "table: block 2" }, read.Losses);
        }

        // Column and row sizes: a size is a prop of its column or row object, and
        // Markdown keeps a table's sizes in a comment line right above it, which a viewer hides.
        // Fails if the writer leaves the comment out or puts it elsewhere, if an Edit of the comment
        // does not reach the column objects, or if a file's comment does not size a new table.
        [Fact]
        [Trait("Priority", "P1")]
        public void Sizes_ride_in_a_comment_above_the_table_and_an_edit_of_it_resizes_the_columns()
        {
            var room = WithTable();
            var a = room.At("A");
            a.Execute(Commands.Prop(Table, "c1", TableGrid.SizeKey, "2*"));
            a.Execute(Commands.Prop(Table, "r2", TableGrid.SizeKey, "40px"));
            Assert.Equal("Hello\n\n<!-- table cols: 2* auto; rows: auto 40px -->\n|  |  |\n| --- | --- |\n|  |  |", a.Read(Markdown.Format).Text);

            Assert.Null(a.Edit(Markdown.Format, Pair("cols: 2* auto", "cols: 120px *")).Error);
            room.AllRead("Hello¶", 4);
            var grid = TableGrid.Of(room.At("B").Doc, Table, Specs);
            Assert.Equal("120px 1* | null 40px", string.Join(" ", grid.ColSizes) + " | " + string.Join(" ", grid.RowSizes.ConvertAll(s => s ?? "null")));

            var file = new Session("F", "file", new Doc(), 0, Specs);
            var text = "<!-- table cols: auto 3*; height: 300px -->\n| a | b |\n| --- | --- |\n| c | d |";
            Assert.Null(file.Edit(Markdown.File, Pair("", text)).Error);
            Assert.Equal(text, file.Read(Markdown.Format).Text);
            var body = file.Doc.Open(Doc.Body).Items;
            var table = body.Find(item => item.Type == TableGrid.Type);
            Assert.Equal("300px", table.Props.Get(TableGrid.HeightKey));
            Assert.Null(table.Props.Get("cols"));
            Assert.Equal(new List<string> { null, "3*" }, TableGrid.Of(file.Doc, Doc.Body + "/" + table.Id, Specs).ColSizes);
        }

        // Table styles (Word's Table Design): the style and the four options are props on the table
        // object, each a Set, one undo step. Markdown keeps them in the comment line above the table
        // only when they differ from the default (Header, header row and banded rows), and an Edit
        // of that line restyles the table on every seat. A file's line styles a new table.
        // Fails if the default writes a comment, the writer drops the style or an option, undo takes
        // more than the one Set, or an Edit of the line does not reach the table's props.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_table_style_and_its_options_ride_in_the_comment_line_and_an_edit_of_it_restyles_the_table()
        {
            var room = WithTable();
            var a = room.At("A");
            Assert.Equal("Hello\n\n|  |  |\n| --- | --- |\n|  |  |", a.Read(Markdown.Format).Text);

            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Key, TableStyle.StyleValue(TableStyle.Grid)));
            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Options[TableStyle.FirstCol], TableStyle.OptionValue(TableStyle.FirstCol, true)));
            Assert.Equal("Hello\n\n<!-- table style: grid header-row first-col banded-rows -->\n|  |  |\n| --- | --- |\n|  |  |", a.Read(Markdown.Format).Text);
            a.Undo();
            Assert.Equal("Hello\n\n<!-- table style: grid header-row banded-rows -->\n|  |  |\n| --- | --- |\n|  |  |", a.Read(Markdown.Format).Text);

            Assert.Null(a.Edit(Markdown.Format, Pair("style: grid header-row banded-rows", "style: banded total-row")).Error);
            room.AllRead("Hello¶", 5);
            var table = room.At("B").Doc.Open(Doc.Body).Items.Find(item => item.Type == TableGrid.Type).Props;
            Assert.Equal("banded", TableStyle.StyleOf(table));
            Assert.Equal("False False False True", string.Join(" ", new[] { 0, 1, 2, 3 }.Select(o => TableStyle.On(table, o).ToString())));

            Assert.Null(a.Edit(Markdown.Format, Pair("<!-- table style: banded total-row -->\n", "")).Error);
            Assert.Equal("Hello\n\n|  |  |\n| --- | --- |\n|  |  |", room.At("B").Read(Markdown.Format).Text);

            var file = new Session("F", "file", new Doc(), 0, Specs);
            var text = "<!-- table cols: auto 3*; style: plain none -->\n| a | b |\n| --- | --- |\n| c | d |";
            Assert.Null(file.Edit(Markdown.File, Pair("", text)).Error);
            Assert.Equal(text, file.Read(Markdown.Format).Text);
            Assert.Equal("plain", TableStyle.StyleOf(file.Doc.Open(Doc.Body).Items.Find(item => item.Type == TableGrid.Type).Props));
        }

        // Each cell's look (TableStyle.Cell), drawn by the view and put on a copy's cells: the header
        // row and the total row are bold, bands fill every other body row from the first, the first
        // column is bold, and every cell names its weight, so a nested table never takes a bold
        // header's. A copy for Word has solid colours and Word's Table Grid class, and a paste of it
        // keeps the style. Fails if a region goes to the wrong row, a weight is left out, a copy has a
        // see-through colour Word cannot read, or a paste drops the style.
        [Fact]
        [Trait("Priority", "P1")]
        public void Each_cell_takes_its_region_s_look_and_a_copy_keeps_the_style_through_a_paste()
        {
            var table = TableStyle.Read(Props.Empty, "header header-row first-col banded-rows total-row");
            Func<int, int, string> look = (r, c) => TableStyle.Cell(table, r, c, 5, false);
            Assert.Contains("font-weight: 700", look(0, 1));
            Assert.Contains("background: rgba(68, 114, 196, 0.30)", look(0, 1));
            Assert.Contains("background: rgba(68, 114, 196, 0.10)", look(1, 1));
            Assert.DoesNotContain("background", look(2, 1));
            Assert.Contains("font-weight: 400", look(2, 1));
            Assert.Contains("font-weight: 700", look(2, 0));
            Assert.Contains("border-top: 2px solid", look(4, 1));
            Assert.DoesNotContain("background", look(4, 1));
            Assert.DoesNotContain("rgba", TableStyle.Cell(table, 0, 0, 5, true));
            Assert.Contains("background: #c7d5ed", TableStyle.Cell(table, 0, 0, 5, true));

            var room = WithTable();
            var a = room.At("A");
            a.Html = new Html(AngleMarkup.Parse, Specs);
            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Key, TableStyle.Grid));
            room.Selects("A", 7, 8);
            var copied = a.Copy();
            Assert.StartsWith("<table class=\"MsoTableGrid\" data-table-style=\"grid header-row banded-rows\">\n<tr><td style=\"border: 1px solid #", copied.Text);

            var pasted = new Room("xy");
            var b = pasted.At("A");
            b.Html = new Html(AngleMarkup.Parse, Specs);
            pasted.Selects("A", 3, 3);
            b.Paste(copied.Text, copied.Content.Substring(1));
            Assert.Equal("xy\n\n<!-- table style: grid header-row banded-rows -->\n|  |  |\n| --- | --- |\n|  |  |", b.Read(Markdown.Format).Text);

            var word = new Html(AngleMarkup.Parse, Specs).Read("<table class=\"MsoTableGrid\"><tr><td>a</td></tr></table>");
            Assert.Equal("grid", TableStyle.StyleOf(word.Items.Find(item => item.Type == TableGrid.Type).Props));
        }

        // PR #284 review (thread at TableTests.cs:574): a copy carries a style and options no class names (Banded, header row
        // off, first column and total row on) in data-table-style and each cell's look inline, and a paste reads them back
        // from data-table-style alone. Fails if the paste ignores data-table-style (it would read the default look), the
        // copy writes a wrong look on a body or total cell, or Word's class beats an explicit style.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_copy_and_paste_keep_a_tables_own_style_and_options()
        {
            var room = WithTable();
            var a = room.At("A");
            a.Html = new Html(AngleMarkup.Parse, Specs);
            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Key, TableStyle.Banded));
            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Options[TableStyle.HeaderRow], TableStyle.OptionValue(TableStyle.HeaderRow, false)));
            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Options[TableStyle.FirstCol], TableStyle.OptionValue(TableStyle.FirstCol, true)));
            a.Execute(Commands.Prop(Doc.Body, "t", TableStyle.Options[TableStyle.TotalRow], TableStyle.OptionValue(TableStyle.TotalRow, true)));
            room.Selects("A", 7, 8);
            var copied = a.Copy().Text;
            Assert.StartsWith("<table data-table-style=\"banded first-col banded-rows total-row\">\n<tr>"
                + "<td style=\"border: 0; background: #dde6f4; font-weight: 700;\"></td>"
                + "<td style=\"border: 0; background: #dde6f4; font-weight: 400;\"></td></tr>\n<tr>"
                + "<td style=\"border: 0; border-top: 2px solid #4472c4; font-weight: 700;\"></td>"
                + "<td style=\"border: 0; border-top: 2px solid #4472c4; font-weight: 700;\"></td></tr>", copied);

            var pasted = new Room("xy");
            var b = pasted.At("A");
            b.Html = new Html(AngleMarkup.Parse, Specs);
            pasted.Selects("A", 3, 3);
            b.Paste(copied, "");
            Assert.StartsWith("xy\n\n<!-- table style: banded first-col banded-rows total-row -->\n|", b.Read(Markdown.Format).Text);

            var both = new Html(AngleMarkup.Parse, Specs).Read("<table class=\"MsoTableGrid\" data-table-style=\"plain none\"><tr><td>a</td></tr></table>");
            Assert.Equal("plain none", TableStyle.Text(both.Items.Find(item => item.Type == TableGrid.Type).Props));
        }

        // PR #284 review (thread at Html.cs:936): Word's Table Grid is the class token MsoTableGrid, split on any HTML
        // whitespace (space, tab, line feed, form feed, carriage return), and only that exact token. Fails if a tab or a
        // line break before it reads as the default look, or a longer class that holds it reads as Grid.
        [Theory]
        [Trait("Priority", "P2")]
        [InlineData("MsoTableGrid", "grid")]
        [InlineData("x\tMsoTableGrid", "grid")]
        [InlineData("x\nMsoTableGrid\r", "grid")]
        [InlineData("\fMsoTableGrid", "grid")]
        [InlineData("MsoTableGridLight", "header")]
        [InlineData("xMsoTableGrid", "header")]
        public void Words_table_grid_class_is_read_as_one_whitespace_separated_token(string classes, string style)
        {
            var read = new Html(AngleMarkup.Parse, Specs).Read("<table class=\"" + classes + "\"><tr><td>a</td></tr></table>");
            Assert.Equal(style, TableStyle.StyleOf(read.Items.Find(item => item.Type == TableGrid.Type).Props));
        }

        // Shift+Enter's line break (U+2028) in a cell: Markdown writes it as <br> and reads it back.
        // Fails if Pipe or Cells drops it.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_line_break_in_a_cell_is_a_br_in_Markdown()
        {
            var room = WithTable();
            var a = room.At("A");
            Type(TableGrid.Cell(Table, "r1", "c1"), "a" + ParaText.Line + "b")(a);
            Assert.Equal("Hello\n\n| a<br>b |  |\n| --- | --- |\n|  |  |", a.Read(Markdown.Format).Text);
            Assert.Null(a.Edit(Markdown.Format, Pair("| a<br>b |", "| a<br>c |")).Error);
            Assert.Equal("a" + ParaText.Line + "c", Text(room, TableGrid.Cell(Table, "r1", "c1")));
        }

        // Word-style cells (PR #229): a cell's looks reach Markdown and come back from it. Bold
        // typed in a cell is inline Markdown in its pipe cell; an Edit there bolds the rest; a cell
        // of two paragraphs turns the table into an HTML table whose cells hold Markdown blocks, and
        // an Edit inside it retypes only that cell. Both seats end with the same document.
        // Fails if a pipe cell drops its marks, an Edit of a cell retypes its text instead of
        // setting the look, or a cell of several paragraphs is flattened into one.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_cell_s_bold_and_paragraphs_reach_Markdown_and_an_Edit_of_a_cell_changes_its_looks()
        {
            var room = WithTable();
            var a = room.At("A");
            var cell = TableGrid.Cell(Table, "r1", "c1");
            Type(cell, "ab")(a);
            Select(a, cell, 1, 2);
            a.Execute(Commands.Toggle(SpecTable.Bold));
            Assert.Equal("Hello\n\n| **a**b |  |\n| --- | --- |\n|  |  |", a.Read(Markdown.Format).Text);

            Assert.Null(a.Edit(Markdown.Format, Pair("| **a**b |", "| **ab** |")).Error);
            Assert.Equal("ab", Text(room, cell));
            Assert.All(a.Doc.Open(cell).Items.FindAll(i => i.Kind == ItemKind.Char && !Specs.IsHidden(i.Props)), i => Assert.Equal(SpecTable.On, i.Props.Get(SpecTable.Bold)));

            var other = TableGrid.Cell(Table, "r2", "c2");
            Type(other, "one")(a);
            Select(a, other, 4, 4);
            a.Execute(Commands.Enter);
            a.Execute(Commands.Type("two"));
            var html = "Hello\n\n<table>\n<tr>\n<td>\n\n**ab**\n\n</td>\n<td></td>\n</tr>\n<tr>\n<td></td>\n<td>\n\none\n\ntwo\n\n</td>\n</tr>\n</table>";
            Assert.Equal(html, a.Read(Markdown.Format).Text);

            Assert.Null(a.Edit(Markdown.Format, Pair("\n\ntwo\n\n", "\n\n## two\n\n")).Error);
            var flow = a.Doc.Open(other);
            var starts = ParaText.Starts(flow, Specs);
            Assert.Equal("2", flow.Items[starts[1]].Props.Get(SpecTable.Heading));
            Assert.Equal("one" + ParaText.Line + "two", TableGrid.Content(a.Doc, other, Specs));
            Assert.Equal(html.Replace("\n\ntwo\n\n", "\n\n## two\n\n"), a.Read(Markdown.Format).Text);
            room.AllRead("Hello¶", 8);
        }

        // Word-style cells (PR #229): a copy of a table carries its cells' looks and paragraphs as a
        // table element (for Word), and a paste of it beside text makes the same table in a
        // paragraph of its own, on every seat.
        // Fails if the copy flattens a cell or drops its bold, or the paste loses either, or puts
        // the table in the caret's paragraph.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_copied_table_keeps_its_cells_looks_and_paragraphs_through_a_paste()
        {
            var room = WithTable();
            var a = room.At("A");
            a.Html = new Html(AngleMarkup.Parse, Specs);
            var cell = TableGrid.Cell(Table, "r1", "c1");
            Type(cell, "ab")(a);
            Select(a, cell, 1, 2);
            a.Execute(Commands.Toggle(SpecTable.Bold));
            var other = TableGrid.Cell(Table, "r2", "c2");
            Type(other, "one")(a);
            Select(a, other, 4, 4);
            a.Execute(Commands.Enter);
            a.Execute(Commands.Type("two"));

            room.Selects("A", 7, 8);
            var copied = a.Copy();
            Assert.Equal("<table>\n<tr><td><p><b>a</b>b</p></td><td></td></tr>\n<tr><td></td><td><p>one</p><p>two</p></td></tr>\n</table>", Unstyled(copied.Text));

            var pasted = new Room("xy");
            var b = pasted.At("A");
            b.Html = new Html(AngleMarkup.Parse, Specs);
            pasted.Selects("A", 3, 3);
            b.Paste(copied.Text, copied.Content.Substring(1));
            Assert.Equal("", b.Status);
            var table = "<table>\n<tr>\n<td>\n\n**a**b\n\n</td>\n<td></td>\n</tr>\n<tr>\n<td></td>\n<td>\n\none\n\ntwo\n\n</td>\n</tr>\n</table>";
            Assert.Equal("xy\n\n" + table, b.Read(Markdown.Format).Text);
            Assert.Equal("xy\n\n" + table, pasted.At("B").Read(Markdown.Format).Text);
        }

        // A cell holds what the body holds (m1-arch B; it held text only before): a table and an
        // equation asked for in one are made there, both seats see them, the Markdown is a <table>
        // whose cell holds the nested table (a pipe table, as the body writes one of plain cells) and
        // the equation, and reading that text gives the same text back. Fails if a command refuses or
        // throws in a cell, or if a cell's code drops an object.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_table_and_an_equation_asked_for_in_a_cell_are_made_there_and_read_back_as_written()
        {
            var room = WithTable();
            var a = room.At("A");
            var cell = TableGrid.Cell(Table, "r1", "c1");
            Type(cell, "ab")(a);
            Select(a, cell, 3, 3);
            a.Execute(Commands.Object(Markdown.Equation, "x^2"));
            Select(a, cell, 1, 1);
            a.Execute(Commands.Table(1, 2));
            Assert.Equal("", a.Status);
            var nested = a.Doc.Open(cell).Items.Find(item => item.Type == TableGrid.Type);
            Type(TableGrid.Cell(cell + "/" + nested.Id, TableGrid.Of(a.Doc, cell + "/" + nested.Id, Specs).Rows[0], TableGrid.Of(a.Doc, cell + "/" + nested.Id, Specs).Cols[1]), "x")(a);

            var text = a.Read(Markdown.Format).Text;
            Assert.Equal("Hello\n\n<table>\n<tr>\n<td>\n\n|  | x |\n| --- | --- |\n\nab$x^2$\n\n</td>\n<td></td>\n</tr>\n<tr>\n<td></td>\n<td></td>\n</tr>\n</table>", text);
            Assert.Equal(text, room.At("B").Read(Markdown.Format).Text);
            var again = new Session("C", "user-C", new Doc(), 0, Specs);
            Assert.Null(again.Edit(Markdown.File, Pair("", text)).Error);
            Assert.Equal(text, again.Read(Markdown.Format).Text);
        }

        // An LLM Edit reaches into cells at any depth, and keeps every grid (critic F1, F2): the text
        // of a cell that holds an image is edited, a row added to a nested table or a table added in a
        // cell is refused with TableShape, and text joined to a nested table is refused (Alone, in a
        // format that can move a cell's break). An outer cell's </td> is found by depth. Fails if a cell
        // with an object refuses every Edit (the old HoldsObject rule), if a nested grid changes shape,
        // if Crowded looks at the body only, or if HtmlRows ends the outer cell at a nested </td>.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_Edit_changes_text_beside_an_object_in_a_cell_and_keeps_nested_tables_whole()
        {
            var seat = new Session("L", "user-L", new Doc(), 0, Specs);
            var image = "![p](images/a.png)";
            var nested = "<table>\n<tr>\n<td>\n\nin\n\n</td>\n</tr>\n</table>";
            var text = "<table>\n<tr>\n<td>\n\nbefore " + image + "\n\n</td>\n<td>\n\n" + nested + "\n\n</td>\n</tr>\n</table>";
            Assert.Null(seat.Edit(Markdown.File, Pair("", text)).Error);
            text = text.Replace(nested, "| in |\n| --- |");
            Assert.Equal(text, seat.Read(Markdown.Format).Text);

            Assert.Null(seat.Edit(Markdown.Format, Pair("before", "after")).Error);
            Assert.Equal(text.Replace("before", "after"), seat.Read(Markdown.Format).Text);
            Assert.Equal("images/a.png", seat.Doc.Flows.ConvertAll(f => f.Items.Find(i => i.Type == Markdown.Image)).Find(i => i != null).Props.Get("src"));

            Assert.Equal(EditResult.TableShape, seat.Edit(Markdown.Format, Pair("| in |\n| --- |", "| in |\n| --- |\n| more |")).Error);
            Assert.Equal(EditResult.TableShape, seat.Edit(Markdown.Format, Pair("after", "after\n\n| new |\n| --- |\n\nx")).Error);
            Assert.Equal(text.Replace("before", "after"), seat.Read(Markdown.Format).Text);

            // Table t's cell r1/c1 holds table n alone, then "x" in a paragraph of its own; the pair takes that break away.
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, new[] { Item.OfBreak(Props.Empty), Item.OfObject("t", "table", Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp("b/t", 1, new[] { Item.OfObject("r1", "row", Props.Empty), Item.OfObject("c1", "col", Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp("b/t/r1/c1", 1, new[] { Item.OfObject("n", "table", Props.Empty), Item.OfBreak(Props.Empty), Item.OfChar("x", Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp("b/t/r1/c1/n", 1, new[] { Item.OfObject("r2", "row", Props.Empty), Item.OfObject("c2", "col", Props.Empty) }).Apply(doc, Specs, null);
            var join = new FindReplace(",{\\\"break\\\":1},{\\\"text\\\":\\\"x\\\"}", ",{\\\"text\\\":\\\"x\\\"}");
            Assert.Equal(EditResult.TableShape, TextEdit.Plan(doc.Open(Doc.Body), Specs, new Ids("L"), new List<FindReplace> { join }, new ItemsFormat(), doc).Error);
        }

        // Critic F3: a table whose cell holds an object is written as an HTML table, whose cells are
        // Markdown blocks with no | escaping, so an equation with a | reads back as written and a later
        // Edit of other text is kept. A nested HTML table pasted into a cell stays nested. Fails if Pipe
        // writes such a table (the | splits the cell), or if a paste into a cell drops the nested table.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_cell_with_an_object_writes_an_html_table_and_a_pasted_nested_table_stays_nested()
        {
            var seat = new Session("L", "user-L", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, Pair("", "| a | b |\n| --- | --- |\n| one | two |")).Error);
            var table = seat.Doc.Open(Doc.Body).Items.Find(i => i.Type == TableGrid.Type);
            var grid = TableGrid.Of(seat.Doc, Doc.Body + "/" + table.Id, Specs);
            var cell = TableGrid.Cell(Doc.Body + "/" + table.Id, grid.Rows[0], grid.Cols[0]);
            Select(seat, cell, 2, 2);
            seat.Execute(Commands.Object(Markdown.Equation, "|x|"));
            var text = seat.Read(Markdown.Format).Text;
            Assert.StartsWith("<table>\n<tr>\n<td>\n\na$|x|$\n\n</td>", text);
            Assert.Null(seat.Edit(Markdown.Format, Pair("two", "three")).Error);
            Assert.Equal("|x|", ParaText.Source(seat.Doc, cell, seat.Doc.Open(cell).Items.Find(i => i.Type == Markdown.Equation), Specs));

            seat.Html = new Html(AngleMarkup.Parse, Specs);
            var other = TableGrid.Cell(Doc.Body + "/" + table.Id, grid.Rows[1], grid.Cols[0]);
            Select(seat, other, 1, 1);
            seat.Paste("<table><tr><td><p>n1</p></td><td><p>n2</p></td></tr></table>", "n1\tn2");
            Assert.Equal("", seat.Status);
            Assert.Contains("<td>\n\n| n1 | n2 |\n| --- | --- |\n\none\n\n</td>", seat.Read(Markdown.Format).Text);
        }

        // Review F-006: each level of nesting quotes its cells' codes once more, so a 20-deep table cost about 27M units
        // on load and on every save. Tables nest at most TableGrid.Deepest (5) deep: the file reader reads a deeper
        // one as text, so its block is locked and keeps its bytes, in bounded time; a table at the cap still reads as
        // tables. Fails if HtmlRows or the pipe reader takes a table past the cap (the 20-deep read then runs for minutes).
        [Fact]
        [Trait("Priority", "P0")]
        public void A_table_nested_past_the_cap_loads_as_a_locked_block_quickly_and_saves_byte_exact()
        {
            // Without the cap, 20 deep takes minutes (each level doubles the code); with it, both take well under a second.
            Within(30000, () =>
            {
                foreach (var deep in new[] { 6, 20 })
                {
                    var file = "Top\n\n" + Nested(deep, "a \"quoted\" \\ word") + "\n";
                    var seat = new Session("D", "user-D", new Doc(), 0, Specs);
                    Assert.Null(seat.Edit(Markdown.File, Pair("", file)).Error);
                    Assert.Equal(file, Layout.Save(file, seat.Doc, Specs));
                    Assert.NotNull(seat.Doc.Open(Doc.Body).Items.Find(item => item.Kind == ItemKind.Object).Props.Get(SpecTable.Locked));
                    Assert.Equal(0, Deepest(seat.Doc));
                }
            });

            var five = new Session("D", "user-D", new Doc(), 0, Specs);
            var atCap = "Top\n\n" + Nested(5, "x") + "\n";
            Assert.Null(five.Edit(Markdown.File, Pair("", atCap)).Error);
            Assert.Equal(5, Deepest(five.Doc));
            Assert.Equal(atCap, Layout.Save(atCap, five.Doc, Specs));
        }

        // Review round 2 (r2-security:0): the cap bounded only well-formed nests. With every closing line broken, the
        // reader read the nest again from each inner <table> line, at each depth (about N^6 line visits). A table that is
        // not HtmlTable's shape now costs one pass (HtmlShape), so a ~5 KB file of 100 levels loads, saves and reads back
        // at once, as text. Fails, past its time box, if HtmlRows reads cells before it checks the closing lines.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_nest_with_broken_closing_lines_loads_and_saves_in_bounded_time()
        {
            foreach (var deep in new[] { 30, 100 })
            {
                var file = "Top\n\n" + Nested(deep, "x").Replace("</table>", "</tablex>") + "\n";
                Within(30000, () =>
                {
                    var seat = new Session("D", "user-D", new Doc(), 0, Specs);
                    Assert.Null(seat.Edit(Markdown.File, Pair("", file)).Error);
                    Assert.Equal(file, Layout.Save(file, seat.Doc, Specs));
                    Assert.Equal(file, seat.Read(Markdown.File).Text + "\n");

                    // No HTML table reads; the innermost pipe table does.
                    Assert.Equal(1, Deepest(seat.Doc));
                });
            }
        }

        // Review round 2 (r2-tests:0): the clipboard's HTML reader stops at TableGrid.Deepest too, with the loss line
        // "table depth", reading a deeper table as its text. Fails if Reader.Walk takes a table past the cap.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_html_table_nested_past_the_cap_reads_to_the_cap_with_a_loss_line()
        {
            var html = "<p>x</p>";
            for (var level = 0; level < 7; level++) html = "<table><tr><td>" + html + "</td></tr></table>";
            Within(30000, () =>
            {
                var read = new Html(AngleMarkup.Parse, Specs).Read(html);
                Assert.Contains(Markdown.TableDepth, read.Losses);
                Assert.Equal(TableGrid.Deepest, Levels(read.Items));
            });
        }

        // How many tables nest in the items, through their cells' codes.
        private static int Levels(List<Item> items)
        {
            var deepest = 0;
            foreach (var item in items)
            {
                if (item.Type != TableGrid.Type || item.Text == null) continue;
                foreach (var code in TableGrid.Codes(item.Text)) deepest = Math.Max(deepest, 1 + Levels(TableGrid.Items(code)));
            }

            return deepest;
        }

        // Runs the act on its own thread and fails when it takes over ms: a broken cap fails the test, not hangs the run.
        // A hang guard, not a speed check: callers give it far more than the act needs (a loaded runner took 1 s once).
        private static void Within(int ms, Action act)
        {
            var task = System.Threading.Tasks.Task.Run(act);
            Assert.True(task.Wait(ms), "took over " + ms + " ms");
        }

        // Review F-006: a command or a paste that would put a table deeper than the cap changes nothing and says so;
        // at the cap it goes in. Fails if Commands.Object or Commands.Paste lets a sixth level in.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_table_or_a_paste_past_the_nesting_cap_is_refused_with_a_note()
        {
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, Pair("", "Top")).Error);
            var path = Doc.Body;
            var at = 4;
            for (var level = 1; level <= TableGrid.Deepest; level++)
            {
                Select(seat, path, at, at);
                seat.Execute(Commands.Table(1, 1));
                Assert.Equal("", seat.Status);
                var table = path + "/" + seat.Doc.Open(path).Items.Find(item => item.Type == TableGrid.Type).Id;
                var grid = TableGrid.Of(seat.Doc, table, Specs);
                path = TableGrid.Cell(table, grid.Rows[0], grid.Cols[0]);
                Type(path, "c" + level)(seat);
                at = 1;
            }

            Assert.Equal(TableGrid.Deepest, TableGrid.Depth(path));
            var json = DocDump.Write(seat.Doc);
            Select(seat, path, 1, 1);
            seat.Execute(Commands.Table(1, 1));
            Assert.Equal(Commands.TooDeep, seat.Status);
            seat.Execute(Commands.Paste(Markdown.Read("| p |\n| --- |").Items));
            Assert.Equal(Commands.TooDeep, seat.Status);
            Assert.Equal(json, DocDump.Write(seat.Doc));

            // One level up, a one-level paste fits and a two-level one does not.
            var cell = path;
            for (var cut = 0; cut < 3; cut++) cell = cell.Substring(0, cell.LastIndexOf('/'));
            Assert.Equal(TableGrid.Deepest - 1, TableGrid.Depth(cell));
            Select(seat, cell, 1, 1);
            seat.Execute(Commands.Paste(Markdown.Read("<table>\n<tr>\n<td>\n\n| p |\n| --- |\n\n</td>\n</tr>\n</table>").Items));
            Assert.Equal(Commands.TooDeep, seat.Status);
            seat.Execute(Commands.Paste(Markdown.Read("| p |\n| --- |").Items));
            Assert.Equal("", seat.Status);
        }

        // Review (#273, Commands.cs:136): a table pasted over a selection from one cell paragraph into the next takes a
        // paragraph of its own on both sides, so a save writes the head, the table and the tail as three blocks.
        // Fails if Paste measures the tail in the paragraph the selection starts in: the table then shares a paragraph
        // with "ef", and Markdown, which writes a table only alone, drops it.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_table_pasted_over_two_cell_paragraphs_keeps_the_head_the_table_and_the_tail_apart()
        {
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, Pair("", "Top")).Error);
            Select(seat, Doc.Body, 4, 4);
            seat.Execute(Commands.Table(1, 1));
            var table = Doc.Body + "/" + seat.Doc.Open(Doc.Body).Items.Find(item => item.Type == TableGrid.Type).Id;
            var grid = TableGrid.Of(seat.Doc, table, Specs);
            var cell = TableGrid.Cell(table, grid.Rows[0], grid.Cols[0]);
            Type(cell, "abc")(seat);
            Select(seat, cell, 4, 4);
            seat.Execute(Commands.Enter);
            seat.Execute(Commands.Type("def"));
            var items = seat.Doc.Open(cell).Items;
            var a = items.FindIndex(i => i.Text == "a");
            var d = items.FindIndex(i => i.Text == "d");
            Select(seat, cell, a + 1, d + 1);
            seat.Execute(Commands.Paste(Markdown.Read("| p |\n| --- |").Items));
            Assert.Equal("", seat.Status);

            var file = Layout.Save("Top\n", seat.Doc, Specs);
            Assert.Contains("| p |", file);
            var loaded = new Session("L", "user-L", new Doc(), 0, Specs);
            Assert.Null(loaded.Edit(Markdown.File, Pair("", file)).Error);
            var outer = Doc.Body + "/" + loaded.Doc.Open(Doc.Body).Items.Find(item => item.Type == TableGrid.Type).Id;
            var back = TableGrid.Of(loaded.Doc, outer, Specs);
            var flow = loaded.Doc.Open(TableGrid.Cell(outer, back.Rows[0], back.Cols[0]));
            var paras = new List<string>();
            foreach (var start in ParaText.Starts(flow, Specs)) paras.Add(ParaText.Text(flow, start, Specs));
            Assert.Equal(new[] { "a", ParaText.Island, "ef" }, paras.ToArray());
            Assert.Contains(flow.Items, item => item.Type == TableGrid.Type);
        }

        // Review F-010: a data picture in a table's cell, and one in a cell of a table nested in a cell, write as a label
        // in the cell's Markdown and one definition each in the resources block; the view an agent reads holds no
        // base64; the file loads back with both pictures' data, nothing locked, and saves unedited byte for byte.
        // Fails if a cell's picture writes its data inline, if Resolve misses a nested cell, or if a save moves a byte.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_data_picture_in_a_cell_and_in_a_nested_cell_saves_by_label_and_loads_back_with_its_data()
        {
            const string Red = "data:image/png;base64,UkVE";
            const string Blue = "data:image/png;base64,QkxVRQ==";
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, Pair("", "Top")).Error);
            Select(seat, Doc.Body, 4, 4);
            seat.Execute(Commands.Table(1, 2));
            var table = Doc.Body + "/" + seat.Doc.Open(Doc.Body).Items.Find(item => item.Type == TableGrid.Type).Id;
            var grid = TableGrid.Of(seat.Doc, table, Specs);
            var first = TableGrid.Cell(table, grid.Rows[0], grid.Cols[0]);
            var second = TableGrid.Cell(table, grid.Rows[0], grid.Cols[1]);
            Type(first, "a")(seat);
            Select(seat, first, 2, 2);
            seat.Execute(Commands.Object(Markdown.Image, null, Props.Empty.With("src", Red).With("alt", "r")));
            Type(second, "b")(seat);
            Select(seat, second, 2, 2);
            seat.Execute(Commands.Table(1, 1));
            var nested = second + "/" + seat.Doc.Open(second).Items.Find(item => item.Type == TableGrid.Type).Id;
            var inner = TableGrid.Of(seat.Doc, nested, Specs);
            var deep = TableGrid.Cell(nested, inner.Rows[0], inner.Cols[0]);
            Type(deep, "c")(seat);
            Select(seat, deep, 2, 2);
            seat.Execute(Commands.Object(Markdown.Image, null, Props.Empty.With("src", Blue).With("alt", "u")));
            Assert.Equal("", seat.Status);
            Assert.Equal(Red + " " + Blue, Srcs(seat.Doc));

            Assert.DoesNotContain("base64", seat.Read(Markdown.Format).Text);
            var written = Markdown.Write(seat.Doc.Open(Doc.Body), Specs, seat.Doc);
            Assert.DoesNotContain("base64", written.Text);
            var defs = written.Resources.Split('\n');
            Assert.Equal(3, defs.Length);
            for (var d = 1; d < defs.Length; d++) Assert.Contains("]" + defs[d].Substring(0, defs[d].IndexOf(']') + 1), written.Text);

            var file = Markdown.WithResources(written.Text, written.Resources) + "\n";
            var loaded = new Session("L", "user-L", new Doc(), 0, Specs);
            Assert.Null(loaded.Edit(Markdown.File, Pair("", file)).Error);
            Assert.Equal(Red + " " + Blue, Srcs(loaded.Doc));
            Assert.DoesNotContain(loaded.Doc.Open(Doc.Body).Items, item => item.Props.Get(SpecTable.Locked) != null);
            Assert.DoesNotContain("base64", loaded.Read(Markdown.Format).Text);
            Assert.Equal(file, Layout.Save(file, loaded.Doc, Specs));
        }

        // The srcs of the doc's pictures, flow by flow, a space apart.
        private static string Srcs(Doc doc)
        {
            var srcs = "";
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                foreach (var item in doc.Flows[f].Items) if (item.Type == Markdown.Image) srcs += (srcs.Length == 0 ? "" : " ") + item.Props.Get("src");
            }

            return srcs;
        }

        // An HTML table that holds a table deep tables deep, the innermost cell holding text as a pipe table writes it,
        // as Markdown writes it: deep tables in all.
        private static string Nested(int deep, string text)
        {
            var inner = "| " + text + " |\n| --- |";
            for (var level = 1; level < deep; level++) inner = "<table>\n<tr>\n<td>\n\n" + inner + "\n\n</td>\n</tr>\n</table>";
            return inner;
        }

        // How many tables hold the deepest flow of the doc (TableGrid.Depth).
        private static int Deepest(Doc doc)
        {
            var deepest = 0;
            for (var f = 0; f < doc.Flows.Count; f++) deepest = Math.Max(deepest, TableGrid.Depth(doc.Flows[f].Path));
            return deepest;
        }

        private static List<FindReplace> Pair(string find, string replace)
        {
            return new List<FindReplace> { new FindReplace(find, replace) };
        }

        // An equation, a note or a SMILES source that comes in by a paste
        // (Reconcile.Adopt) or by an Html Edit of a kept object (Reconcile.Replay) goes in as typed
        // text does, its line feed as a space and its U+FFFC as U+FFFD. Markdown then reads
        // back what it wrote, and a later Edit applies.
        // Fails if Adopt or Replay stores a source with a literal U+FFFC: every later Markdown Edit throws.
        [Fact]
        [Trait("Priority", "P0")]
        public void F_001_an_object_source_pasted_or_edited_in_HTML_goes_in_cleaned_and_keeps_every_later_Edit_working()
        {
            var raw = "a&#xFFFC;&#10;b";
            var markup = new[] { "<math><annotation encoding=\"application/x-tex\">" + raw + "</annotation></math>", "<span data-note=\"" + raw + "\"></span>", "<figure data-smiles=\"" + raw + "\"></figure>" };
            var written = new[] { ">x</annotation>", "data-note=\"x\"", "data-smiles=\"x\"" };
            var types = new[] { Markdown.Equation, Markdown.Note, Markdown.Smiles };
            for (var k = 0; k < types.Length; k++)
            {
                var pasted = new Room("Hello");
                pasted.At("A").Html = new Html(AngleMarkup.Parse, Specs);
                pasted.Selects("A", 6, 6);
                pasted.At("A").Paste(markup[k], "");
                var edited = new Room("Hello", new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty), Item.OfObject("m", types[k], Props.Empty) }), new InsertOp("b/m", 1, Item.Chars("x", Props.Empty)));
                edited.At("A").Html = new Html(AngleMarkup.Parse, Specs);
                Assert.Null(edited.At("A").Edit(Html.Format, Pair(written[k], written[k].Replace("x", raw))).Error);
                foreach (var room in new[] { pasted, edited })
                {
                    var a = room.At("A");
                    var item = a.Doc.Open(Doc.Body).Items.Find(i => i.Type == types[k]);
                    Assert.Equal(types[k] + ":a\uFFFD b", types[k] + ":" + ParaText.Read(a.Doc, Doc.Body + "/" + item.Id, Specs));
                    Assert.Null(a.Edit(Markdown.Format, Pair("Hello", "Hello!")).Error);
                }
            }
        }

        // In a multi-pair Html Edit, each pair compares a kept object's
        // source with the one the pair before it left, both cleaned as they are stored. A carriage
        // return and a U+FFFC written into an equation by pair 1, then an edit elsewhere in pair 2,
        // leave the stored source as pair 1 made it, and the equation's flow gets pair 1's two ops
        // only: no hide, no insert from pair 2.
        // Fails if Replay diffs the cleaned source against the earlier pair's raw one.
        [Fact]
        [Trait("Priority", "P1")]
        public void N1_a_later_pair_of_an_HTML_Edit_leaves_an_object_source_an_earlier_pair_wrote_intact()
        {
            var room = new Room("Hello", new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty), Item.OfObject("m", Markdown.Equation, Props.Empty) }), new InsertOp("b/m", 1, Item.Chars("x", Props.Empty)));
            var a = room.At("A");
            a.Html = new Html(AngleMarkup.Parse, Specs);
            var pairs = new List<FindReplace> { new FindReplace(">x</annotation>", ">a&#13;b&#xFFFC;c</annotation>"), new FindReplace("Hello", "Hello!") };
            Assert.Null(a.Edit(Html.Format, pairs).Error);

            Assert.Equal("ab\uFFFDc", ParaText.Read(a.Doc, "b/m", Specs));
            var inserts = 0;
            var sets = 0;
            foreach (var op in room.Committed[0].Split(new[] { "; " }, StringSplitOptions.None))
            {
                if (op.Contains("Insert b/m")) inserts++;
                if (op.Contains("Set b/m")) sets++;
            }

            Assert.Equal("1 insert, 1 set", inserts + " insert, " + sets + " set");
            room.AllRead("Hello!¶", 2);
            Assert.Null(a.Edit(Markdown.Format, Pair("Hello!", "Hello")).Error);
        }

        // As HTML writes a table element (PR #229): an Edit keeps a table alone
        // in its paragraph (s6 step 1 ruling). Text written against the table element reads as a
        // paragraph of its own, so the table never sits beside other content; a cell's text and looks
        // change in place; a pair that splits a row's cells is refused table_shape before any op; and
        // a pair that replaces the table element deletes the table, as in Markdown.
        // Fails if the HTML reader puts text in the table's paragraph, an HTML Edit of a cell does
        // not reach the cell, or a refused pair changes the document.
        [Fact]
        [Trait("Priority", "P0")]
        public void F_002_an_HTML_Edit_beside_inside_or_over_a_table_keeps_it_alone_in_its_paragraph()
        {
            const string table = "<table>\n<tr><td></td></tr>\n</table>";
            Session Seat()
            {
                var room = new Room("Hello\nOutro", Seed(new[] { "r1" }, new[] { "c1" }));
                var seat = room.At("A");
                seat.Html = new Html(AngleMarkup.Parse, Specs);
                return seat;
            }

            var a = Seat();
            Assert.Equal("<p>Hello</p>\n" + table + "\n<p>Outro</p>", a.Read(Html.Format).Text);
            Assert.Null(a.Edit(Html.Format, Pair("Hello</p>\n<table>", "Hello<table>")).Error);
            Assert.Null(a.Edit(Html.Format, Pair("<p>Hello</p>\n", "<p>Hello</p>\n<p>Mid</p>\n")).Error);
            Assert.Null(a.Edit(Html.Format, Pair("<td></td>", "<td><b>x</b></td>")).Error);
            Assert.Equal("<p>Hello</p>\n<p>Mid</p>\n<table>\n<tr><td><p><b>x</b></p></td></tr>\n</table>\n<p>Outro</p>", a.Read(Html.Format).Text);
            Assert.Equal("Hello\n\nMid\n\n| **x** |\n| --- |\n\nOutro", a.Read(Markdown.Format).Text);

            var dump = DocDump.Write(a.Doc);
            var split = a.Edit(Html.Format, Pair("<td><p><b>x</b></p></td>", "<td>x</td><td>y</td>"));
            Assert.Equal(EditResult.TableShape, split.Error);
            Assert.Equal(dump, DocDump.Write(a.Doc));

            var b = Seat();
            Assert.Null(b.Edit(Html.Format, Pair(table, "<p>Results:</p>")).Error);
            Assert.Equal("<p>Hello</p>\n<p>Results:</p>\n<p>Outro</p>", b.Read(Html.Format).Text);
        }

        // PR #229 review: the Edit's table check counted crowded paragraphs, so a pair that put a
        // table that was alone beside text passed when an earlier pair had uncrowded another table.
        // A format that writes the flow's items as JSON runs (so a pair can move any break) shows
        // it: table t sits beside "x", table u alone; pair 1 takes "x" away, pair 2 the break
        // between u and "Bye". Fails if pair 2 is not refused table_shape before any op, or if
        // uncrowding t alone is refused.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_Edit_never_crowds_a_table_that_was_alone_even_after_a_pair_uncrowded_another()
        {
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("Hi", Props.Empty)).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 3, new[] { Item.OfBreak(Props.Empty), Item.OfObject("t", "table", Props.Empty), Item.OfChar("x", Props.Empty), Item.OfBreak(Props.Empty), Item.OfObject("u", "table", Props.Empty), Item.OfBreak(Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 9, Item.Chars("Bye", Props.Empty)).Apply(doc, Specs, null);
            new InsertOp("b/t", 1, new[] { Item.OfObject("r1", "row", Props.Empty), Item.OfObject("c1", "col", Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp("b/u", 1, new[] { Item.OfObject("r2", "row", Props.Empty), Item.OfObject("c2", "col", Props.Empty) }).Apply(doc, Specs, null);
            var format = new ItemsFormat();
            var x = new FindReplace(",{\"text\":\"x\"}", "");

            Assert.Null(TextEdit.Plan(doc.Open(Doc.Body), Specs, new Ids("L"), new List<FindReplace> { x }, format, doc).Error);
            var join = new FindReplace("},{\"break\":1},{\"text\":\"Bye\"}", "},{\"text\":\"Bye\"}");
            Assert.Equal(EditResult.TableShape, TextEdit.Plan(doc.Open(Doc.Body), Specs, new Ids("L"), new List<FindReplace> { join }, format, doc).Error);
            // PR #229 review (TableTests): pair 1 is valid and makes a delete key; pair 2's refusal
            // spends none of the seat's ids (the first run uses ids of no seat), and the document is
            // unchanged. The next valid edit, pair 1 alone, then deletes under the seat's first id,
            // L.1, not the trial run's id nor one past an id the refused plan spent. Fails if the
            // refused plan used the seat's ids, or the next plan's delete reuses the trial run's id.
            var ids = new Ids("L");
            var before = DocDump.Write(doc);
            var crowded = TextEdit.Plan(doc.Open(Doc.Body), Specs, ids, new List<FindReplace> { x, join }, format, doc);
            Assert.Equal(EditResult.TableShape, crowded.Error);
            Assert.Equal(2, crowded.Pair);
            Assert.Empty(crowded.Ops);
            Assert.Equal(before, DocDump.Write(doc));

            var next = TextEdit.Plan(doc.Open(Doc.Body), Specs, ids, new List<FindReplace> { x }, format, doc);
            Assert.Null(next.Error);
            var delete = (SetOp)next.Ops.Find(op => op is SetOp set && Specs.IsHidden(Props.Empty.With(set.Key, SpecTable.On)));
            Assert.Equal(Specs.HideKey("L.1"), delete.Key);
            Assert.NotEqual(Specs.HideKey(".1"), delete.Key);
            Assert.Equal("L.2", ids.Next());
        }

        // Writes the shown items of a flow as JSON runs, a table with its source, and reads them back.
        private sealed class ItemsFormat : ITextFormat
        {
            public string Name { get { return "items"; } }

            public Written Write(Flow flow, SpecTable specs, Doc doc)
            {
                var items = new List<Item>();
                var map = new List<int>();
                for (var i = 0; i < flow.Items.Count; i++)
                {
                    var item = flow.Items[i];
                    if (specs.IsHidden(item.Props)) continue;
                    items.Add(item.Type == TableGrid.Type ? Item.OfObject(item.Id, item.Type, item.Props, TableGrid.Source(doc, flow.Path + "/" + item.Id, specs, Markdown.Shows)) : item);
                    map.Add(i);
                }

                var objects = items.FindAll(item => item.Kind == ItemKind.Object);
                return new Written(DocDump.WriteItems(items), Reconcile.Content(items), map, new List<int> { 0 }, new List<string>(), objects);
            }

            public Parsed Read(string text)
            {
                return new Parsed(DocJson.ReadItems(text), new List<int> { 0 });
            }

            public bool Shows(string key)
            {
                return Markdown.Shows(key);
            }
        }

        // The plan's three table rows, in either commit order: a
        // row inserted while another seat deletes a column shows without that column; a row
        // inserted and typed in while another seat deletes that cell's column keeps the column,
        // struck, with the text; a row inserted while another seat inserts a column gives a 3 by 3
        // grid whose crossing cell is simply there, empty and never opened.
        // Fails if a column delete does not own a new row's cell (SetOp.Owns), if the grid shows a
        // hidden column, or if one insert does not shift past the other.
        [Fact]
        [Trait("Priority", "P1")]
        public void F_007_a_row_insert_meets_a_column_delete_or_a_column_insert_as_section_10_says()
        {
            foreach (var first in new[] { "A", "B" })
            {
                var deleted = WithTable();
                Crossing(deleted, first, s => s.Execute(AddRow(3)), s => Delete(s, Table, 3));
                Assert.Equal("rows r1,r2,A.1 | cols c2 | struck ", Grid(deleted));
                deleted.AllRead("Hello¶", 3);

                var typed = WithTable();
                Crossing(typed, first, s => { s.Execute(AddRow(3)); Type(TableGrid.Cell(Table, "A.1", "c1"), "n")(s); }, s => Delete(s, Table, 3));
                Assert.Equal("rows r1,r2,A.1 | cols c1,c2 | struck c1", Grid(typed));
                Assert.Equal("n", Text(typed, TableGrid.Cell(Table, "A.1", "c1")));
                typed.AllRead("Hello¶", 4);

                var crossed = WithTable();
                Crossing(crossed, first, s => s.Execute(AddRow(3)), s => s.Execute(AddColumn(5)));
                Assert.Equal("rows r1,r2,A.1 | cols c1,c2,B.1 | struck ", Grid(crossed));
                Assert.Equal("3x3", TableGrid.Shape(TableGrid.Source(crossed.At("A").Doc, Table, Specs, Markdown.Shows)));
                Assert.Equal("-", Text(crossed, TableGrid.Cell(Table, "A.1", "B.1")));
                crossed.AllRead("Hello¶", 3);
            }
        }

        // "Hello", then the table t in a paragraph of its own: rows r1, r2 and columns c1, c2. The
        // body is break 0, "Hello" 1-5, a break 6 and the table 7; b/t is a break 0, r1 1, r2 2, c1 3, c2 4.
        /// <summary>A copy's HTML without the looks it puts on each cell (TableStyle.Cell).</summary>
        internal static string Unstyled(string html)
        {
            return System.Text.RegularExpressions.Regex.Replace(html, " style=\"[^\"]*\"", "");
        }

        private static Room WithTable()
        {
            return new Room("Hello", Seed(new[] { "r1", "r2" }, new[] { "c1", "c2" }));
        }

        private static Op[] Seed(string[] rows, string[] cols)
        {
            var parts = new List<Item>();
            foreach (var row in rows) parts.Add(Item.OfObject(row, "row", Props.Empty));
            foreach (var col in cols) parts.Add(Item.OfObject(col, "col", Props.Empty));
            return new Op[]
            {
                new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty), Item.OfObject("t", "table", Props.Empty) }),
                new InsertOp(Table, 1, parts.ToArray()),
            };
        }

        // One new row or column object at this place of b/t, made by the seat (the step-2 commands).
        private static Command AddRow(int at)
        {
            return (doc, sel, marks, specs, ids) => new Edit(new List<Op> { new InsertOp(Table, at, new[] { Item.OfObject(ids.Next(), "row", Props.Empty) }) }, sel, marks);
        }

        private static Command AddColumn(int at)
        {
            return (doc, sel, marks, specs, ids) => new Edit(new List<Op> { new InsertOp(Table, at, new[] { Item.OfObject(ids.Next(), "col", Props.Empty) }) }, sel, marks);
        }

        private static void Select(Session seat, string path, int from, int to)
        {
            seat.Select(new Sel(new Pos(path, from, Bias.Before), new Pos(path, to, Bias.Before)));
        }

        private static void Delete(Session seat, string path, int at)
        {
            Select(seat, path, at, at + 1);
            seat.Execute(Commands.Delete);
        }

        private static Action<Session> Type(string cell, string text)
        {
            return s => s.Execute(Commands.Retext(cell, text));
        }

        // The object id in the flow at path, as A sees it: live, struck or hidden.
        private static string State(Room room, string path, string id)
        {
            var item = room.At("A").Doc.Open(path).Items.Find(i => i.Kind == ItemKind.Object && i.Id == id);
            return Specs.IsStruck(item.Props) ? "struck" : Specs.IsHidden(item.Props) ? "hidden" : "live";
        }

        // The first paragraph of a cell as A sees it, "-" for a flow nobody made. Opens no flow.
        private static string Text(Room room, string path)
        {
            var flow = room.At("A").Doc.Flows.Find(f => f.Path == path);
            return flow == null ? "-" : ParaText.Text(flow, 0, Specs);
        }

        // A's grid of b/t: the rows and the columns that show, and those of them struck.
        private static string Grid(Room room)
        {
            var grid = TableGrid.Of(room.At("A").Doc, Table, Specs);
            return "rows " + string.Join(",", grid.Rows) + " | cols " + string.Join(",", grid.Cols) + " | struck " + string.Join(",", grid.Struck);
        }

        // first runs its part and commits; the other seat runs its own before that reaches it.
        private static void Crossing(Room room, string first, Action<Session> a, Action<Session> b)
        {
            var second = first == "A" ? "B" : "A";
            room.Stall(second);
            (first == "A" ? a : b)(room.At(first));
            (first == "A" ? b : a)(room.At(second));
            room.Unstall(second);
        }
    }
}
