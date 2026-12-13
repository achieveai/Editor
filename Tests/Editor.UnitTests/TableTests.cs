namespace Editor.UnitTests
{
    using System;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.View;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>Slice 6 and the PR #229 table round: a table island, its cells typed in place, and its tools.</summary>
    [TestFixture]
    public class TableTests
    {
        // A cell is its own editing host (PR #229 table round): a press on it is the browser's,
        // which puts the caret there. Defect seen in a hand run: a press on a cell
        // of a table far down a scrolled editor scrolled the editor to its top. Fails if the press
        // is stopped (Pick takes cells) or if anything it runs scrolls the editor.
        [Test]
        public static void A_press_on_a_cell_far_down_is_the_browsers_and_keeps_the_editor_scrolled(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            for (var i = 0; i < 30; i++) seat.Execute(Commands.Enter);
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Style.Height = "60px";
            surface.Style.Overflow = "auto";
            surface.ScrollTop = 100000;
            var scrolled = surface.ScrollTop;
            var cell = surface.QuerySelector("[data-test=cell]");

            assert.IsTrue(scrolled > 0, "the editor is scrolled down to the table");
            assert.IsFalse(TestDom.Press(cell), "the press on the cell is left to the browser");
            assert.Equal(surface.ScrollTop, scrolled, "the press left the editor where it was");
            assert.Equal(cell.GetAttribute("contenteditable"), "true", "the cell is its own editing host");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Typing in a cell, in place: the browser types, and each input is read back as one typed
        // Retext, so a cell's typing is one undo step. Defect seen in the hand run: Ctrl+Z in a
        // cell redrew the table and the caret fell out of it, to the editor, so the next key typed
        // in the body. Fails if CellInput does not read the cell's text, if its typing is not one
        // step, or if Redraw does not put the caret back in the cell (EditorView.Redraw, CellSpot).
        [Test]
        public static void Typing_in_a_cell_is_one_undo_step_and_undo_keeps_the_caret_in_the_cell(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var depth = seat.UndoDepth;

            var cell = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(cell);
            TestDom.Move(cell.FirstChild, 0);
            assert.IsFalse(TestDom.Fire(cell.FirstChild.As<Element>(), "beforeinput", "insertText", "a"), "a typed letter is left to the browser");
            Typed(cell, "a");
            Typed(CellAt(surface, "A.2", "A.5"), "ab");
            assert.Equal(Grid(seat), "|ab / |", "the cell holds what was typed");
            assert.Equal(seat.UndoDepth, depth + 1, "and its typing is one undo step");
            assert.Equal(CaretAt(), "A.2/A.5@2", "the caret is still in the cell, after ab, though the table was drawn again");

            assert.IsTrue(TestDom.KeyCtrl(CellAt(surface, "A.2", "A.5"), "z"), "Ctrl+Z in a cell is the seat's undo");
            assert.Equal(Grid(seat), "| / |", "the typing is taken back");
            assert.Equal(CaretAt(), "A.2/A.5@0", "and the caret stays in the cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // A cell holds paragraphs, as Word's do: Enter starts one, Shift+Enter makes a line break
        // inside one, and a paste's lines are paragraphs, as in the body. Fails if a key in a cell
        // is not the body's command, or if the cell does not draw each paragraph.
        [Test]
        public static void Enter_in_a_cell_starts_a_paragraph_Shift_Enter_a_line_break_and_a_paste_s_lines_are_paragraphs(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);

            Typed(CellAt(surface, "A.2", "A.4"), "ab");
            TestDom.Move(CellAt(surface, "A.2", "A.4").QuerySelector("span").FirstChild, 1);
            assert.IsTrue(TestDom.Fire(CellAt(surface, "A.2", "A.4"), "beforeinput", "insertParagraph", null), "Enter is stopped");
            assert.Equal(Grid(seat), "a" + ParaText.Line + "b| / |", "and splits the cell in two paragraphs (a cell's grid text has a line per paragraph)");
            assert.Equal(CellAt(surface, "A.2", "A.4").QuerySelectorAll("p").Length, 2, "drawn as two paragraphs");
            assert.Equal(CaretAt(), "A.2/A.4@1", "the caret is at the start of the second");
            assert.IsTrue(TestDom.Fire(CellAt(surface, "A.2", "A.4"), "beforeinput", "insertLineBreak", null), "Shift+Enter is stopped");
            assert.Equal(Grid(seat), "a" + ParaText.Line + ParaText.Line + "b| / |", "and makes a line break");
            assert.Equal(CellAt(surface, "A.2", "A.4").QuerySelectorAll("p").Length, 2, "inside the second paragraph");

            TestDom.Move(CellAt(surface, "A.3", "A.4"), 0);
            assert.IsTrue(TestDom.Paste(CellAt(surface, "A.3", "A.4"), "x\ny"), "a paste is stopped");
            assert.Equal(Grid(seat), "a" + ParaText.Line + ParaText.Line + "b| / x" + ParaText.Line + "y|", "it goes in as text, a paragraph per line");
            assert.Equal(CellAt(surface, "A.3", "A.4").QuerySelectorAll("p").Length, 2, "drawn as two paragraphs");
            assert.Equal(surface.ChildNodes.Length, 2, "no paragraph was added: Hello and the table's");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Moving between cells (kept for cells typed in place): Tab and Shift+Tab move
        // the caret along the grid in reading order and stop at its first cell; Tab in the last
        // cell adds a row, one undo step, and goes to its first cell; Esc picks the table.
        // Fails if Step moves out of order or before the first cell, if Tab in the last cell adds
        // no row, or if Esc does not pick the table.
        [Test]
        public static void Tab_moves_through_the_cells_adds_a_row_at_the_end_and_Esc_picks_the_table(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);

            // PR #229 review: each key's result is asserted (a Tab left to the browser would move
            // the focus out of the table), the Shift+Tab at the first cell too, which stays put
            // with no handler at all, and the new row's caret by its full path.
            Typed(CellAt(surface, "A.2", "A.4"), "a");
            assert.IsTrue(TestDom.Key(Caret(), "Tab", false), "Tab is stopped");
            assert.Equal(CaretAt(), "A.2/A.5@0", "Tab goes to the next cell");
            Typed(Caret(), "b");
            assert.IsTrue(TestDom.Key(Caret(), "Tab", true), "Shift+Tab is stopped");
            assert.Equal(CaretAt(), "A.2/A.4@0", "Shift+Tab goes back to the first cell");
            assert.IsTrue(TestDom.Key(Caret(), "Tab", true), "Shift+Tab in the first cell is stopped too");
            assert.Equal(CaretAt(), "A.2/A.4@0", "and stops there");
            var moves = "";
            foreach (var i in new[] { 1, 2, 3 }) moves += TestDom.Key(Caret(), "Tab", false) ? "s" : "-";
            assert.Equal(moves, "sss", "each Tab is stopped");
            assert.Equal(CaretAt(), "A.3/A.5@0", "Tab goes on in reading order");
            Typed(Caret(), "d");
            var depth = seat.UndoDepth;
            assert.IsTrue(TestDom.Key(Caret(), "Tab", false), "Tab in the last cell is stopped");
            assert.Equal(Grid(seat), "a|b / |d / |", "Tab in the last cell adds a row");
            assert.Equal(CaretAt(), TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).Rows[2] + "/A.4@0", "and goes to its first cell");
            assert.Equal(seat.UndoDepth, depth + 1, "the row is one undo step");

            assert.IsTrue(TestDom.Key(Caret(), "Escape", false), "Esc is stopped");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "7..8", "and picks the table");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Lead ruling on step 2: Accept and Keep act only on the chosen row or column. In b/<t>
        // rows and columns are neighbours in one flow: here struck row A.3 sits right before
        // struck column A.4, and Accept or Keep of the struck piece took both. Now they are in the
        // row's menu (TableTools). Fails if the menu settles the struck piece rather than its row.
        [Test]
        public static void Accept_in_a_struck_rows_menu_acts_only_on_that_row(Assert assert)
        {
            Settled(assert, true);
        }

        [Test]
        public static void Keep_in_a_struck_rows_menu_acts_only_on_that_row(Assert assert)
        {
            Settled(assert, false);
        }

        private static void Settled(Assert assert, bool accept)
        {
            var relay = new Relay("Hello", 2);
            var a = relay.Seats[0];
            var b = relay.Seats[1];
            a.Select(Sel.Caret(Doc.Body, 6));
            a.Execute(Commands.Table(2, 2));
            relay.Drain();

            // b/A.1 holds rows A.2, A.3 and columns A.4, A.5. A deletes row A.3 and column A.4
            // while B, unseen, types in their cell, so both are struck.
            a.Execute(Commands.DeleteRow("b/A.1", "A.3"));
            a.Execute(Commands.DeleteColumn("b/A.1", "A.4"));
            b.Execute(Commands.Retext(TableGrid.Cell("b/A.1", "A.3", "A.4"), "zz"));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(a);
            assert.Equal(Shape(a), "A.2 A.3 / A.4 A.5 / struck A.3 A.4", "row A.3 and column A.4 are struck");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell][data-struck]").Length, 3, "the cells of the struck row and column are drawn struck");

            TestDom.Caret(CellAt(surface, "A.3", "A.5"), 0);
            Later(assert, stage, () =>
            {
                var bar = Tool(surface, "[data-test=table-row-menu][data-row=\"A.3\"]");
                assert.IsTrue(bar != null && bar.GetAttribute("data-struck") == "true", "the caret's table shows its tools, the struck row's bar marked");
                TestDom.Click(bar);
                TestDom.Click(Tool(surface, accept ?"[data-test=table-accept]" : "[data-test=table-keep]"));
                relay.Drain();

                assert.Equal(Shape(a), accept ? "A.2 / A.4 A.5 / struck A.4" : "A.2 A.3 / A.4 A.5 / struck A.4", (accept ? "Accept" : "Keep") + " settles row A.3 only; column A.4 stays struck");
                assert.IsTrue(relay.Verdict() == null, "the seats agree");
                assert.IsTrue(surface.NextSibling.NextSibling.As<Element>().GetAttribute("hidden") != null, "the menu closed");
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            });
        }

        // The table tools (TableTools): a + between two columns inserts one there, the + at the
        // left edge prepends one and the + at the bottom appends a row; a drag of a column's right
        // border sets its width in px and a double-click makes it auto; the column's menu makes
        // it a star share. Sizes reach the Markdown as the comment above the table. Fails if a +
        // inserts at the wrong place, if the drag sets no px, or if the sizes are not written.
        [Test]
        public static void The_table_tools_insert_where_their_plus_is_and_size_columns(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Caret(CellAt(surface, "A.2", "A.4"), 0);
            Later(assert, stage, () =>
            {
                TestDom.Click(Tool(surface, "[data-test=table-add-col][data-at=\"1\"]"));
                var grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
                assert.Equal(grid.Cols.Count + " " + grid.Cols[0] + " " + grid.Cols[2], "3 A.4 A.5", "the + between the columns inserts one between them");
                var added = grid.Cols[1];
                TestDom.Click(Tool(surface, "[data-test=table-add-col][data-at=\"0\"]"));
                TestDom.Click(Tool(surface, "[data-test=table-add-row][data-at=\"2\"]"));
                grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
                assert.Equal(grid.Cols[1] + " " + grid.Cols.Count + " " + grid.Rows[1] + " " + grid.Rows.Count, "A.4 4 A.3 3", "the edge + buttons prepend a column and append a row");

                // A drag the browser takes over (pointercancel, as a pan does) sets no size.
                var handle = Tool(surface, "[data-test=table-col-resize][data-col=\"" + added + "\"]");
                var at = DomShims.Rect(handle);
                TestDom.Pointer(handle, "pointerdown", at.Left + 4, at.Top + 4);
                TestDom.Pointer(handle, "pointermove", at.Left + 54, at.Top + 4);
                TestDom.Pointer(handle, "pointercancel", at.Left + 54, at.Top + 4);
                assert.IsTrue(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[2] == null, "a cancelled drag leaves the column auto");

                // An empty column in an unstyled page is a few px wide: the drag adds its 50 to that.
                handle = Tool(surface, "[data-test=table-col-resize][data-col=\"" + added + "\"]");
                at = DomShims.Rect(handle);
                TestDom.Pointer(handle, "pointerdown", at.Left + 4, at.Top + 4);
                TestDom.Pointer(handle, "pointermove", at.Left + 54, at.Top + 4);
                TestDom.Pointer(handle, "pointerup", at.Left + 54, at.Top + 4);
                var size = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[2] ?? "auto";
                var px = size.EndsWith("px") ? TableGrid.Number(size) : 0;
                assert.IsTrue(px >= 50 && px <= 60, "a drag of the border sets the width it ends at, in px: " + size);

                // From border to border, as the tools measure it: the handles sit on the borders.
                var right = DomShims.Rect(Tool(surface, "[data-test=table-col-resize][data-col=\"" + added + "\"]")).Left;
                var left = DomShims.Rect(Tool(surface, "[data-test=table-col-resize][data-col=\"A.4\"]")).Left;
                assert.IsTrue(Math.Abs(right - left - px) <= 3, "and the column is drawn that wide: " + left + " to " + right);

                TestDom.Mouse(Tool(surface, "[data-test=table-col-resize][data-col=\"" + added + "\"]"), "dblclick");
                assert.IsTrue(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[2] == null, "a double-click makes it auto again");

                // PR #229 review: a drag past 9999 px stored a size the format reads back as auto.
                handle = Tool(surface, "[data-test=table-col-resize][data-col=\"" + added + "\"]");
                at = DomShims.Rect(handle);
                TestDom.Pointer(handle, "pointerdown", at.Left + 4, at.Top + 4);
                TestDom.Pointer(handle, "pointermove", at.Left + 12004, at.Top + 4);
                TestDom.Pointer(handle, "pointerup", at.Left + 12004, at.Top + 4);
                assert.Equal(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[2] ?? "auto", "9999px", "a drag past the largest size stops at 9999px");
                TestDom.Mouse(Tool(surface, "[data-test=table-col-resize][data-col=\"" + added + "\"]"), "dblclick");

                TestDom.Click(Tool(surface, "[data-test=table-col-menu][data-col=\"A.5\"]"));
                TestDom.Click(Tool(surface, "[data-test=table-size-star]"));
                assert.Equal(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[3], "1*", "Star in its menu makes it a share");
                var markdown = seat.Read(Markdown.Format).Text;
                assert.IsTrue(markdown.IndexOf("<!-- table cols: auto auto auto 1* -->\n|") >= 0, "the sizes are written above the table: " + markdown);
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            });
        }

        // PR #229 review (thread PRRT_kwDOScExPs7ACwyl): the table tools took no keys, so a
        // keyboard user could not delete a row. Now Alt+F10 in a cell focuses the cell's button;
        // Left reaches its row's bar, Up and Down walk the row lane (to the corner at its start),
        // Enter opens the menu, Down moves in it and Enter runs Delete row; the focus then goes to
        // the bar now in its place, and Esc, the cell being gone, picks the table. Fails if any
        // key goes elsewhere or is left to the browser, or if the focus is lost after the command.
        [Test]
        public static void The_keys_reach_a_rows_menu_and_delete_the_row(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "a");

            assert.IsTrue(TestDom.KeyAlt(CellAt(surface, "A.2", "A.4"), "F10"), "Alt+F10 in a cell is stopped");
            assert.Equal(Focused(), "table-cell-menu A.2/A.4", "and focuses the cell's button");
            assert.IsTrue(Keyed("ArrowLeft"), "Left is stopped");
            assert.Equal(Focused(), "table-row-menu A.2", "and goes to the cell's row bar");
            Keyed("ArrowUp");
            assert.Equal(Focused(), "table-add-row @0", "Up goes along the row lane, to the + above");
            Keyed("ArrowUp");
            assert.Equal(Focused(), "table-menu", "and from the lane's start to the corner");
            Keyed("ArrowDown");
            Keyed("ArrowDown");
            assert.Equal(Focused(), "table-row-menu A.2", "Down walks back to the bar");

            assert.IsTrue(Keyed("Enter"), "Enter on the bar is stopped");
            assert.Equal(Focused(), "table-row-above", "and opens its menu, the first item focused");
            Keyed("ArrowDown");
            Keyed("ArrowDown");
            assert.Equal(Focused(), "table-row-delete", "Down moves through the items");
            var depth = seat.UndoDepth;
            assert.IsTrue(Keyed("Enter"), "Enter on an item is stopped");
            assert.Equal(Shape(seat), "A.3 / A.4 A.5 / struck", "and deletes the row");
            assert.Equal(seat.UndoDepth, depth + 1, "one undo step");
            assert.IsTrue(surface.NextSibling.NextSibling.As<Element>().GetAttribute("hidden") != null, "the menu closed");
            assert.Equal(Focused(), "table-row-menu A.3", "the focus is on the bar now in the deleted one's place");

            assert.Equal(TestDom.KeyHeard(Window.Instance.Document.ActiveElement, "Escape", false), "stopped|kept", "Esc in the tools is stopped and never reaches the page (the file preview closes its tab on Esc)");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "7..8", "its cell gone, the table is picked");
            assert.IsTrue(Window.Instance.Document.ActiveElement == surface, "and the focus is back in the editor");
            assert.IsTrue(TestDom.KeyAlt(surface, "F10"), "Alt+F10 on a picked table is stopped");
            assert.Equal(Focused(), "table-menu", "and focuses its corner");
            Keyed("Escape");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "7..8", "Esc picks it again");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #249 review round 5 (thread at TableTools.cs:267): Alt+F10 before the selectionchange of a selection from one
        // cell into another opens the tools of the anchor's cell, as the clamp leaves a caret there, and Esc puts the caret
        // back in that cell. One from the body's text into a cell is clamped to the body, up to the table's far edge, so it
        // holds the table: Alt+F10 opens the table's corner, as it does after the selectionchange. Fails if Alt+F10 reads
        // the cell before the selection is read in (the focus's cell's tools in both cases).
        [Test]
        public static void Alt_F10_on_a_selection_into_another_cell_opens_the_anchors_tools(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "ab");
            Typed(CellAt(surface, "A.2", "A.5"), "cd");
            var first = CellAt(surface, "A.2", "A.4");
            var second = CellAt(surface, "A.2", "A.5");

            TestDom.Span(TextIn(first), 1, TextIn(second), 1);
            assert.IsTrue(TestDom.KeyAlt(second, "F10"), "Alt+F10 on a selection across cells is stopped");
            assert.Equal(Focused(), "table-cell-menu A.2/A.4", "and focuses the anchor's cell's button");
            Keyed("Escape");
            assert.Equal(CaretAt(), "A.2/A.4@1", "Esc puts the caret back at the anchor");

            for (var settled = 0; settled < 2; settled++)
            {
                DomShims.FocusStill(surface);
                TestDom.Span(surface.FirstChild.FirstChild.FirstChild, 2, TextIn(first), 1);
                if (settled == 1) TestDom.SelectionChange();
                var label = settled == 1 ? "after its selectionchange" : "before its selectionchange";
                assert.IsTrue(TestDom.KeyAlt(surface, "F10"), "Alt+F10 on a selection from the body into a cell is stopped " + label);
                assert.Equal(Focused(), "table-menu", "and focuses the corner of the table the clamped selection holds, " + label);
                assert.Equal(seat.Selection.Path + " " + seat.Selection.From + ".." + seat.Selection.To, Doc.Body + " 3..8", "the selection is the body's, up to the table's far edge, " + label);
                Keyed("Escape");
            }

            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // The same review: no key added a column. From the cell's button Up reaches its column's
        // bar, Right the + after it, Enter inserts there and the focus stays on that +; End goes to
        // the last +, Space appends one; Esc in a menu goes back to its bar, and Esc in the tools
        // puts the caret back where it was. Fails if a + is unreachable, inserts elsewhere, or the
        // focus or the caret is lost.
        [Test]
        public static void The_keys_add_columns_from_the_column_lane_and_Esc_goes_back_to_the_caret(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "ab");

            TestDom.KeyAlt(CellAt(surface, "A.2", "A.4"), "F10");
            Keyed("ArrowUp");
            assert.Equal(Focused(), "table-col-menu A.4", "Up from the cell's button goes to its column's bar");
            Keyed("Enter");
            assert.Equal(Focused(), "table-col-left", "Enter opens the column's menu");
            assert.Equal(TestDom.KeyHeard(Window.Instance.Document.ActiveElement, "Escape", false), "stopped|kept", "Esc in the menu is stopped and never reaches the page");
            assert.Equal(Focused(), "table-col-menu A.4", "and goes back to the bar");
            assert.IsTrue(surface.NextSibling.NextSibling.As<Element>().GetAttribute("hidden") != null, "the menu closed");

            Keyed("ArrowRight");
            assert.Equal(Focused(), "table-add-col @1", "Right goes to the + between the columns");
            Keyed("Enter");
            var grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
            assert.Equal(grid.Cols.Count + " " + grid.Cols[0] + " " + grid.Cols[2], "3 A.4 A.5", "Enter on it inserts a column there");
            assert.Equal(Focused(), "table-add-col @1", "and the focus stays on it");

            Keyed("End");
            assert.Equal(Focused(), "table-add-col @3", "End goes to the last +");
            assert.IsTrue(Keyed(" "), "Space is stopped");
            grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
            assert.Equal(grid.Cols.Count + " " + grid.Cols[2], "4 A.5", "and appends a column");
            Keyed("Home");
            Keyed("ArrowLeft");
            assert.Equal(Focused(), "table-menu", "Home, then Left, reach the corner");

            Keyed("Escape");
            assert.Equal(CaretAt(), "A.2/A.4@2", "Esc puts the caret back in its cell, where it was");
            assert.IsTrue(Window.Instance.Document.ActiveElement == CellAt(surface, "A.2", "A.4"), "with the focus");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The same review: merge and split had no key. Enter on the cell's button opens its menu
        // with Merge right focused, Enter merges and the focus comes back to the cell's button;
        // End and Enter split it again. Fails if the cell's menu is unreachable or acts elsewhere.
        [Test]
        public static void The_keys_merge_and_split_the_caret_cell(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "a");

            TestDom.KeyAlt(CellAt(surface, "A.2", "A.4"), "F10");
            Keyed("Enter");
            assert.Equal(Focused(), "table-merge-right", "Enter on the cell's button opens its menu");
            Keyed("Enter");
            assert.Equal(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).Right(0, 0), 2, "Enter merges the cell with the one on its right");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]").Length, 3, "drawn as one cell");
            assert.Equal(Focused(), "table-cell-menu A.2/A.4", "and the focus is back on the cell's button");

            Keyed("Enter");
            Keyed("End");
            assert.Equal(Focused(), "table-split", "End goes to the menu's last item");
            Keyed(" ");
            assert.Equal(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).Right(0, 0), 1, "Space splits the cell again");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]").Length, 4, "drawn as two cells");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            Keyed("Escape");
            stage.Clear();
        }

        // A keydown of key at the focused element, as the keyboard sends it. True when stopped.
        private static bool Keyed(string key)
        {
            return TestDom.Key(Window.Instance.Document.ActiveElement, key, false);
        }

        // The focused element: its data-test, then its row/col, part or + place.
        private static string Focused()
        {
            var active = Window.Instance.Document.ActiveElement;
            var text = active.GetAttribute("data-test") ?? active.TagName;
            var row = active.GetAttribute("data-row");
            var col = active.GetAttribute("data-col");
            var at = active.GetAttribute("data-at");
            if (row != null && col != null) return text + " " + row + "/" + col;
            if (row != null || col != null) return text + " " + (row ?? col);
            return at != null ? text + " @" + at : text;
        }

        // Lead ruling 2-3c: two seats that each delete one of the last two rows leave a table with
        // no row. It still draws, as a small box with no cell, which a press picks and Delete
        // removes, and nothing throws.
        // Fails if Grid draws that table with no size or throws on a grid with no row.
        [Test]
        public static void A_table_left_with_no_row_draws_a_box_that_a_press_picks_and_delete_removes(Assert assert)
        {
            var relay = new Relay("Hello", 2);
            var a = relay.Seats[0];
            a.Select(Sel.Caret(Doc.Body, 6));
            a.Execute(Commands.Table(2, 2));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(a);

            a.Execute(Commands.DeleteRow("b/A.1", "A.2"));
            relay.Seats[1].Execute(Commands.DeleteRow("b/A.1", "A.3"));
            relay.Drain();
            var box = DomShims.Rect(surface.QuerySelector("[data-test=table]"));
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]").Length + " " + (box.Width > 4 && box.Height > 4).ToString(), "0 true", "no cell is left, and the table is a box with a size");

            assert.IsTrue(TestDom.Press(surface.QuerySelector("[data-test=object]")), "a press on it is stopped");
            assert.Equal(a.Selection.From + ".." + a.Selection.To, "7..8", "and picks it");
            TestDom.Fire(surface, "beforeinput", "deleteContentForward", null);
            relay.Drain();
            assert.IsTrue(surface.QuerySelector("[data-test=table]") == null && relay.Verdict() == null, "Delete removes it in both seats");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review: a drag between two star columns whose new share the size rules refuse
        // (more than six characters) stored 1* for it. Two 999999* columns make any drag to the
        // right a seven-digit share. Fails if the drag stores anything: both keep their sizes.
        [Test]
        public static void A_dragged_share_the_size_rules_refuse_keeps_the_old_sizes(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            seat.Execute(Commands.Prop("b/A.1", "A.4", TableGrid.SizeKey, "999999*"));
            seat.Execute(Commands.Prop("b/A.1", "A.5", TableGrid.SizeKey, "999999*"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Caret(CellAt(surface, "A.2", "A.4"), 0);
            Later(assert, stage, () =>
            {
                var depth = seat.UndoDepth;
                var handle = Tool(surface, "[data-test=table-col-resize][data-col=\"A.4\"]");
                var at = DomShims.Rect(handle);
                TestDom.Pointer(handle, "pointerdown", at.Left + 4, at.Top + 4);
                TestDom.Pointer(handle, "pointermove", at.Left + 24, at.Top + 4);
                TestDom.Pointer(handle, "pointerup", at.Left + 24, at.Top + 4);
                var grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
                assert.Equal(grid.ColSizes[0] + " " + grid.ColSizes[1], "999999* 999999*", "both columns keep their shares");
                assert.Equal(seat.UndoDepth, depth, "and the drag made no edit");
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            });
        }

        // A drag between two equal star columns splits their total share anew, written as a number
        // joined to "*" (TableTools.Share). Moving the border by an eighth of the pair's width, in a
        // 640 px host, makes 1* 1* into 1.25* 0.75*, and one Undo gives both 1* back. Fails if the
        // split is refused, rounded to whole shares, or written as anything but the number.
        [Test]
        public static void A_drag_between_two_equal_shares_splits_them_by_its_fraction_and_one_undo_restores_them(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            seat.Execute(Commands.Prop("b/A.1", "A.4", TableGrid.SizeKey, "1*"));
            seat.Execute(Commands.Prop("b/A.1", "A.5", TableGrid.SizeKey, "1*"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Style.Width = "640px";
            TestDom.Caret(CellAt(surface, "A.2", "A.4"), 0);
            Later(assert, stage, () =>
            {
                // The pair's edges as the tools measured them: each column + button is centred on one.
                var left = Middle(Tool(surface, "[data-test=table-add-col][data-at=\"0\"]"));
                var split = Middle(Tool(surface, "[data-test=table-add-col][data-at=\"1\"]"));
                var right = Middle(Tool(surface, "[data-test=table-add-col][data-at=\"2\"]"));
                var move = Math.Round((right - left) * 5 / 8 - (split - left));
                var handle = Tool(surface, "[data-test=table-col-resize][data-col=\"A.4\"]");
                var at = DomShims.Rect(handle);
                TestDom.Pointer(handle, "pointerdown", at.Left + 4, at.Top + 4);
                TestDom.Pointer(handle, "pointermove", at.Left + 4 + move, at.Top + 4);
                TestDom.Pointer(handle, "pointerup", at.Left + 4 + move, at.Top + 4);
                var grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
                assert.Equal(grid.ColSizes[0] + " " + grid.ColSizes[1], "1.25* 0.75*", "an eighth of the pair moves a quarter share across");

                seat.Undo();
                grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
                assert.Equal(grid.ColSizes[0] + " " + grid.ColSizes[1], "1* 1*", "one Undo restores both shares");
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            });
        }

        // The size number in a part's menu (ApplyTyped): PR #229 review asked for its bounds and
        // whether a blank share is 1*. It is refused, with the status any bad number gets; so are
        // 0 and 10000 px, and 9999 px is taken. Fails if a blank share stores 1*, or if a number
        // outside 1 to 9999 px is stored.
        [Test]
        public static void The_menu_number_refuses_a_blank_share_and_px_outside_1_to_9999(Assert assert)
        {
            var refused = "A size is a whole number of px (1 to 9999) or a share above 0";
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            seat.Execute(Commands.Prop("b/A.1", "A.5", TableGrid.SizeKey, "2*"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Caret(CellAt(surface, "A.2", "A.4"), 0);
            Later(assert, stage, () =>
            {
                TestDom.Click(Tool(surface, "[data-test=table-col-menu][data-col=\"A.5\"]"));
                var input = (InputElement)Tool(surface, "[data-test=table-size-value]");
                input.Value = "  ";
                assert.IsTrue(TestDom.Key(input, "Enter", false), "Enter in the number is the menu's");
                assert.Equal(seat.Status, refused, "a blank share is refused with the size status");
                assert.Equal(TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[1], "2*", "and the share stays");

                TestDom.Click(Tool(surface, "[data-test=table-col-menu][data-col=\"A.4\"]"));
                var stored = "";
                foreach (var typed in new[] { "0", "10000", "9999" })
                {
                    seat.Status = "";
                    input = (InputElement)Tool(surface, "[data-test=table-size-value]");
                    input.Value = typed;
                    TestDom.Key(input, "Enter", false);
                    stored += typed + "=" + (seat.Status == refused ? "refused" : TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).ColSizes[0] ?? "auto") + " ";
                }

                assert.Equal(stored, "0=refused 10000=refused 9999=9999px ", "an auto column's px: 0 and 10000 refused, 9999 taken");
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            });
        }

        // PR #229 review: the menu's Fixed for a table's height measures the table and stores its
        // px, which had no test of its bounds. Two 9999 px rows draw a table near 20000 px tall:
        // Fixed stores 9999px, the largest a size may be. Fails if the measured height is stored
        // as is (a size the format reads back as auto).
        [Test]
        public static void Fixed_height_in_the_table_menu_stays_within_9999px(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            seat.Execute(Commands.Prop("b/A.1", "A.2", TableGrid.SizeKey, "9999px"));
            seat.Execute(Commands.Prop("b/A.1", "A.3", TableGrid.SizeKey, "9999px"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Caret(CellAt(surface, "A.2", "A.4"), 0);
            Later(assert, stage, () =>
            {
                var drawn = DomShims.Rect(surface.QuerySelector("[data-test=table]")).Height;
                assert.IsTrue(drawn > 9999, "the table is drawn taller than 9999 px: " + drawn);
                TestDom.Click(Tool(surface, "[data-test=table-menu]"));
                TestDom.Click(Tool(surface, "[data-test=table-size-px]"));
                assert.Equal(seat.Doc.Open(Doc.Body).Items[7].Props.Get(TableGrid.HeightKey), "9999px", "Fixed stores the largest height a size may be");
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            });
        }

        // PR #229 review: a cut of a populated table had no browser test that a paste brings it
        // back. The cut's clipboard html, pasted where the table was, rebuilds it with every
        // cell's text. Fails if the cut is left to the browser, keeps the table, or if the paste
        // loses a cell.
        [Test]
        public static void A_cut_table_pasted_back_has_its_cells(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            seat.Html = new Html(DomMarkup.Parse, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "a");
            Typed(CellAt(surface, "A.2", "A.5"), "b");
            Typed(CellAt(surface, "A.3", "A.4"), "c");
            Typed(CellAt(surface, "A.3", "A.5"), "d");

            var drawn = surface.QuerySelector("[data-test=object]");
            var at = 0;
            for (var before = drawn.PreviousSibling; before != null; before = before.PreviousSibling) at++;
            surface.Focus();
            TestDom.Span(drawn.ParentNode, at, drawn.ParentNode, at + 1);
            var clip = TestDom.Clip(surface, "cut");
            assert.Equal(clip.Substring(0, 8), "stopped|", "the cut is the editor's");
            assert.IsTrue(surface.QuerySelector("[data-test=table]") == null && TableId(seat) == null, "and takes the table");

            var html = clip.Substring(8, clip.IndexOf("|", 8) - 8);
            var plain = clip.Substring(clip.IndexOf("|", 8) + 1);
            assert.IsTrue(TestDom.PasteHtml(surface, html, plain), "the paste is the editor's");
            var table = TableId(seat);
            assert.IsTrue(table != null, "the paste puts a table back");
            var grid = TableGrid.Of(seat.Doc, Doc.Body + "/" + table, seat.Specs);
            var text = "";
            for (var r = 0; r < grid.Rows.Count; r++)
            {
                if (r > 0) text += " / ";
                for (var c = 0; c < grid.Cols.Count; c++) text += (c > 0 ? "|" : "") + grid.Text(r, c);
            }

            assert.Equal(text, "a|b / c|d", "with every cell's text");
            assert.IsTrue(surface.QuerySelectorAll("[data-test=cell]").Length == 4, "drawn with its four cells");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The id of the body's shown table, or null.
        private static string TableId(Session seat)
        {
            var items = seat.Doc.Open(Doc.Body).Items;
            for (var i = 0; i < items.Count; i++) if (items[i].Kind == ItemKind.Object && items[i].Type == TableGrid.Type && !seat.Specs.IsHidden(items[i].Props)) return items[i].Id;
            return null;
        }

        // PR #229 review: a row or column id holding a quote (a loaded document's ids are any
        // text) broke the tools' selectors: the bars, the menu's place and the cell the keys came
        // from. A seat whose name holds a quote and a backslash makes such ids. The keys walk
        // from the cell to its row's bar, open its menu, and Esc twice puts the caret back in the
        // cell. Fails if any of those selectors is built unescaped (the query throws).
        [Test]
        public static void The_table_tools_work_on_rows_and_columns_whose_ids_hold_a_quote(Assert assert)
        {
            var seat = new Session("Q\"\\", "u", new Doc(), 0, Editor.Core.Specs.SpecTable.Standard());
            seat.Execute(Commands.Type("Hi"));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var cell = surface.QuerySelector("[data-test=cell]");
            assert.IsTrue(cell.GetAttribute("data-row").IndexOf("Q\"\\.") == 0, "the row ids hold a quote and a backslash: " + cell.GetAttribute("data-row"));
            DomShims.FocusStill(cell);
            TestDom.Caret(cell.FirstChild, 0);

            assert.IsTrue(TestDom.KeyAlt(cell, "F10"), "Alt+F10 in the cell is stopped");
            assert.Equal(Focused(), "table-cell-menu " + cell.GetAttribute("data-row") + "/" + cell.GetAttribute("data-col"), "and focuses the cell's button");
            assert.IsTrue(Keyed("ArrowLeft"), "Left is stopped");
            assert.Equal(Focused(), "table-row-menu " + cell.GetAttribute("data-row"), "and goes to its row's bar");
            assert.IsTrue(Keyed("Enter"), "Enter opens the row's menu");
            assert.Equal(Focused(), "table-row-above", "its first item focused");
            assert.IsTrue(surface.NextSibling.NextSibling.As<Element>().GetAttribute("hidden") == null, "the menu is shown");
            Keyed("Escape");
            assert.Equal(Focused(), "table-row-menu " + cell.GetAttribute("data-row"), "Esc in the menu goes back to the bar");
            Keyed("Escape");
            assert.IsTrue(Window.Instance.Document.ActiveElement == surface.QuerySelector("[data-test=cell]"), "Esc in the tools puts the focus back in the cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The seat's rows, columns and struck ids, each list by spaces.
        private static string Shape(Session seat)
        {
            var grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
            var lists = new[] { grid.Rows, grid.Cols, grid.Struck };
            var text = "";
            for (var l = 0; l < lists.Length; l++)
            {
                text += l == 0 ? "" : l == 1 ? " / " : " / struck";
                for (var i = 0; i < lists[l].Count; i++) text += (i > 0 || l == 2 ? " " : "") + lists[l][i];
            }

            return text;
        }

        // The seat's grid as cell texts, row by row, "|" between cells and " / " between rows.
        // PR #229 review: a selection from the body into a table cell has no one host, so the
        // router read nothing and Ctrl+B, typing, cut and the toolbar acted on the last body range
        // the session held. Now an action first clamps it to its anchor's host (EditorView.Clamp):
        // from the body, to the table's far edge; from a cell, to a caret at its anchor. Fails if
        // Ctrl+B bolds the stale range, does not bold the body text the selection covers, or if a
        // selection out of a cell does anything but leave a caret in that cell.
        [Test]
        public static void A_selection_from_the_body_into_a_cell_is_clamped_to_the_body_before_a_command(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var body = seat.Doc.Open(Doc.Body);
            var island = -1;
            for (var i = 0; i < body.Items.Count; i++) if (body.Items[i].Kind == ItemKind.Object) island = i;

            // The session last held "He"; the browser now holds "llo" through to a cell.
            seat.Select(new Sel(new Pos(Doc.Body, 1, Bias.Before), new Pos(Doc.Body, 3, Bias.Before)));
            var cell = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(cell);
            TestDom.Span(surface.FirstChild.FirstChild.FirstChild, 2, cell.FirstChild, 0);
            assert.IsTrue(TestDom.KeyCtrl(cell, "b"), "Ctrl+B is the editor's");
            assert.Equal(Bolds(body, 1, 6), "..bbb", "the body text the selection covers is bold, and the stale \"He\" is not");
            assert.Equal(seat.Selection.Path + "@" + seat.Selection.Anchor.Offset + "-" + seat.Selection.Head.Offset, "b@3-" + (island + 1), "the selection runs from its anchor to past the table");
            assert.IsTrue(Caret() == null, "the browser shows it in the body, not in a cell");

            // From a cell out into the body: a caret at the anchor, in the cell.
            cell = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(cell);
            TestDom.Span(cell.FirstChild, 0, surface.FirstChild.FirstChild.FirstChild, 1);
            assert.IsTrue(TestDom.KeyCtrl(cell, "i"), "Ctrl+I is the editor's");
            assert.Equal(seat.Selection.Path, "b/A.1/A.2/A.5", "the selection is the cell's");
            assert.IsTrue(seat.Selection.Anchor.Offset == seat.Selection.Head.Offset, "a caret at its anchor");
            assert.Equal(Italics(body), 0, "no body text turned italic");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review: a cell's keys had only a Ctrl+Z test. A cell is an editing host as the
        // body is, so Ctrl+B bolds the cell's selected text, Ctrl+Z takes it back and Ctrl+Y brings
        // it again, each stopped. Fails if any of them is left to the browser or acts elsewhere.
        [Test]
        public static void Ctrl_B_Z_and_Y_in_a_cell_bold_undo_and_redo_the_cells_text(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.5"), "ab");
            var flow = seat.Doc.Open("b/A.1/A.2/A.5");

            var cell = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(cell);
            var text = cell.FirstChild.FirstChild.NodeType == ElementType.Text ? cell.FirstChild.FirstChild : cell.FirstChild.FirstChild.FirstChild;
            TestDom.Span(text, 0, text, 2);
            assert.IsTrue(TestDom.KeyCtrl(cell, "b"), "Ctrl+B in a cell is the editor's");
            assert.Equal(Bolds(flow, 1, 3), "bb", "the cell's text is bold");
            assert.IsTrue(TestDom.KeyCtrl(CellAt(surface, "A.2", "A.5"), "z"), "Ctrl+Z in a cell is the editor's");
            assert.Equal(Bolds(flow, 1, 3), "..", "undo takes the bold back");
            assert.IsTrue(TestDom.KeyCtrl(CellAt(surface, "A.2", "A.5"), "y"), "Ctrl+Y in a cell is the editor's");
            assert.Equal(Bolds(flow, 1, 3), "bb", "redo brings it again");
            assert.Equal(Bolds(seat.Doc.Open(Doc.Body), 1, 6), ".....", "the body is untouched");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review asked whether a drag from one cell into another should become a caret.
        // It should: each cell is its own flow, and no command acts across two (a block of cells
        // is not a selection the editor has), so the clamp leaves a caret at the anchor, as for
        // a drag out of a cell into the body. Fails if Ctrl+B bolds text in either cell, or if the
        // selection is anything but a caret in the anchor's cell.
        [Test]
        public static void A_selection_from_one_cell_into_another_becomes_a_caret_at_its_anchor(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "ab");
            Typed(CellAt(surface, "A.2", "A.5"), "cd");

            var from = CellAt(surface, "A.2", "A.4");
            var to = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(from);
            TestDom.Span(TextIn(from), 1, TextIn(to), 1);
            assert.IsTrue(TestDom.KeyCtrl(from, "b"), "Ctrl+B is the editor's");
            assert.Equal(Bolds(seat.Doc.Open("b/A.1/A.2/A.4"), 1, 3) + " " + Bolds(seat.Doc.Open("b/A.1/A.2/A.5"), 1, 3), ".. ..", "no text in either cell turned bold");
            assert.Equal(seat.Selection.Path + "@" + seat.Selection.Anchor.Offset + "-" + seat.Selection.Head.Offset, "b/A.1/A.2/A.4@2-2", "a caret at the anchor, in its cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The text node of a cell's first paragraph, inside its run when it has one.
        private static Node TextIn(Element cell)
        {
            var first = cell.FirstChild.FirstChild;
            return first.NodeType == ElementType.Text ? first : first.FirstChild;
        }

        // Items from..to-1 of a flow: b for a bold one, else a dot.
        private static string Bolds(Flow flow, int from, int to)
        {
            var bolds = "";
            for (var i = from; i < to; i++) bolds += flow.Items[i].Props.Get("bold") != null ? "b" : ".";
            return bolds;
        }

        private static int Italics(Flow flow)
        {
            var count = 0;
            for (var i = 0; i < flow.Items.Count; i++) if (flow.Items[i].Props.Get("italic") != null) count++;
            return count;
        }

        private static string Grid(Session seat)
        {
            var grid = TableGrid.Of(seat.Doc, "b/A.1", seat.Specs);
            var text = "";
            for (var r = 0; r < grid.Rows.Count; r++)
            {
                if (r > 0) text += " / ";
                for (var c = 0; c < grid.Cols.Count; c++) text += (c > 0 ? "|" : "") + grid.Text(r, c);
            }

            return text;
        }

        private static Element CellAt(Element surface, string row, string col)
        {
            return surface.QuerySelector("[data-test=cell][data-row=\"" + row + "\"][data-col=\"" + col + "\"]");
        }

        // What the browser does as keys type in a cell's first paragraph: its text becomes text,
        // the caret goes after it, and an input follows.
        private static void Typed(Element cell, string text)
        {
            DomShims.FocusStill(cell);
            var paragraph = cell.FirstChild.As<Element>();
            paragraph.TextContent = text;
            TestDom.Move(paragraph.FirstChild, text.Length);
            TestDom.Fire(paragraph, "input", "insertText", null);
        }

        // The cell the browser's caret is in.
        private static Element Caret()
        {
            var node = DomShims.Selection().FocusNode;
            var element = node == null ? null : node.NodeType == ElementType.Element ? node.As<Element>() : node.ParentNode.As<Element>();
            return element == null ? null : element.Closest("[data-test=cell]");
        }

        // Where the browser's caret is: "row/col@offset" in a cell, else "none".
        private static string CaretAt()
        {
            var cell = Caret();
            if (cell == null) return "none";
            var selection = DomShims.Selection();
            return cell.GetAttribute("data-row") + "/" + cell.GetAttribute("data-col") + "@" + EditorView.CellOffset(cell, selection.FocusNode, selection.FocusOffset);
        }

        // The tools draw after the caret's selectionchange, once the browser is idle. The test
        // ends however act does, and its editors leave the page.
        private static void Later(Assert assert, Stage stage, Action act)
        {
            var done = assert.Async(1);
            System.Web.Globals.SetTimeout(() =>
            {
                try
                {
                    act();
                }
                catch (Exception error)
                {
                    assert.IsTrue(false, "the step threw: " + error.Message);
                }
                finally
                {
                    stage.Clear();
                    done();
                }
            }, 20);
        }

        // The x of an element's middle.
        private static double Middle(Element element)
        {
            var box = DomShims.Rect(element);
            return (box.Left + box.Right) / 2;
        }

        // In this editor's tools or their menu: they come right after its host (TableTools).
        private static Element Tool(Element surface, string selector)
        {
            var layer = surface.NextSibling.As<Element>();
            var menu = layer.NextSibling.As<Element>();
            return layer.QuerySelector(selector) ?? menu.QuerySelector(selector);
        }

        // Lead ruling: a letter typed right after a table alone in its
        // paragraph is the editor's, not the browser's, so Commands.Type can give it a paragraph
        // of its own. Fails if IsNative leaves that key to the browser.
        [Test]
        public static void A_letter_typed_right_after_a_table_goes_into_a_paragraph_of_its_own(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.ChildNodes[1], 1);

            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "insertText", "x"), "the key is stopped: the editor types it");
            assert.Equal(surface.ChildNodes.Length, 3, "three paragraphs: Hello, the table, the new one");
            assert.Equal(surface.ChildNodes[2].TextContent, "x", "x is in the new paragraph");

            // And right before it (lead ruling on the re-test): the new paragraph goes above the table.
            TestDom.Caret(surface.ChildNodes[1], 0);
            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "insertText", "y"), "a key right before the table is stopped too");
            assert.Equal(surface.ChildNodes.Length, 4, "four paragraphs: Hello, y, the table, x");
            assert.Equal(surface.ChildNodes[1].TextContent, "y", "y is in a new paragraph above the table");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review question: does a paste during a composition in a cell see the composed
        // text? The paste ends the composition first by blurring the cell, and the browser commits
        // it on that blur; but the surface's blur listener never hears a cell's blur, so the router
        // leaned on compositionend alone. With none (as here: no IME, so the blur fires none), the
        // seat went on holding and the paste missed the composed letter. Now the router ends the
        // composition itself. Fails if the seat still holds, or the paste lands before the "x".
        [Test]
        public static void A_paste_during_a_composition_in_a_cell_comes_after_the_composed_text(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "ab");

            var cell = CellAt(surface, "A.2", "A.4");
            TestDom.Compose(cell, "compositionstart", "");
            var text = cell.QuerySelector("span").FirstChild;
            text.TextContent = "abx";
            TestDom.Move(text, 3);
            assert.IsTrue(TestDom.Paste(cell, "P"), "the paste is the editor's");
            assert.IsFalse(seat.Hold, "the paste ended the composition");
            assert.Equal(Grid(seat), "abxP| / |", "the composed x is in, and the paste after it");
            assert.Equal(CaretAt(), "A.2/A.4@4", "the caret is after the paste");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at CellInput.cs:97): Backspace and Delete in a cell had no test. A
        // cell is an editing host as the body is: inside a paragraph the browser deletes and the
        // text is read back; at a paragraph's edge inside the cell the editor joins the two; at the
        // cell's first or last unit the key is stopped and changes nothing, so it never takes text
        // of the neighbouring cell or the body. Fails if a key at a cell's edge is left to the
        // browser, crosses the cell, or moves the caret out of it, or a delete inside is lost.
        [Test]
        public static void Backspace_and_Delete_in_a_cell_delete_inside_it_and_stop_at_its_edges(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "ab");
            Typed(CellAt(surface, "A.2", "A.5"), "cd");

            // Inside a paragraph: the browser's, read back.
            var cell = CellAt(surface, "A.2", "A.4");
            DomShims.FocusStill(cell);
            TestDom.Move(TextIn(cell), 1);
            assert.IsFalse(TestDom.Fire(cell, "beforeinput", "deleteContentBackward", null), "Backspace inside the cell's text is the browser's");
            Deleted(cell, "b", 0, "deleteContentBackward");
            cell = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(cell);
            TestDom.Move(TextIn(cell), 0);
            assert.IsFalse(TestDom.Fire(cell, "beforeinput", "deleteContentForward", null), "so is Delete");
            Deleted(cell, "d", 0, "deleteContentForward");
            assert.Equal(Grid(seat), "b|d / |", "each delete took one letter of its own cell");

            // At the cell's start and end: stopped, and nothing changes.
            var depth = seat.UndoDepth;
            cell = CellAt(surface, "A.2", "A.5");
            DomShims.FocusStill(cell);
            TestDom.Move(TextIn(cell), 0);
            assert.IsTrue(TestDom.Fire(cell, "beforeinput", "deleteContentBackward", null), "Backspace at a cell's start is stopped");
            assert.Equal(CaretAt(), "A.2/A.5@0", "the caret stays at the cell's start");
            cell = CellAt(surface, "A.2", "A.4");
            DomShims.FocusStill(cell);
            TestDom.Move(TextIn(cell), 1);
            assert.IsTrue(TestDom.Fire(cell, "beforeinput", "deleteContentForward", null), "Delete at a cell's end is stopped");
            assert.Equal(CaretAt(), "A.2/A.4@1", "the caret stays at the cell's end");
            assert.Equal(Grid(seat), "b|d / |", "neither key took text of the next cell");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello", "nor of the body");
            assert.Equal(seat.UndoDepth, depth, "and neither made an edit");

            // Between two paragraphs of one cell: the editor's join, inside the cell.
            TestDom.Move(TextIn(CellAt(surface, "A.2", "A.4")), 1);
            assert.IsTrue(TestDom.Fire(CellAt(surface, "A.2", "A.4"), "beforeinput", "insertParagraph", null), "Enter is stopped");
            assert.Equal(Grid(seat), "b" + ParaText.Line + "|d / |", "and starts a second paragraph in the cell");
            assert.IsTrue(TestDom.Fire(CellAt(surface, "A.2", "A.4"), "beforeinput", "deleteContentBackward", null), "Backspace at that paragraph's start is stopped");
            assert.Equal(Grid(seat), "b|d / |", "and joins the two paragraphs of the cell");
            assert.Equal(CaretAt(), "A.2/A.4@1", "the caret is where they joined");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at CellInput.cs:97): a composition in a cell that ends by its own
        // compositionend, with nothing after it, commits its text once: one edit, one batch, one
        // undo step, the caret after it. A blur and a second compositionend after it change
        // nothing. Fails if the commit is lost, made twice (the text doubled, two batches or two
        // undo steps), or leaves the seat holding.
        [Test]
        public static void A_compositionend_in_a_cell_commits_its_text_exactly_once(Assert assert)
        {
            var relay = new Relay("Hello", 1);
            var seat = relay.Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "ab");
            seat.EndStep();

            // Acked, so the seat has nothing in flight and sends its next batch at once.
            relay.Drain();
            var depth = seat.UndoDepth;
            var sent = 0;
            Action<Batch> count = batch => sent++;
            seat.Outgoing += count;

            var cell = CellAt(surface, "A.2", "A.4");
            TestDom.Compose(cell, "compositionstart", "");
            assert.IsTrue(seat.Hold, "the composition holds");
            var text = TextIn(cell);
            text.TextContent = "abx";
            TestDom.Move(text, 3);
            TestDom.Compose(cell, "compositionend", "x");
            assert.IsFalse(seat.Hold, "compositionend ends it");
            assert.Equal(Grid(seat), "abx| / |", "the composed text is in the cell, once");
            assert.Equal(sent + " " + (seat.UndoDepth - depth), "1 1", "as one batch and one undo step");
            assert.Equal(CaretAt(), "A.2/A.4@3", "the caret is after it");

            TestDom.Blur(CellAt(surface, "A.2", "A.4"));
            TestDom.Compose(CellAt(surface, "A.2", "A.4"), "compositionend", "x");
            seat.Outgoing -= count;
            assert.Equal(Grid(seat), "abx| / |", "a blur and a second compositionend after it change nothing");
            assert.Equal(sent + " " + (seat.UndoDepth - depth), "1 1", "and send nothing more");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // What the browser does as it deletes a letter in a cell's first paragraph: the text
        // becomes text, the caret goes to at, and an input follows.
        private static void Deleted(Element cell, string text, int at, string inputType)
        {
            var node = TextIn(cell);
            node.TextContent = text;
            TestDom.Move(node, at);
            TestDom.Fire(cell, "input", inputType, null);
        }

        // PR #229 review (thread at IslandEditor.cs:197): Enter in a cell after a picked object
        // jumped to that object's first cell, as the stale pick was read and not the caret. Esc in a
        // cell picks the table; then a click puts the caret in another cell, and Enter comes before
        // the click's selectionchange. Fails if the popover keys open the picked table (the caret
        // jumps to the first cell and the key is swallowed).
        [Test]
        public static void Enter_in_a_cell_after_Esc_picked_the_table_stays_in_that_cell(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Typed(CellAt(surface, "A.2", "A.4"), "a");
            assert.IsTrue(TestDom.Key(Caret(), "Escape", false), "Esc in the cell is stopped");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "7..8", "and picks the table");

            var other = CellAt(surface, "A.3", "A.5");
            DomShims.FocusStill(other);
            TestDom.Move(other.FirstChild, 0);
            assert.IsFalse(TestDom.Key(other.FirstChild.As<Element>(), "Enter", false), "Enter in the other cell is not the popover's");
            assert.Equal(CaretAt(), "A.3/A.5@0", "the caret stays in that cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Lead note on the 7c run: struck text in a cell was drawn plain (since slice 6, as the
        // cell's text). A delete of "ab" in a cell meets typing inside it, so "aZb" is struck: the
        // cell draws it as the body does, in a del. Fails if Grid draws a cell's text plain.
        [Test]
        public static void Struck_text_in_a_cell_is_drawn_in_a_del_as_in_the_body(Assert assert)
        {
            var relay = new Relay("Hello", 2);
            var seat = relay.Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            relay.Drain();
            var table = Doc.Body + "/" + seat.Doc.Open(Doc.Body).Items[7].Id;
            var grid = TableGrid.Of(seat.Doc, table, relay.Specs);
            var cell = TableGrid.Cell(table, grid.Rows[0], grid.Cols[1]);
            seat.Execute(Commands.Retext(cell, "ab"));
            relay.Drain();
            seat.Execute(Commands.Retext(cell, ""));
            relay.Seats[1].Execute(Commands.Retext(cell, "aZb"));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(relay.Seats[1]);

            assert.Equal(surface.QuerySelectorAll("[data-test=cell]")[1].As<Element>().InnerHTML, "<p><del data-test=\"struck\">aZb</del></p>", "the struck text is drawn in a del, in the cell's paragraph");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Rich cells (m5): a cell holds what the body holds. An object made in a cell is drawn as
        // an island in that cell's paragraph, and a press on it picks it in the cell's flow, as one
        // in the body is picked. Fails if a cell draws only its text (Render without islands), or
        // if Pick leaves every press in a cell to the browser or picks in the body.
        [Test]
        public static void An_object_in_a_cell_is_drawn_there_and_a_press_picks_it_in_the_cells_flow(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var cell = TableGrid.Cell("b/A.1", "A.2", "A.4");
            seat.Execute(Commands.Retext(cell, "x"));
            seat.Select(Sel.Caret(cell, seat.Doc.Open(cell).Items.Count));
            seat.Execute(Commands.Object("note", "n1"));
            var stage = new Stage();
            var surface = stage.Mount(seat);

            var island = CellAt(surface, "A.2", "A.4").QuerySelector("[data-test=object][data-type=note]");
            assert.IsTrue(island != null, "the note is drawn in its cell");
            assert.Equal(island == null ? "" : island.GetAttribute("data-text"), "n1", "with its text");
            assert.IsTrue(island != null && TestDom.Press(island), "a press on it is stopped");
            assert.Equal(seat.Selection.Path + " " + (seat.Selection.To - seat.Selection.From), cell + " 1", "and picks it in the cell's flow");
            assert.IsTrue(island != null && island.GetAttribute("data-picked") != null, "it is marked picked");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Review F-004: deleting the row under an open popover (on an object in a cell) hides the row, not the object,
        // so the popover's next redraw measured an island no longer drawn and threw. It closes, and another seat's
        // delete sets IslandEditor.Deleted. Fails if OnChanged shows a popover whose island is not drawn.
        [Test]
        public static void Deleting_the_row_under_an_open_popover_closes_it(Assert assert)
        {
            var relay = new Relay("Hello", 2);
            var a = relay.Seats[0];
            var b = relay.Seats[1];
            a.Select(Sel.Caret(Doc.Body, 6));
            a.Execute(Commands.Table(2, 2));
            var cell = TableGrid.Cell("b/A.1", "A.2", "A.4");
            a.Execute(Commands.Retext(cell, "x"));
            a.Select(Sel.Caret(cell, a.Doc.Open(cell).Items.Count));
            a.Execute(Commands.Object("note", "n1"));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(a);
            var document = Window.Instance.Document;

            TestDom.Click(CellAt(surface, "A.2", "A.4").QuerySelector("[data-test=object][data-type=note]"));
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") != null, "a click opens the popover on the note in the cell");
            b.Execute(Commands.DeleteRow("b/A.1", "A.2"));
            string thrown = null;
            try
            {
                relay.Drain();
            }
            catch (Exception error)
            {
                thrown = error.Message;
            }

            assert.Equal(thrown, null, "the delete reaches the seat without an error");
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") == null, "deleting its row closes the popover");
            assert.Equal(a.Status, IslandEditor.Deleted, "and the seat says why");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Rich cells (m5): Tab in a table nested in a cell walks that table's cells, and Tab in its
        // last cell adds a row to it, not to the outer table. Fails if a nested cell's path is read
        // as the body's table (TablePath, ShowCell) or if Tab acts on the outer grid.
        [Test]
        public static void Tab_walks_a_table_nested_in_a_cell_and_adds_a_row_to_it(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Table(2, 2));
            var cell = TableGrid.Cell("b/A.1", "A.2", "A.4");
            seat.Execute(Commands.Retext(cell, "x"));
            seat.Select(Sel.Caret(cell, seat.Doc.Open(cell).Items.Count));
            seat.Execute(Commands.Table(1, 2));
            string nested = null;
            var items = seat.Doc.Open(cell).Items;
            for (var i = 0; i < items.Count; i++) if (items[i].Type == TableGrid.Type) nested = cell + "/" + items[i].Id;
            var grid = TableGrid.Of(seat.Doc, nested, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);

            Typed(CellAt(surface, grid.Rows[0], grid.Cols[0]), "a");
            assert.IsTrue(TestDom.Key(Caret(), "Tab", false), "Tab is stopped");
            assert.Equal(CaretAt(), grid.Rows[0] + "/" + grid.Cols[1] + "@0", "Tab goes to the nested table's next cell");
            assert.IsTrue(TestDom.Key(Caret(), "Tab", false), "Tab in its last cell is stopped");
            var after = TableGrid.Of(seat.Doc, nested, seat.Specs);
            assert.Equal(after.Rows.Count + " " + TableGrid.Of(seat.Doc, "b/A.1", seat.Specs).Rows.Count, "2 2", "it adds a row to the nested table, not the outer one");
            assert.Equal(CaretAt(), after.Rows[1] + "/" + grid.Cols[0] + "@0", "and goes to its first cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }
    }
}
