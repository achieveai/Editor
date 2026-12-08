namespace Editor.UnitTests
{
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.View;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using Sunlight.Framework;
    using SunlightUnit;

    /// <summary>Slice 5 step 2: a drawn island and the popover that edits it.</summary>
    [TestFixture]
    public class IslandTests
    {
        // A drawn note holds exactly one U+200B in a light text node, which a
        // trailing slot in its shadow root shows. Chromium keeps a composition typed right after
        // the island only with that light text. It is one unit all the same: its
        // paragraph's units and every caret's trip to the DOM and back read as on an undrawn note.
        // Fails if Island() drops the U+200B or Paint the slot, or if a point in the U+200B
        // stops reading as before (0) and after (1) the island.
        [Test]
        public static void A_drawn_note_holds_one_zero_width_space_behind_a_slot_and_reads_as_one_unit(Assert assert)
        {
            // Break 0, "Hello" 1-5, the note 6, " world" 7-12, the end 13. A draws notes, B does not.
            var relay = new Relay("Hello world", 2);
            var a = relay.Seats[0];
            var b = relay.Seats[1];
            Select(a, 6, 6);
            a.Execute(Commands.Object("note", "note"));
            relay.Drain();
            var renderers = new IslandRenderers();
            renderers.Add("note", new TextRenderer(), new string[0]);
            var drawn = Surface();
            var plain = Surface();
            var drawnView = new EditorView(drawn, a, renderers);
            var plainView = new EditorView(plain, b);

            var island = drawn.QuerySelector("[data-test=object]");
            assert.Equal(island.GetAttribute("data-drawn"), "true", "the note is drawn");
            assert.Equal(island.ChildNodes.Length, 1, "it holds one light node");
            assert.IsTrue(island.FirstChild.NodeType == ElementType.Text && island.FirstChild.TextContent == "​", "a text node with one U+200B");
            assert.Equal(TestDom.ShadowLast(island), "SLOT", "its shadow root ends with the slot that shows it");

            assert.Equal(drawnView.TextOf(drawn, 0), plainView.TextOf(plain, 0), "the paragraph's units are those of an undrawn note");
            assert.Equal(drawnView.TextBefore(drawn, island.FirstChild, 0), 5, "a point at the U+200B's start is before the note");
            assert.Equal(drawnView.TextBefore(drawn, island.FirstChild, 1), 6, "a point at its end is after the note");
            assert.Equal(Trips(drawn, drawnView, a), Trips(plain, plainView, b), "every caret goes to the same DOM place and back");

            drawn.ParentNode.RemoveChild(drawn);
            plain.ParentNode.RemoveChild(plain);
        }

        // The popover's two contracts the Core facts do not pin: its inputs, one typed Retext
        // each, are one undo step; and another seat's delete of the island closes it with the
        // status IslandEditor.Deleted, which the seat's own delete does not set. Fails if an input
        // is not typed (one step per letter), or if OnChanged keeps the popover on a hidden island,
        // sets no status for another seat's delete or sets it for the seat's own delete or undo.
        [Test]
        public static void A_popover_session_is_one_undo_step_and_a_delete_elsewhere_closes_it_with_a_status(Assert assert)
        {
            var relay = new Relay("Hello world", 2);
            var a = relay.Seats[0];
            var b = relay.Seats[1];
            Select(a, 6, 6);
            a.Execute(Commands.Object("note", "note"));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(a);
            var document = Window.Instance.Document;

            TestDom.Click(surface.QuerySelector("[data-test=object]"));
            var source = (TextAreaElement)document.QuerySelector("[data-test=island-source]");
            assert.IsTrue(source != null && source.Value == "note", "a click opens the popover on the note's source");
            var depth = a.UndoDepth;
            foreach (var text in new[] { "notea", "noteab", "noteabc" })
            {
                source.Value = text;
                TestDom.Fire(source, "input", "insertText", "x");
            }

            assert.Equal(a.UndoDepth, depth + 1, "three inputs are one undo step");
            relay.Drain();

            Select(b, 6, 7);
            b.Execute(Commands.Delete);
            relay.Drain();
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") == null, "the delete closed the popover");
            assert.Equal(a.Status, IslandEditor.Deleted, "and the seat says why");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            // The seat's own delete closes it too, with no status: the seat knows what it did.
            b.Undo();
            relay.Drain();
            TestDom.Click(surface.QuerySelector("[data-test=object]"));
            Select(a, 6, 7);
            a.Execute(Commands.Delete);
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") == null, "A's own delete closed the popover");
            assert.Equal(a.Status, "", "with no status");

            // So does its own Undo of an insert.
            Select(a, 0, 0);
            a.Execute(Commands.Object("note", "new"));
            TestDom.Click(surface.QuerySelector("[data-test=object]"));
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") != null, "a click opens the popover on A's new note");
            a.Undo();
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") == null, "A's own undo of the insert closed the popover");
            assert.Equal(a.Status, "", "with no status either");

            stage.Clear();
        }

        // For the four types the demo draws (its "renderer throws" switch): a renderer that
        // throws leaves the source as text in its island, or for an image, which owns no flow, its
        // first listed prop that is set; and logs one Info line per type, not one per redraw.
        // Fails if Paint's catch rethrows or leaves the root empty, skips the prop stand-in, or
        // logs a type again on a repaint.
        [Test]
        public static void A_renderer_that_throws_leaves_its_stand_in_and_logs_one_info_line_per_type(Assert assert)
        {
            // Break 0, "Hello " 1-6, then the image, the SMILES, the equation and the note.
            var relay = new Relay("Hello ", 1);
            var a = relay.Seats[0];
            Select(a, 7, 7);
            a.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/a.png").With("alt", "logo")));
            a.Execute(Commands.Object("smiles", "CCO"));
            a.Execute(Commands.Object("math", "x^2"));
            a.Execute(Commands.Object("note", "note!"));
            var renderers = new IslandRenderers();
            foreach (var type in new[] { "note", "math", "smiles" }) renderers.Add(type, new ThrowingRenderer(), new string[0]);
            renderers.Add("image", new ThrowingRenderer(), new[] { "alt", "src", "width" });
            var sink = new CountingSink();
            Logger.AddSink(sink);
            var surface = Surface();
            var view = new EditorView(surface, a, renderers);
            view.Repaint();
            Logger.RemoveSink(sink);

            var shown = "";
            var islands = surface.QuerySelectorAll("[data-test=object]");
            for (var i = 0; i < islands.Length; i++) shown += ((Element)islands[i]).GetAttribute("data-type") + "=" + TestDom.ShadowText((Element)islands[i]) + "; ";
            assert.Equal(shown, "image=logo; smiles=CCO; math=x^2; note=note!; ", "each island shows its stand-in");
            assert.Equal(sink.Lines, "renderer image failed; renderer smiles failed; renderer math failed; renderer note failed; ", "one Info line per type, none on the repaint");

            surface.ParentNode.RemoveChild(surface);
        }

        // Defect seen in a hand run: ArrowRight twice from the end of Hello put the
        // browser's caret inside the drawn image's U+200B, which is not editable, so the next
        // letter fired no beforeinput and was lost. PR #229 review: the test set that caret by
        // hand; now ArrowRight is pressed (its keydown through the editor's handlers, then the
        // browser's own caret move) and a letter typed. Fails if a caret read inside an island
        // stays there, or if the letter does not land right after the image.
        [Test]
        public static void ArrowRight_onto_a_drawn_island_leaves_the_caret_at_its_edge_and_a_letter_follows_it(Assert assert)
        {
            // Break 0, "Hello" 1-5, a break 6, the image 7, the end 8.
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Enter);
            seat.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/a.png")));
            var renderers = new IslandRenderers();
            renderers.Add("image", new TextRenderer(), new[] { "alt", "src", "width" });
            var host = Surface();
            var control = Editor.Control.EditorControl.Mount(host, seat, renderers);
            var island = host.QuerySelector("[data-test=object]");
            host.Focus();
            TestDom.Caret(host.FirstChild.FirstChild.FirstChild, 5);

            // The first press goes to the start of the image's paragraph; the second, in Chromium,
            // into the image's U+200B (the defect).
            var selection = DomShims.Selection();
            assert.IsFalse(TestDom.Arrow(host, "ArrowRight", island.ParentNode, 0), "ArrowRight is the browser's");
            assert.Equal(seat.Selection.From.ToString(), "7", "the first press reads as before the image");
            assert.IsFalse(TestDom.Arrow(host, "ArrowRight", island.FirstChild, 1), "the second too");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "8..8", "the caret reads as after the image");
            assert.IsTrue(selection.AnchorNode == island.ParentNode && selection.AnchorOffset == 1, "the browser's caret is after the island in its paragraph, where a key types");

            assert.IsTrue(TestDom.Fire(host, "beforeinput", "insertText", "x"), "a letter beside the image alone in its paragraph is the editor's (Commands.Type)");
            var items = seat.Doc.Open(Doc.Body).Items;
            var image = -1;
            for (var i = 0; i < items.Count; i++) if (items[i].Kind == ItemKind.Object) image = i;
            var after = "";
            for (var i = image + 1; i < items.Count; i++) if (!seat.Specs.IsHidden(items[i].Props)) after += items[i].Kind == ItemKind.Char ? items[i].Text : "|";
            assert.Equal(image + " " + after, "7 |x", "the letter comes after the image, in a paragraph of its own");

            control.Unmount();
            host.ParentNode.RemoveChild(host);
        }

        // PR #229 review: a popover left open took Esc from a table cell and put the caret after
        // its island. Enter on a picked table now closes it as the caret goes into the first
        // cell, and Esc in a cell is the cell's (it picks the table) even when a popover is open.
        // Fails if the popover outlives the Enter, or if Esc in the cell moves the caret.
        [Test]
        public static void A_popover_closes_as_Enter_opens_a_table_and_Esc_in_a_cell_picks_the_table(Assert assert)
        {
            // Break 0, "Hello" 1-5, the note 6, then the table.
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Object("note", "note"));
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var document = Window.Instance.Document;
            var items = seat.Doc.Open(Doc.Body).Items;
            var table = -1;
            for (var i = 0; i < items.Count; i++) if (items[i].Kind == ItemKind.Object && items[i].Type == TableGrid.Type) table = i;
            var note = surface.QuerySelector("[data-test=object][data-type=note]");
            var drawn = surface.QuerySelector("[data-test=object][data-type=table]");

            TestDom.Click(note);
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") != null, "a click opens the note's popover");
            var paragraph = drawn.ParentNode;
            var at = 0;
            for (var before = drawn.PreviousSibling; before != null; before = before.PreviousSibling) at++;
            surface.Focus();
            TestDom.Span(paragraph, at, paragraph, at + 1);
            assert.IsTrue(TestDom.Key(surface, "Enter", false), "Enter on the picked table is the editor's");
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") == null, "and closes the note's popover");
            var tablePath = Doc.Body + "/" + items[table].Id;
            var grid = TableGrid.Of(seat.Doc, tablePath, seat.Specs);
            assert.Equal(seat.Selection.Path, TableGrid.Cell(tablePath, grid.Rows[0], grid.Cols[0]), "the caret is in the first cell");

            // A popover opened again while the caret is in the cell: Esc there picks the table.
            TestDom.Click(surface.QuerySelector("[data-test=object][data-type=note]"));
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") != null, "the popover is open again, the caret still in the cell");
            var cell = surface.QuerySelector("[data-test=cell]");
            assert.IsTrue(TestDom.Key(cell.FirstChild.As<Element>(), "Escape", false), "Esc in the cell is stopped");
            assert.Equal(seat.Selection.Path + " " + seat.Selection.From + ".." + seat.Selection.To, Doc.Body + " " + table + ".." + (table + 1), "it picks the table; the caret does not go after the note");
            assert.IsTrue(document.QuerySelector("[data-test=island-editor]") == null, "and the popover closes");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review: the note's source box sent an IME's provisional text to the other
        // seats as edits, letter by letter as it changed. Now an input inside a composition sends
        // nothing, and the composition's end sends its text once, as one typed step. Fails if a
        // composing input changes the document, or if the end does not.
        [Test]
        public static void The_source_box_sends_an_IME_composition_once_at_its_end(Assert assert)
        {
            var relay = new Relay("Hello", 2);
            var a = relay.Seats[0];
            Select(a, 6, 6);
            a.Execute(Commands.Object("note", "note"));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(a);
            var flow = Doc.Body + "/" + a.Doc.Open(Doc.Body).Items[6].Id;
            TestDom.Click(surface.QuerySelector("[data-test=object]"));
            var source = (TextAreaElement)Window.Instance.Document.QuerySelector("[data-test=island-source]");
            var depth = a.UndoDepth;

            TestDom.Compose(source, "compositionstart", "");
            source.Value = "notek";
            TestDom.ComposingInput(source, "k");
            source.Value = "noteか";
            TestDom.ComposingInput(source, "か");
            relay.Drain();
            assert.Equal(ParaText.Read(relay.Seats[1].Doc, flow, relay.Specs), "note", "nothing provisional reached the other seat");
            assert.Equal(a.UndoDepth, depth, "nor the seat's own document");

            TestDom.Compose(source, "compositionend", "か");
            relay.Drain();
            assert.Equal(ParaText.Read(relay.Seats[1].Doc, flow, relay.Specs), "noteか", "the composition's end sends its text");
            assert.Equal(a.UndoDepth, depth + 1, "as one step");
            assert.IsTrue(relay.Verdict() == null, "the seats agree");

            stage.Clear();
        }

        // PR #229 review: another seat's edit of the note rewrote the source box while an IME
        // composed in it, which wipes the IME's provisional text; and Esc there, which gives up the
        // composition, closed the popover. Now the seat holds other seats' ops while the box
        // composes, the box is left alone, and Esc is the IME's. At the end the composed text goes
        // in, the held edit comes in over it, and the box shows both. Fails if the box changes
        // during the composition, Esc closes the popover, or either edit is lost.
        [Test]
        public static void A_peer_edit_waits_while_the_source_box_composes_and_both_land_at_its_end(Assert assert)
        {
            var relay = new Relay("Hello", 2);
            var a = relay.Seats[0];
            var b = relay.Seats[1];
            Select(a, 6, 6);
            a.Execute(Commands.Object("note", "note"));
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(a);
            var flow = Doc.Body + "/" + a.Doc.Open(Doc.Body).Items[6].Id;
            TestDom.Click(surface.QuerySelector("[data-test=object]"));
            var source = (TextAreaElement)Window.Instance.Document.QuerySelector("[data-test=island-source]");

            TestDom.Compose(source, "compositionstart", "");
            source.Value = "noteか";
            TestDom.ComposingInput(source, "か");
            b.Execute(Commands.Retext(flow, "Xnote"));
            relay.Drain();
            assert.Equal(source.Value, "noteか", "the other seat's edit does not rewrite the composing box");
            assert.Equal(TestDom.KeyHeard(source, "Escape", true), "native|kept", "Esc during the composition is the IME's and stays in the popover");
            assert.IsTrue(Window.Instance.Document.QuerySelector("[data-test=island-editor]") != null, "the popover stays open");

            TestDom.Compose(source, "compositionend", "か");
            relay.Drain();
            assert.IsFalse(a.Hold, "the composition's end releases the hold");
            assert.Equal(ParaText.Read(a.Doc, flow, relay.Specs), "Xnoteか", "both edits are in");
            assert.Equal(source.Value, "Xnoteか", "and the box shows them");
            assert.IsTrue(relay.Verdict() == null, "the seats agree");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at DomShims.cs:36): ids were put in selectors through CSS.escape,
        // which turns a NUL into U+FFFD, so an imported id with a NUL found the island whose id has
        // U+FFFD there instead. Both ids are in one document, the U+FFFD one first. A click on the
        // NUL one opens its own popover, placed under it. Fails if the lookup finds the neighbour
        // (the popover sits under the other island) or none (no popover).
        [Test]
        public static void Ids_that_differ_only_by_a_NUL_and_a_U_FFFD_each_find_their_own_island(Assert assert)
        {
            // Each note is its seat's first id, so the two ids differ only in the seat's name.
            var specs = SpecTable.Standard();
            var other = new Session("Q�", "u", new Doc(), 0, specs);
            other.Execute(Commands.Object("note", "replacement"));
            other.Execute(Commands.Enter);
            other.Execute(Commands.Type("Yo"));
            var seat = new Session("Q\u0000", "u", other.Doc, 0, specs);
            seat.Select(other.Selection);
            seat.Execute(Commands.Object("note", "nul"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var islands = surface.QuerySelectorAll("[data-test=object]");
            var first = islands[0].As<Element>();
            var second = islands[1].As<Element>();
            var one = first.GetAttribute("data-id");
            var two = second.GetAttribute("data-id");
            assert.Equal(one.Substring(1, 1) + two.Substring(1, 1), "�\u0000", "the first note's id starts with U+FFFD, the second's with a NUL");
            assert.Equal(one.Substring(0, 1) + one.Substring(2), two.Substring(0, 1) + two.Substring(2), "and the rest of the ids is the same");

            TestDom.Click(first);
            var source = (TextAreaElement)Window.Instance.Document.QuerySelector("[data-test=island-source]");
            assert.IsTrue(source != null && source.Value == "replacement", "a click opens the U+FFFD note's popover on its source");
            // Measured beside its note in the same moment: a focus can scroll the page between the clicks.
            var gap = DomShims.Rect(Window.Instance.Document.QuerySelector("[data-test=island-editor]")).Top - DomShims.Rect(first).Bottom;

            TestDom.Click(second);
            source = (TextAreaElement)Window.Instance.Document.QuerySelector("[data-test=island-source]");
            assert.IsTrue(source != null && source.Value == "nul", "a click opens the NUL note's popover on its source");
            // The popover sits as far under the NUL note as it sat under the U+FFFD one.
            var under = DomShims.Rect(Window.Instance.Document.QuerySelector("[data-test=island-editor]")).Top - DomShims.Rect(second).Bottom;
            var apart = DomShims.Rect(second).Bottom - DomShims.Rect(first).Bottom;
            assert.IsTrue(apart > 5 && under >= gap - 1 && under <= gap + 1, "the popover sits under the NUL note, not under its neighbour (" + under + " under it, " + gap + " under the first; notes " + apart + " apart)");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review suggestion: the image case below, for a table alone in its paragraph.
        // ArrowRight from the end of Hello reaches the start of the table's paragraph, the next
        // goes past the table, and a letter typed there takes a paragraph of its own after it.
        // Defect seen in Chromium with real keys (EditorKeyboardE2ETests): its own move of that
        // second press goes into the first cell, so the letter typed in it. The arrow beside a
        // table is the editor's now, both ways; each press below lands where Chromium would put
        // the caret, unless the editor stops it. Fails if a press beside the table is left to
        // the browser, a caret past the table reads as anywhere else, or the letter lands in a
        // cell or before the table.
        [Test]
        public static void ArrowRight_past_a_table_leaves_the_caret_after_it_and_a_letter_follows_it(Assert assert)
        {
            // Break 0, "Hello" 1-5, a break 6, the table 7, the end 8.
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Table(2, 2));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var island = surface.QuerySelector("[data-test=object]");
            var cells = surface.QuerySelectorAll("[data-test=cell]");
            var first = ((Element)cells[0]).FirstChild;
            var last = ((Element)cells[cells.Length - 1]).FirstChild;
            var selection = DomShims.Selection();
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 5);

            assert.IsFalse(TestDom.Arrow(surface, "ArrowRight", island.ParentNode, 0), "ArrowRight at the end of Hello is the browser's");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "7..7", "the first press reads as before the table");
            assert.IsTrue(TestDom.Arrow(surface, "ArrowRight", first, 0), "the second, right before the table, is the editor's");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "8..8", "the caret reads as after the table");
            assert.IsTrue(selection.FocusNode == island.ParentNode && selection.FocusOffset == 1, "and the browser's caret is after the island, in no cell");

            assert.IsTrue(TestDom.Arrow(surface, "ArrowLeft", last, 0), "ArrowLeft right after the table is the editor's too");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "7..7", "and steps back over it");
            assert.IsTrue(selection.FocusNode == island.ParentNode && selection.FocusOffset == 0, "the browser's caret is before the island");
            assert.IsTrue(TestDom.Arrow(surface, "ArrowRight", first, 0), "ArrowRight steps over it again");

            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "insertText", "x"), "a letter beside the table alone in its paragraph is the editor's (Commands.Type)");
            assert.Equal(surface.ChildNodes.Length, 3, "three paragraphs: Hello, the table, the new one");
            assert.Equal(surface.ChildNodes[2].TextContent, "x", "the letter is in the new paragraph after the table");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]")[0].TextContent, "", "and in no cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review: an island id holding a quote (a loaded document's ids are any text)
        // broke the popover's selector, so a click threw and opened nothing. A seat whose name
        // holds a quote and a backslash makes such ids. Fails if Island() builds an unescaped selector.
        [Test]
        public static void A_click_opens_the_popover_on_an_island_whose_id_holds_a_quote(Assert assert)
        {
            var seat = new Session("Q\"\\", "u", new Doc(), 0, SpecTable.Standard());
            seat.Execute(Commands.Type("Hi"));
            seat.Execute(Commands.Object("note", "note"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var island = surface.QuerySelector("[data-test=object]");
            assert.IsTrue(island.GetAttribute("data-id").IndexOf("Q\"\\.") == 0, "the note's id holds a quote and a backslash: " + island.GetAttribute("data-id"));

            TestDom.Click(island);
            var source = (TextAreaElement)Window.Instance.Document.QuerySelector("[data-test=island-source]");
            assert.IsTrue(source != null && source.Value == "note", "a click opens its popover on its source");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Defect seen in a hand run: an alt committed in its prop box is
        // stored cleaned, but the box kept the raw text it was typed with until a reopen,
        // because the redraw skips the focused box. Fails if a commit leaves the box unlike the
        // stored alt. The box must hold the focus, as after Enter, or the redraw fills it anyway.
        [Test]
        public static void An_alt_committed_in_its_prop_box_shows_the_cleaned_text_it_stored(Assert assert)
        {
            // Break 0, "Hello" 1-5, the image 6, the end 7.
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/a.png")));
            var renderers = new IslandRenderers();
            renderers.Add("image", new TextRenderer(), new[] { "alt", "src", "width" });
            var host = Surface();
            var control = Editor.Control.EditorControl.Mount(host, seat, renderers);
            TestDom.Click(host.QuerySelector("[data-test=object]"));
            var alt = (InputElement)Window.Instance.Document.QuerySelector("[data-test=island-prop-alt]");
            alt.Focus();
            alt.Value = "a\u00A0b\tc\uFFFCd";
            TestDom.Fire(alt, "change", "insertText", "d");

            var stored = seat.Doc.Open(Doc.Body).Items[6].Props.Get("alt");
            assert.Equal(stored, "a b c\uFFFDd", "the alt is stored cleaned");
            assert.IsTrue(Window.Instance.Document.ActiveElement == alt, "the box still holds the focus");
            assert.Equal(alt.Value, stored, "and shows what it stored");

            control.Unmount();
            host.ParentNode.RemoveChild(host);
        }

        // Re-review round 1, IslandEditor.cs:211 (a regression from the alt fix above): a src that is
        // not a safe image, or a width that is not 1 to 2000, is refused with its status, and the
        // focused box keeps what was typed, so the user can correct it; only an accepted value is
        // written back. Fails if a refused commit resets the box to the stored value.
        [Test]
        public static void A_refused_src_or_width_stays_as_typed_in_its_prop_box_beside_its_status(Assert assert)
        {
            // Break 0, "Hello" 1-5, the image 6, the end 7.
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/a.png").With("width", "40")));
            var renderers = new IslandRenderers();
            renderers.Add("image", new TextRenderer(), new[] { "alt", "src", "width" });
            var host = Surface();
            var control = Editor.Control.EditorControl.Mount(host, seat, renderers);
            TestDom.Click(host.QuerySelector("[data-test=object]"));
            var keys = new[] { "src", "width" };
            var typed = new[] { "javascript:alert(1)", "40px" };
            var notes = new[] { Commands.ImageSource, Commands.ImageWidth };
            var stored = new[] { "images/a.png", "40" };
            for (var k = 0; k < keys.Length; k++)
            {
                var box = (InputElement)Window.Instance.Document.QuerySelector("[data-test=island-prop-" + keys[k] + "]");
                box.Focus();
                box.Value = typed[k];
                TestDom.Fire(box, "change", "insertText", "x");
                assert.Equal(seat.Status, notes[k], keys[k] + " is refused with its status");
                assert.Equal(seat.Doc.Open(Doc.Body).Items[6].Props.Get(keys[k]), stored[k], "and the stored " + keys[k] + " is unchanged");
                assert.Equal(box.Value, typed[k], "the box keeps what was typed");
            }

            // The width's top bound, compared as text in Core (SpecTable.SafeWidth): 2000 is taken, 2001 is not.
            var width = (InputElement)Window.Instance.Document.QuerySelector("[data-test=island-prop-width]");
            width.Focus();
            width.Value = "2000";
            TestDom.Fire(width, "change", "insertText", "x");
            assert.Equal(seat.Doc.Open(Doc.Body).Items[6].Props.Get("width"), "2000", "a width of 2000 is stored");
            width.Value = "2001";
            TestDom.Fire(width, "change", "insertText", "x");
            assert.Equal(seat.Status, Commands.ImageWidth, "2001 is refused with its status");
            assert.Equal(seat.Doc.Open(Doc.Body).Items[6].Props.Get("width"), "2000", "and 2000 stays stored");

            control.Unmount();
            host.ParentNode.RemoveChild(host);
        }

        // For each caret in the paragraph: the model offset, the DOM point ShowSelection gives it
        // (as child indexes from the surface), and the offset ReadSelection reads back.
        private static string Trips(Element surface, EditorView view, Session seat)
        {
            var trips = "";
            for (var k = 1; k <= 13; k++)
            {
                Select(seat, k, k);
                view.ShowSelection();
                var selection = DomShims.Selection();
                var point = selection.FocusOffset.ToString();
                for (var node = selection.FocusNode; node != surface; node = node.ParentNode)
                {
                    var index = 0;
                    for (var before = node.PreviousSibling; before != null; before = before.PreviousSibling) index++;
                    point = index + "/" + point;
                }

                view.ReadSelection();
                trips += k + ">" + point + ">" + seat.Selection.From + "; ";
            }

            return trips;
        }

        private static Element Surface()
        {
            var surface = Window.Instance.Document.CreateElement("div");
            Window.Instance.Document.Body.AppendChild(surface);
            return surface;
        }

        private static void Select(Session seat, int from, int to)
        {
            seat.Select(new Sel(new Pos(Doc.Body, from, Bias.Before), new Pos(Doc.Body, to, Bias.Before)));
        }
    }

    /// <summary>Draws a note's source as a span, as the demo's renderer does.</summary>
    internal sealed class TextRenderer : IIslandRenderer
    {
        public void Draw(Element root, string source, Props props)
        {
            var span = Window.Instance.Document.CreateElement("span");
            span.TextContent = source;
            root.AppendChild(span);
        }
    }

    /// <summary>A renderer that always throws, as the demo's "renderer throws" switch makes every one.</summary>
    internal sealed class ThrowingRenderer : IIslandRenderer
    {
        public void Draw(Element root, string source, Props props)
        {
            throw new System.Exception("renderer throws (test)");
        }
    }

    /// <summary>The messages of the "renderer ..." lines logged while it is added, each followed by "; ".</summary>
    internal sealed class CountingSink : ILogSink
    {
        public string Lines = "";

        public void Handle(LogEvent evt)
        {
            if (evt.Message != null && evt.Message.IndexOf("renderer ") == 0) this.Lines += evt.Message + "; ";
        }

        public void Flush()
        {
        }

        public void Detach()
        {
        }
    }
}
