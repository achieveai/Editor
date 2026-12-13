namespace Editor.UnitTests
{
    using System;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>Input in the order Chromium sends it.</summary>
    [TestFixture]
    public class InputTests
    {
        // Chromium tells of a caret move ("selectionchange") in a later task than the move.
        // Nothing here gives the browser a turn, so the key after the move always comes first.
        [Test]
        public static void A_key_typed_right_after_a_caret_move_starts_a_new_undo_step(Assert assert)
        {
            var seat = new Relay("Hello big world", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);

            Type(surface, 15, "a");
            Type(surface, 16, "b");
            assert.Equal(seat.UndoDepth, 1, "letters typed in a row are one undo step");

            Type(surface, 1, "Q");
            assert.Equal(seat.UndoDepth, 2, "the letter typed after the caret moved is a second undo step");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "HQello big worldab", "every letter is in the document where it was typed");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Enter is the editor's to do. It draws both paragraphs again, and the browser's caret
        // goes with the nodes that were swapped out. The editor puts it back.
        [Test]
        public static void Enter_puts_the_caret_at_the_start_of_the_new_paragraph_and_the_next_letter_lands_there(Assert assert)
        {
            var seat = new Relay("Hello big world", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var selection = DomShims.Selection();

            // The caret after "Hello", then Enter as Chromium asks for it.
            var text = surface.FirstChild.FirstChild.FirstChild;
            selection.SetBaseAndExtent(text, 5, text, 5);
            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "insertParagraph", null), "Enter is stopped: the editor does it, not the browser");

            assert.Equal(surface.ChildNodes.Length, 2, "two paragraphs are drawn");
            var second = surface.LastChild.FirstChild.FirstChild;
            assert.IsTrue(selection.AnchorNode == second && selection.FocusNode == second, "the caret is in the text of the new paragraph");
            assert.Equal(selection.FocusOffset, 0, "the caret is at the start of that text");

            TypeAtCaret(surface, "x");
            var body = seat.Doc.Open(Doc.Body);
            assert.Equal(ParaText.Text(body, 0, seat.Specs), "Hello", "the first paragraph keeps its text");
            assert.Equal(ParaText.Text(body, 6, seat.Specs), "x big world", "the letter typed next is in the new paragraph");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Letters the browser types into the DOM at a look's edge, read back
        // through the router. "l" at the end of the bold "Hel" goes into the bold run, and "b",
        // "r" at the end of "lo " go ahead of the struck "bZig ". Each letter equals the one
        // after the caret. Fails if the read-back diff ignores the caret: the model then puts
        // the letter after its twin, and the redraw shows the "l" plain, or a live "b" inside
        // the struck word with the "r" ahead of it.
        [Test]
        public static void Letters_typed_at_a_bold_edge_and_just_before_a_struck_word_land_at_the_caret(Assert assert)
        {
            // A deletes "big " while B types "Z" in it, unseen: "bZig " is struck. Then A makes "Hel" bold.
            var relay = new Relay("Hello big world", 2);
            var seat = relay.Seats[0];
            Select(seat, 7, 11);
            seat.Execute(Commands.Delete);
            Select(relay.Seats[1], 8, 8);
            relay.Seats[1].Execute(Commands.Type("Z"));
            relay.Drain();
            Select(seat, 1, 4);
            seat.Execute(Commands.Toggle(SpecTable.Bold));
            relay.Drain();

            var stage = new Stage();
            var surface = stage.Mount(seat);
            var selection = DomShims.Selection();
            assert.Equal(
                surface.FirstChild.As<Element>().OuterHTML,
                "<p><span class=\"bold\">Hel</span><span>lo </span><del data-test=\"struck\">bZig </del><span>world</span></p>",
                "the start: bold \"Hel\", a plain run, the struck word");

            var bold = surface.FirstChild.FirstChild.FirstChild;
            selection.SetBaseAndExtent(bold, 3, bold, 3);
            TypeAtCaret(surface, "l");
            assert.Equal(
                surface.FirstChild.As<Element>().OuterHTML,
                "<p><span class=\"bold\">Hell</span><span>lo </span><del data-test=\"struck\">bZig </del><span>world</span></p>",
                "the \"l\" typed at the end of the bold run is bold");

            var plain = surface.FirstChild.ChildNodes[1].FirstChild;
            selection.SetBaseAndExtent(plain, plain.TextContent.Length, plain, plain.TextContent.Length);
            TypeAtCaret(surface, "b");
            TypeAtCaret(surface, "r");
            assert.Equal(
                surface.FirstChild.As<Element>().OuterHTML,
                "<p><span class=\"bold\">Hell</span><span>lo br</span><del data-test=\"struck\">bZig </del><span>world</span></p>",
                "\"br\" is live, in order, ahead of the struck word, which is as it was");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Helllo brbZig world", "the model reads as the page");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // A copy over a selection is stopped and the event's
        // clipboard gets the model's html and its plain text; at a caret it is left to the
        // browser, which copies nothing there; a cut copies, then deletes the selection. Fails if
        // the copy or cut listener is not bound, a selection's copy is left to the browser (its
        // html has data-color spans with no style), the plain text keeps the slice's first line
        // feed, a caret's copy is stopped (Ctrl+C there would empty the clipboard), or a cut
        // leaves the text.
        [Test]
        public static void A_copy_puts_the_selection_on_the_clipboard_a_cut_then_deletes_it_and_a_caret_is_left_to_the_browser(Assert assert)
        {
            var seat = new Relay("Hello big world", 1).Seats[0];
            seat.Html = new Html(DomMarkup.Parse, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var selection = DomShims.Selection();
            var text = surface.FirstChild.FirstChild.FirstChild;

            selection.SetBaseAndExtent(text, 6, text, 9);
            assert.Equal(TestDom.Clip(surface, "copy"), "stopped|<p>big</p>|big", "a copy of \"big\" is the editor's: its html and its text");
            selection.SetBaseAndExtent(text, 3, text, 3);
            assert.Equal(TestDom.Clip(surface, "copy"), "native||", "a copy at a caret is left to the browser");
            selection.SetBaseAndExtent(text, 6, text, 9);
            assert.Equal(TestDom.Clip(surface, "cut"), "stopped|<p>big</p>|big", "a cut copies as a copy does");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello  world", "then deletes what it copied");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // A note is one unit: Backspace with the caret
        // after it and Delete with the caret before it are the editor's, and each takes only the
        // note. The undo puts the caret back after the note, past its node. Fails if either delete
        // is left to the browser (it would take the island's node and leave the model as it was),
        // takes more than the note, or the caret after the note is drawn anywhere else.
        [Test]
        public static void A_note_is_one_unit_and_a_delete_on_either_side_of_it_is_the_editors_and_takes_only_the_note(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Object("note", "note"));
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var selection = DomShims.Selection();

            var paragraph = surface.FirstChild;
            selection.SetBaseAndExtent(paragraph, 2, paragraph, 2);
            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "deleteContentBackward", null), "Backspace after the note is stopped: the editor does it");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello", "it took the note and nothing else");

            seat.Undo();
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello\uFFFC", "the undo brings the note back, one unit");
            paragraph = surface.FirstChild;
            assert.IsTrue(selection.FocusNode == paragraph && selection.FocusOffset == 2, "the caret is after the note, past its node");

            var hello = paragraph.FirstChild.FirstChild;
            selection.SetBaseAndExtent(hello, 5, hello, 5);
            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "deleteContentForward", null), "Delete before the note is stopped: the editor does it");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello", "it took the note and nothing else");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // A press on a note picks it: the press is
        // stopped, the selection is the note and the note is marked. An undo of an edit in the next
        // paragraph moves the selection away, and the mark goes too, though the note's paragraph is
        // not drawn again. Picked again, a letter typed replaces it. Fails if the press is
        // left to the browser or picks nothing, if the mark outlives the selection (the patch check
        // then sees a stale data-picked), or if the letter is typed beside the note.
        [Test]
        public static void A_press_on_a_note_picks_it_the_mark_follows_the_selection_and_a_letter_replaces_it(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Object("note", "note"));
            Select(seat, 7, 7);
            seat.Execute(Commands.Enter);
            seat.Execute(Commands.Type("x"));
            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.IsTrue(TestDom.Press(surface.QuerySelector("[data-test=object]")), "the press on the note is stopped");
            assert.IsTrue(seat.Selection.From == 6 && seat.Selection.To == 7, "the selection is the note");
            assert.Equal(surface.QuerySelectorAll("[data-picked]").Length, 1, "the note is marked");

            seat.Undo();
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 7, seat.Specs), "", "the undo took back the x in the next paragraph");
            assert.Equal(surface.QuerySelectorAll("[data-picked]").Length, 0, "the mark went with the selection");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            assert.IsTrue(TestDom.Press(surface.QuerySelector("[data-test=object]")), "picked again");
            TypeAtCaret(surface, "Y");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "HelloY", "the letter replaced the note");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // In the browser: the first Backspace beside a locked block
        // picks it, marked as a pressed island is; typing then types nothing and says why;
        // a second Backspace deletes it whole, and an undo brings it back. Fails if the first
        // press leaves the browser's caret where it was (the next key reads it back and the
        // block is never picked), or if any key here changes the file silently.
        [Test]
        public static void Backspace_beside_a_locked_block_picks_it_visibly_and_a_second_deletes_it_whole(Assert assert)
        {
            var file = "Before\n\n```js\nx\n```\n\nAfter\n";
            var seat = new Relay("", 1).Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", file) });
            var stage = new Stage();
            var surface = stage.Mount(seat);

            TestDom.Caret(surface.ChildNodes[2].FirstChild.FirstChild, 0);
            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "deleteContentBackward", null), "Backspace at the start of After is the editor's");
            assert.Equal(surface.QuerySelectorAll("[data-locked][data-picked]").Length, 1, "the first press picks the locked block, marked");
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), file, "and deletes nothing");

            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "insertText", "Q"), "a letter over the picked block is the editor's");
            assert.Equal(seat.Status, Commands.LockedSelection, "it types nothing and says why");
            assert.Equal(stage.Note, Commands.LockedSelection, "and the page is told");
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), file, "the file is unchanged");

            assert.IsTrue(TestDom.Fire(surface, "beforeinput", "deleteContentBackward", null), "the second Backspace is the editor's");
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), "Before\n\nAfter\n", "it deletes the block whole");
            seat.Undo();
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), file, "an undo brings it back");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // Another seat appends a block, here an unclosed fence the reader locks,
        // right at the caret at the end of the paragraph this seat types in, as a merged outside
        // write does. The letters typed next stay in that paragraph. Fails if the redraw puts the
        // browser's caret into the new block, so the text lands inside the locked fence on disk.
        [Test]
        public static void Letters_typed_after_another_seat_appends_a_block_at_the_caret_stay_in_their_paragraph(Assert assert)
        {
            var relay = new Relay("", 2);
            var seat = relay.Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", "# Agent\n\nOne para\n\nThree para\n") });
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var three = surface.ChildNodes[2].FirstChild.FirstChild;
            DomShims.Selection().SetBaseAndExtent(three, 10, three, 10);
            TypeAtCaret(surface, "p");

            // The other seat's append reaches the authority first; this seat's p is still in flight.
            relay.Seats[1].Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("Three para", "Three para\n\n```\nunclosed fence") });
            relay.StepUp(1);
            relay.Drain();
            assert.Equal(surface.QuerySelectorAll("[data-locked]").Length, 1, "the fence shows, locked");
            TypeAtCaret(surface, "Q");
            var text = seat.Read(Markdown.File).Text;
            assert.Equal(text.Substring(0, text.IndexOf("```")), "# Agent\n\nOne para\n\nThree parapQ\n\n", "the letters are in the paragraph, not the fence: " + text.Replace("\n", "|"));
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The control clears a note only on a real selection change. A note stays
        // through the selectionchange the browser fires for the editor's own redraw, and a click
        // elsewhere clears it. Fails if a click leaves the old note showing, or if the note goes
        // while the caret stays.
        [Test]
        public static void A_note_stays_while_the_selection_stays_and_a_click_elsewhere_clears_it(Assert assert)
        {
            var file = "Before\n\n```js\nx\n```\n\nAfter\n";
            var seat = new Relay("", 1).Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", file) });
            var stage = new Stage();
            var surface = stage.Mount(seat);

            TestDom.Caret(surface.ChildNodes[2].FirstChild.FirstChild, 0);
            TestDom.Fire(surface, "beforeinput", "deleteContentBackward", null);
            TestDom.Fire(surface, "beforeinput", "insertText", "Q");
            assert.Equal(stage.Note, Commands.LockedSelection, "a letter over the picked block is refused, with a note");
            TestDom.SelectionChange();
            assert.Equal(stage.Note, Commands.LockedSelection, "a selectionchange that moves nothing keeps it");

            TestDom.Caret(surface.ChildNodes[0].FirstChild.FirstChild, 2);
            assert.Equal(stage.Note, "", "a click elsewhere clears it");
            assert.Equal(seat.Status, "", "in the session too");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The user clicks into Alpha while their last caret was in Gamma, and another
        // seat's batch, typed in Omega, lands before the click's selectionchange is read. The
        // redraw of Omega leaves the browser's caret where the click put it, and the next letter
        // lands in Alpha. Fails if the redraw puts back the session's older caret, in Gamma.
        [Test]
        public static void A_remote_redraw_between_a_click_and_its_selectionchange_keeps_the_click(Assert assert)
        {
            var relay = new Relay("", 2);
            var seat = relay.Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", "Alpha\n\nGamma\n\nOmega\n") });
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Caret(surface.ChildNodes[1].FirstChild.FirstChild, 0);

            // The click: the browser's caret moves, and its selectionchange has not run yet.
            var alpha = surface.ChildNodes[0].FirstChild.FirstChild;
            DomShims.Selection().SetBaseAndExtent(alpha, 5, alpha, 5);
            relay.Seats[1].Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("Omega", "Omega b") });
            relay.Drain();
            TypeAtCaret(surface, "Q");
            assert.Equal(seat.Read(Markdown.File).Text, "AlphaQ\n\nGamma\n\nOmega b","the letter lands at the click, not at the older caret");

            // The same, with the other seat's batch in the paragraph just clicked.
            relay.Drain();
            TestDom.Caret(surface.ChildNodes[1].FirstChild.FirstChild, 0);
            alpha = surface.ChildNodes[0].FirstChild.FirstChild;
            DomShims.Selection().SetBaseAndExtent(alpha, 2, alpha, 2);
            relay.Seats[1].Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("AlphaQ", "AlphaQ c") });
            relay.Drain();
            TypeAtCaret(surface, "R");
            assert.Equal(seat.Read(Markdown.File).Text, "AlRphaQ c\n\nGamma\n\nOmega b","and when the batch is in the clicked paragraph");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // A paste and a cut follow typing's rule: a paste or a cut over a picked
        // locked block changes nothing and the page is told why. Fails if either replaces or
        // deletes the block, or if the page hears nothing.
        [Test]
        public static void A_paste_or_a_cut_over_a_picked_locked_block_changes_nothing_and_says_why(Assert assert)
        {
            var file = "Before\n\n```js\nx\n```\n\nAfter\n";
            var seat = new Relay("", 1).Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", file) });
            seat.Html = new Html(DomMarkup.Parse, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.IsTrue(TestDom.Press(surface.QuerySelector("[data-locked]")), "the press picks the locked block");
            assert.IsTrue(TestDom.Paste(surface, "PASTED"), "the paste is the editor's");
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), file, "it pastes nothing over the block");
            assert.Equal(stage.Note, Commands.LockedSelection, "and the page is told why");

            seat.Status = "";
            assert.Equal(TestDom.Clip(surface, "cut"), "stopped||", "the cut is the editor's and copies nothing");
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), file, "it deletes nothing");
            assert.Equal(seat.Status, Commands.LockedSelection, "it says why");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // A caret placed while an island renderer still paints, so the paragraph
        // that holds it no longer reads as a fresh render. Its selectionchange redraws that
        // paragraph. The caret stays where it was placed and the next letter lands there. Fails
        // if the redraw shows the session's older caret, the document's start.
        [Test]
        public static void A_caret_placed_in_a_paragraph_the_next_redraw_swaps_stays_where_it_was_placed(Assert assert)
        {
            var seat = new Relay("", 1).Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", "Hello\n\nTwo design axes\n") });
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var start = ParaText.Starts(seat.Doc.Open(Doc.Body), seat.Specs)[1];

            surface.ChildNodes[1].As<Element>().SetAttribute("data-painting", "1");
            TestDom.Caret(surface.ChildNodes[1].FirstChild.FirstChild, 4);
            assert.Equal(seat.Selection.Head.Offset, start + 5, "the session's caret is the one placed, after the break and \"Two \"");

            TypeAtCaret(surface, "Q");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), start, seat.Specs), "Two Qdesign axes", "the letter lands at the placed caret");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review: unmounting the editor during a composition left the seat holding other
        // seats' ops, so it never took them in. Unmount ends the composition: its text is read
        // back and the held op comes in. Fails if the seat still holds after the unmount, or if
        // the composed letter or the other seat's is lost.
        [Test]
        public static void Unmounting_during_a_composition_keeps_its_text_and_takes_in_held_edits(Assert assert)
        {
            var relay = new Relay("Hello big world", 2);
            var seat = relay.Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var text = surface.FirstChild.FirstChild.FirstChild;
            TestDom.Caret(text, 5);
            TestDom.Compose(surface, "compositionstart", "");
            assert.IsTrue(seat.Hold, "a composition holds other seats' ops");

            // The browser types the composition into the DOM; another seat types meanwhile.
            text.TextContent = "Hellox big world";
            DomShims.Selection().SetBaseAndExtent(text, 6, text, 6);
            Select(relay.Seats[1], 16, 16);
            relay.Seats[1].Execute(Commands.Type("Z"));
            relay.Drain();
            assert.IsTrue(seat.Held > 0, "the other seat's op waits while composing");

            stage.Clear();
            assert.IsFalse(seat.Hold, "the unmount ends the composition and the hold");
            assert.Equal(seat.Held, 0, "the held op came in");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hellox big worldZ", "the composed letter and the other seat's are both in");
            relay.Drain();
            assert.IsTrue(relay.Verdict() == null, "the seats agree");
        }

        // PR #229 review asked why a composition over a selection across paragraphs deletes it
        // at its start: the browser would delete it natively and merge the paragraphs' nodes, which
        // the read-back of one paragraph cannot follow. The next reviews: that delete went out
        // before the hold, then a cancelled composition still sent it (and its take-back) and left
        // a redo step. Now the start sends nothing: the caret goes to the selection's start and the
        // delete waits for committed text. Fails if anything is sent at the start or the cancel,
        // if the document changes, or if an undo or a redo step is left behind.
        [Test]
        public static void A_composition_over_two_paragraphs_sends_nothing_and_a_cancelled_one_leaves_no_undo_or_redo(Assert assert)
        {
            var seat = new Relay("One\nTwo", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var sent = 0;
            Action<Batch> count = batch => sent++;
            seat.Outgoing += count;
            TestDom.Span(surface.ChildNodes[0].FirstChild.FirstChild, 1, surface.ChildNodes[1].FirstChild.FirstChild, 2);
            TestDom.Compose(surface, "compositionstart", "");
            assert.Equal(sent, 0, "the start sends nothing");
            assert.Equal(Paragraphs(seat), "One|Two", "and changes no text");
            var selection = DomShims.Selection();
            assert.IsTrue(selection.FocusNode == surface.ChildNodes[0].FirstChild.FirstChild && selection.FocusOffset == 1 && selection.AnchorOffset == 1, "the caret is at the selection's start, where the composition types");

            TestDom.Compose(surface, "compositionend", "");
            seat.Outgoing -= count;
            assert.IsFalse(seat.Hold, "the composition ended");
            assert.Equal(sent, 0, "a composition that commits nothing sends nothing");
            assert.Equal(Paragraphs(seat), "One|Two", "both paragraphs are as they were");
            assert.Equal(seat.UndoDepth + " " + seat.RedoDepth, "0 0", "and it leaves no edit to undo or redo");

            // PR #229 review (thread at InputRouter.cs:342): the cancel dropped the selection, so the
            // next composition typed at the caret and replaced nothing. It is put back, as the user sees it.
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "2..7", "the selection is as it was");
            assert.IsTrue(selection.AnchorNode == surface.ChildNodes[0].FirstChild.FirstChild && selection.AnchorOffset == 1 && selection.FocusNode == surface.ChildNodes[1].FirstChild.FirstChild && selection.FocusOffset == 2, "and the browser shows it");
            TestDom.Compose(surface, "compositionstart", "");
            var text = surface.ChildNodes[0].FirstChild.FirstChild;
            text.TextContent = "Oxne";
            DomShims.Selection().SetBaseAndExtent(text, 2, text, 2);
            TestDom.Compose(surface, "compositionend", "x");
            assert.Equal(Paragraphs(seat), "Oxo", "so the next composition replaces it");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at InputRouter.cs:364): a composition committed over a selection
        // that holds a locked block deleted the block, where a key typed over it is refused. The
        // commit obeys typing's rule. Fails if the file, the undo history or the drawn paragraph
        // changes, if anything is sent, or if the page is not told why.
        [Test]
        public static void A_composition_committed_over_a_locked_block_is_refused_as_typing_is(Assert assert)
        {
            var file = "Before\n\n```js\nx\n```\n\nAfter\n";
            var relay = new Relay("", 1);
            var seat = relay.Seats[0];
            seat.Edit(Markdown.File, new System.Collections.Generic.List<FindReplace> { new FindReplace("", file) });
            relay.Drain();
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var depth = seat.UndoDepth;
            var sent = 0;
            Action<Batch> count = batch => sent++;
            seat.Outgoing += count;
            TestDom.Span(surface.ChildNodes[0].FirstChild.FirstChild, 2, surface.ChildNodes[2].FirstChild.FirstChild, 2);
            TestDom.Compose(surface, "compositionstart", "");

            var text = surface.ChildNodes[0].FirstChild.FirstChild;
            text.TextContent = "Beqfore";
            DomShims.Selection().SetBaseAndExtent(text, 3, text, 3);
            TestDom.Compose(surface, "compositionend", "q");
            seat.Outgoing -= count;
            assert.IsFalse(seat.Hold, "the composition ended");
            assert.Equal(Layout.Save(file, seat.Doc, seat.Specs), file, "the file is unchanged: the block stays and the text is not typed");
            assert.Equal(sent + " " + seat.UndoDepth, "0 " + depth, "nothing is sent and no undo step is made");
            assert.Equal(stage.Note, Commands.LockedSelection, "and the page is told why, as for a key");
            assert.Equal(surface.ChildNodes[0].TextContent, "Before", "the paragraph is drawn without the refused text");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at InputRouter.cs:382): a Changed listener that threw on the
        // committed text's insert skipped the delete of the selection it replaces, with the insert
        // already sent. Both are one edit now, in the document and sent before any listener runs.
        // Fails if the text is in without the delete, if it takes two batches, or if the hold stays.
        [Test]
        public static void A_throwing_change_listener_at_a_composition_s_commit_leaves_the_replacement_whole(Assert assert)
        {
            var seat = new Relay("One\nTwo", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Span(surface.ChildNodes[0].FirstChild.FirstChild, 1, surface.ChildNodes[1].FirstChild.FirstChild, 2);
            TestDom.Compose(surface, "compositionstart", "");
            var text = surface.ChildNodes[0].FirstChild.FirstChild;
            text.TextContent = "Oxne";
            DomShims.Selection().SetBaseAndExtent(text, 2, text, 2);

            var sent = 0;
            Action<Batch> count = batch => sent++;
            Action<Touched> fails = touched => { throw new Exception("a handler failed"); };
            seat.Outgoing += count;
            seat.Changed += fails;
            var heard = TestDom.ComposeQuiet(surface, "compositionend", "x");
            seat.Changed -= fails;
            seat.Outgoing -= count;
            assert.IsTrue(heard.Length > 0, "the listener threw at the commit");
            assert.IsFalse(seat.Hold, "the composition ended and the hold with it");
            assert.Equal(Paragraphs(seat), "Oxo", "the text and the delete of the selection are both in");
            assert.Equal(sent, 1, "sent as one batch");

            assert.IsTrue(TestDom.KeyCtrl(surface, "z"), "Ctrl+Z is the editor's");
            assert.Equal(Paragraphs(seat), "One|Two", "one undo takes the whole replacement back");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // The same review, the other case: a composition that commits text replaces the selection.
        // The text went in at the selection's start, ahead of the selected text still drawn; at the
        // end the selection is deleted, in the text's own undo step. Fails if End leaves the
        // selection, deletes the wrong items, or makes two undo steps of one replacement.
        [Test]
        public static void A_composition_over_two_paragraphs_that_commits_text_replaces_them_in_one_undo_step(Assert assert)
        {
            var seat = new Relay("One\nTwo", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            TestDom.Span(surface.ChildNodes[0].FirstChild.FirstChild, 1, surface.ChildNodes[1].FirstChild.FirstChild, 2);
            TestDom.Compose(surface, "compositionstart", "");

            // The browser types the composition at the caret, after the "O" of "One".
            var text = surface.ChildNodes[0].FirstChild.FirstChild;
            text.TextContent = "Oxne";
            DomShims.Selection().SetBaseAndExtent(text, 2, text, 2);
            TestDom.Compose(surface, "compositionend", "x");
            assert.IsFalse(seat.Hold, "the composition ended");
            assert.Equal(surface.ChildNodes.Length, 1, "one paragraph is drawn");
            assert.Equal(Paragraphs(seat), "Oxo", "the committed text replaces the selection");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "3..3", "the caret is after the text");

            assert.IsTrue(TestDom.KeyCtrl(surface, "z"), "Ctrl+Z is the editor's");
            assert.Equal(Paragraphs(seat), "One|Two", "one undo takes the replacement back");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (failed start): a change callback that threw during the start's delete left
        // the hold set before the router marked the composition, so no end released it and the
        // seat held other seats' ops for good, even after an unmount. The start now makes no edit and
        // holds last. A throwing callback stands in for any. Fails if the seat still holds after the
        // composition's end, if another seat's edit does not come in, or if the next composition
        // does not work.
        [Test]
        public static void A_throwing_change_callback_at_a_composition_s_start_leaves_no_hold_behind(Assert assert)
        {
            var relay = new Relay("One\nTwo", 2);
            var seat = relay.Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Action<Touched> fails = touched => { throw new Exception("a handler failed"); };
            seat.Changed += fails;
            TestDom.Span(surface.ChildNodes[0].FirstChild.FirstChild, 1, surface.ChildNodes[1].FirstChild.FirstChild, 2);
            TestDom.ComposeQuiet(surface, "compositionstart", "");
            seat.Changed -= fails;
            TestDom.Compose(surface, "compositionend", "");
            assert.IsFalse(seat.Hold, "the seat does not hold after the composition");

            Select(relay.Seats[1], 8, 8);
            relay.Seats[1].Execute(Commands.Type("Z"));
            relay.Drain();
            assert.Equal(seat.Held + " " + Paragraphs(seat), "0 One|TwoZ", "the other seat's edit comes in");

            var text = surface.ChildNodes[0].FirstChild.FirstChild;
            TestDom.Caret(text, 3);
            TestDom.Compose(surface, "compositionstart", "");
            assert.IsTrue(seat.Hold, "the next composition holds");
            text.TextContent = "Onex";
            DomShims.Selection().SetBaseAndExtent(text, 4, text, 4);
            TestDom.Compose(surface, "compositionend", "x");
            relay.Drain();
            assert.Equal(Paragraphs(seat) + " " + (seat.Hold ? "held" : "free"), "Onex|TwoZ free", "and commits its text");
            assert.IsTrue(relay.Verdict() == null, "the seats agree");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at InputRouter.cs:89): no mounted test held another seat's edit
        // during a composition and let it in at the end. Another seat types while this one composes:
        // its edit waits and the composing paragraph is not drawn again; at compositionend, and in a
        // second round at a blur, the local text commits and the held edit comes in. Fails if the
        // held edit redraws the composition, or either end loses a letter or keeps the hold.
        [Test]
        public static void Edits_held_during_a_composition_come_in_at_its_end_and_at_a_blur(Assert assert)
        {
            var relay = new Relay("Hello big world", 2);
            var seat = relay.Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var ends = new[] { "compositionend", "blur" };
            var expected = new[] { "Hellox big worldZ", "Helloxy big worldZZ" };
            for (var round = 0; round < ends.Length; round++)
            {
                var text = surface.FirstChild.FirstChild.FirstChild;
                TestDom.Caret(text, 5 + round);
                TestDom.Compose(surface, "compositionstart", "");
                var typed = text.TextContent.Substring(0, 5 + round) + (round == 0 ? "x" : "y") + text.TextContent.Substring(5 + round);
                text.TextContent = typed;
                DomShims.Selection().SetBaseAndExtent(text, 6 + round, text, 6 + round);

                var end = relay.Seats[1].Doc.Open(Doc.Body).Items.Count;
                Select(relay.Seats[1], end, end);
                relay.Seats[1].Execute(Commands.Type("Z"));
                relay.Drain();
                assert.IsTrue(seat.Held > 0, ends[round] + ": the other seat's edit waits");
                assert.Equal(surface.TextContent, typed, ends[round] + ": the composing text is not drawn again");

                if (round == 0) TestDom.Compose(surface, "compositionend", "x");
                else TestDom.Blur(surface);
                relay.Drain();
                assert.Equal(seat.Held + " " + (seat.Hold ? "held" : "free"), "0 free", ends[round] + " ends the composition and takes the held edit in");
                assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), expected[round], ends[round] + ": the composed letter and the other seat's are both in");
                assert.Equal(surface.TextContent, expected[round], ends[round] + ": and drawn");
            }

            assert.IsTrue(relay.Verdict() == null, "the seats agree");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #229 review (thread at InputRouter.cs:220): a paste's html wins over its plain text,
        // and the paste is one undo step. Fails if the plain text goes in when html is there, or an
        // undo leaves part of the paste.
        [Test]
        public static void A_paste_takes_the_html_over_the_plain_text_and_one_undo_takes_it_back(Assert assert)
        {
            var seat = new Relay("Hello world", 1).Seats[0];
            seat.Html = new Html(DomMarkup.Parse, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var depth = seat.UndoDepth;
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 6);

            assert.IsTrue(TestDom.PasteHtml(surface, "<b>big</b>", "PLAIN"), "the paste is the editor's");
            var body = seat.Doc.Open(Doc.Body);
            assert.Equal(ParaText.Text(body, 0, seat.Specs), "Hello bigworld", "the html went in, not the plain text");
            assert.IsTrue(body.Items[7].Props.Get(SpecTable.Bold) != null && body.Items[9].Props.Get(SpecTable.Bold) != null, "with its bold");
            assert.Equal(seat.UndoDepth, depth + 1, "as one undo step");

            assert.IsTrue(TestDom.KeyCtrl(surface, "z"), "Ctrl+Z is the editor's");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello world", "one undo takes the whole paste back");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at InputRouter.cs:221): a paste with plain text and no html, as from
        // a plain text editor, is the editor's too: the event is stopped and the plain text goes in
        // at the caret, as one undo step, with no note. Fails if the paste is left to the browser,
        // the text does not go in, or it goes in anywhere but the caret.
        [Test]
        public static void A_paste_of_plain_text_alone_is_stopped_and_its_text_goes_in_at_the_caret(Assert assert)
        {
            var seat = new Relay("Hello world", 1).Seats[0];
            seat.Html = new Html(DomMarkup.Parse, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var depth = seat.UndoDepth;
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 6);

            assert.IsTrue(TestDom.Paste(surface, "big "), "the paste is stopped: the editor does it");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello big world", "the plain text went in at the caret");
            assert.Equal(surface.TextContent, "Hello big world", "and is drawn");
            assert.Equal(seat.UndoDepth, depth + 1, "as one undo step");
            assert.Equal(seat.Status, "", "with no note: plain text loses no formatting");

            seat.Undo();
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), "Hello world", "one undo takes the whole paste back");
            assert.Equal(surface.TextContent, "Hello world", "and the drawing follows");
            assert.Equal(seat.UndoDepth, depth, "leaving the undo depth where it was");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (thread at InputTests.cs:138): a copy of coloured text carries the colour in
        // its html, and its plain text is the text alone. Fails if the copy is left to the browser
        // (its data-color spans have no style) or the colour or the text is lost.
        [Test]
        public static void A_copy_of_coloured_text_carries_the_colour_in_html_and_plain_text_unchanged(Assert assert)
        {
            var seat = new Relay("Hello big world", 1).Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Mark(SpecTable.Color, "red"));
            seat.Html = new Html(DomMarkup.Parse, seat.Specs);
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var red = surface.QuerySelector("[data-color]").FirstChild;
            TestDom.Span(red, 0, red, 3);

            var clip = TestDom.Clip(surface, "copy").Split('|');
            assert.Equal(clip[0], "stopped", "the copy is the editor's");
            assert.IsTrue(clip[1].IndexOf("red") >= 0 && clip[1].IndexOf("big") >= 0, "its html carries the colour: " + clip[1]);
            assert.Equal(clip[2], "big", "and its plain text is the text alone");

            stage.Clear();
        }

        // PR #229 review (thread at InputRouter.cs:208): input rules through the mounted handler.
        // "-" then a space typed at a paragraph's start make it a bullet, and one undo brings back
        // the literal "- ". Fails if the space's input does not run the rule, or the rule shares the
        // typing's undo step.
        [Test]
        public static void A_dash_and_space_typed_make_a_bullet_and_one_undo_brings_the_dash_back(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            Type(surface, 0, "-");
            TypeAtCaret(surface, " ");
            assert.Equal(Shaped(seat, SpecTable.List), "Hello bullet", "the prefix went and the paragraph is a bullet");

            assert.IsTrue(TestDom.KeyCtrl(surface, "z"), "Ctrl+Z is the editor's");
            assert.Equal(Shaped(seat, SpecTable.List), "- Hello none", "one undo brings back the literal prefix");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);

            stage.Clear();
        }

        // PR #229 review (hold-release thread): a throw in the read-back at unmount skipped the
        // unbinds after End. A Changed handler runs inside the read-back and its throw reaches the
        // caller (Session.Own), so a throwing one stands in for any. Fails if the hold stays, if
        // the router still takes keys, or if the other parts stay bound (the table tools' layer is
        // still in the page).
        [Test]
        public static void Unmounting_when_the_composition_read_back_throws_still_releases_the_hold_and_unbinds(Assert assert)
        {
            var seat = new Relay("Hello big world", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            var text = surface.FirstChild.FirstChild.FirstChild;
            TestDom.Caret(text, 5);
            TestDom.Compose(surface, "compositionstart", "");
            text.TextContent = "Hellox big world";
            DomShims.Selection().SetBaseAndExtent(text, 6, text, 6);

            Action<Touched> fails = touched => { throw new Exception("a handler failed"); };
            seat.Changed += fails;
            var threw = false;
            try
            {
                stage.Clear();
            }
            catch (Exception)
            {
                threw = true;
            }

            seat.Changed -= fails;
            assert.IsTrue(threw, "the read-back threw at the unmount");
            assert.IsFalse(seat.Hold, "the hold is released");
            assert.IsFalse(TestDom.Fire(surface, "beforeinput", "insertParagraph", null), "Enter is left to the browser: the router no longer listens");
            assert.IsFalse(TestDom.Ctrl(surface, "b", false), "nor does it take Ctrl+B");
            assert.IsTrue(surface.NextSibling == null, "the table tools left the page too");
            surface.ParentNode.RemoveChild(surface);
        }

        // PR #249 review (thread at InputRouter.cs:345): ArrowDown from the paragraph above a table that replaced a
        // paragraph's text went to the item right after the table, which is that text, hidden; the caret stayed in the
        // table's paragraph and a letter made a new one. It goes to the next visible paragraph's start (ParaText.Starts).
        // The browser's landing in the first cell is given (TestDom.Arrow). Fails if the letter lands anywhere but the
        // start of World.
        [Test]
        public static void ArrowDown_over_a_table_that_replaced_text_types_at_the_next_paragraphs_start(Assert assert)
        {
            // Break 0, "Top" 1-3, a break 4, "Hello" 5-9, a break 10, "World" 11-15. The table replaces Hello.
            var seat = new Relay("Top\nHello\nWorld", 1).Seats[0];
            Select(seat, 5, 10);
            seat.Execute(Commands.Table(2, 2));
            assert.Equal(Paragraphs(seat), "Top|" + ParaText.Island + "|World", "the table took Hello's place, which it keeps hidden");
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 3);

            assert.IsFalse(TestDom.Arrow(surface, "ArrowDown", surface.QuerySelectorAll("[data-test=cell]")[0].FirstChild, 0), "ArrowDown is the browser's");
            var body = seat.Doc.Open(Doc.Body);
            var world = ParaText.Starts(body, seat.Specs)[2] + 1;
            assert.Equal(seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), world.ToString() + ".." + world.ToString(), "the caret is at World's start");
            TypeAtCaret(surface, "x");

            assert.Equal(Paragraphs(seat), "Top|" + ParaText.Island + "|xWorld", "the letter starts World");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]")[0].TextContent, "", "and no cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review round 2 (question at InputRouter.cs:265): the letter's keydown can come before the selectionchange
        // of the ArrowDown that put the caret into a cell. The keydown settles the armed move first, so the letter still
        // starts World. Fails if the keydown drops the armed move: the letter then types in the cell.
        [Test]
        public static void A_letter_before_the_selectionchange_of_ArrowDown_into_a_table_still_types_below_it(Assert assert)
        {
            // Break 0, "Top" 1-3, the table's break 4, the table 5, World's break 6, "World" 7-11.
            var seat = new Relay("Top\nWorld", 1).Seats[0];
            Select(seat, 4, 4);
            seat.Execute(Commands.Table(2, 2));
            assert.Equal(Paragraphs(seat), "Top|" + ParaText.Island + "|World", "the table sits between");
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 3);

            assert.IsFalse(TestDom.ArrowLate(surface, "ArrowDown", surface.QuerySelectorAll("[data-test=cell]")[0].FirstChild, 0), "ArrowDown is the browser's");
            assert.IsFalse(TestDom.Key(surface, "x", false), "the letter is the browser's");
            TypeAtCaret(surface, "x");

            assert.Equal(Paragraphs(seat), "Top|" + ParaText.Island + "|xWorld", "the letter starts World");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]")[0].TextContent, "", "and no cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review round 3 (question at InputRouter.cs:268): an Esc or a Tab whose keydown comes before the
        // selectionchange of ArrowDown into a cell. InputRouter hears the key first and settles the move below the table;
        // CellInput then reads the caret, not the key's target (the cell the focus still names), so neither picks the
        // table nor moves to another cell. Round 4 (question at TableTools.cs:265): Alt+F10 the same way, so it opens no
        // tools of the table the caret left. Fails if CellInput or TableTools goes by the key's target again.
        [Test]
        public static void An_Esc_Tab_or_Alt_F10_before_the_selectionchange_of_ArrowDown_into_a_table_acts_below_it(Assert assert)
        {
            var keys = new[] { "Escape", "Tab", "F10" };
            for (var k = 0; k < keys.Length; k++)
            {
                // Break 0, "Top" 1-3, the table's break 4, the table 5, World's break 6, "World" 7-11.
                var seat = new Relay("Top\nWorld", 1).Seats[0];
                Select(seat, 4, 4);
                seat.Execute(Commands.Table(2, 2));
                var stage = new Stage();
                var surface = stage.Mount(seat);
                surface.Focus();
                TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 3);
                var cell = surface.QuerySelectorAll("[data-test=cell]")[0];

                assert.IsFalse(TestDom.ArrowLate(surface, "ArrowDown", cell.FirstChild, 0), "ArrowDown is the browser's");
                // Tab is the body's now (it indents World's paragraph and stops the browser); Esc and Alt+F10 are left alone.
                var stopped = keys[k] == "F10" ? TestDom.KeyAlt(cell, "F10") : TestDom.Key(cell, keys[k], false);
                assert.IsTrue(stopped == (keys[k] == "Tab"), keys[k] + (keys[k] == "Tab" ? " is the body's, not the cell's" : " is not the cell's"));
                assert.Equal(seat.Selection.Path + " " + seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), Doc.Body + " 7..7", keys[k] + ": the caret is at World's start");
                assert.Equal(surface.QuerySelectorAll("[data-picked]").Length, 0, keys[k] + ": the table is not picked");
                assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
                stage.Clear();
            }
        }

        // PR #249 review round 6 (TableTools.cs): Alt+F10 reads the browser's selection in first (InputRouter.Sync), with
        // no table too. A move read in that way clears the last command's note, as its selectionchange does; that
        // selectionchange, coming after, sees no move. Fails if the note stays after the move.
        [Test]
        public static void A_move_Alt_F10_reads_in_clears_the_last_note(Assert assert)
        {
            var seat = new Relay("Hello\nWorld", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 1);
            seat.Status = "an old note";
            assert.IsTrue(stage.Note != "", "the stage has heard no clear yet");
            TestDom.Move(surface.ChildNodes[1].FirstChild.FirstChild, 2);
            assert.IsFalse(TestDom.KeyAlt(surface, "F10"), "Alt+F10 with no table is not the editor's");
            assert.Equal(seat.Status, "", "the move it reads in clears the note");
            assert.StrictEqual(stage.Note, "", "and the page is told at once, before the move's selectionchange");
            TestDom.SelectionChange();
            assert.Equal(seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), "9..9", "the caret is where it moved");
            assert.Equal(seat.Status, "", "and the note stays clear");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review round 9 (thread at InputTests.cs:899): Alt+F10 with no table and no caret move reads in
        // nothing new, so a note on show stays. Fails if Sync clears the note without checking the selection moved.
        [Test]
        public static void Alt_F10_with_no_move_keeps_the_shown_note(Assert assert)
        {
            var seat = new Relay("Hello\nWorld", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 1);
            TestDom.SelectionChange();
            seat.Status = "a shown note";
            assert.IsFalse(TestDom.KeyAlt(surface, "F10"), "Alt+F10 with no table is not the editor's");
            assert.Equal(seat.Status, "a shown note", "the caret did not move, so the note stays");
            assert.Equal(seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), "2..2", "and the caret is where it was");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review round 3 (thread at InputRouter.cs:355): ArrowDown into the cells of a table with no paragraph
        // after it puts the caret right after the table, in its paragraph; a letter there takes a paragraph of its own
        // (Commands.Type). Fails if the caret stays in the cell or the letter types beside the table.
        [Test]
        public static void ArrowDown_into_the_last_table_puts_the_caret_after_it_and_a_letter_types_below(Assert assert)
        {
            // Break 0, "Top" 1-3, the table's break 4, the table 5.
            var seat = new Relay("Top", 1).Seats[0];
            Select(seat, 4, 4);
            seat.Execute(Commands.Table(2, 2));
            assert.Equal(Paragraphs(seat), "Top|" + ParaText.Island, "the table is last");
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 3);

            assert.IsFalse(TestDom.Arrow(surface, "ArrowDown", surface.QuerySelectorAll("[data-test=cell]")[0].FirstChild, 0), "ArrowDown is the browser's");
            assert.Equal(seat.Selection.Path + " " + seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), Doc.Body + " 6..6", "the caret is right after the table");
            TypeAtCaret(surface, "x");

            assert.Equal(Paragraphs(seat), "Top|" + ParaText.Island + "|x", "the letter starts a paragraph below");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]")[0].TextContent, "", "and no cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review round 3 (thread at InputRouter.cs:367): an armed ArrowDown whose landing is not in a cell is the
        // browser's move: the selectionchange settles the caret where the browser put it. Fails if an armed move that
        // CrossTable leaves alone is not settled: the session keeps the caret above until some other key settles it.
        [Test]
        public static void An_ArrowDown_that_lands_in_a_paragraph_keeps_the_browsers_landing(Assert assert)
        {
            var seat = new Relay("Top\nWorld", 1).Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 3);

            // Break 0, "Top" 1-3, World's break 4, "World" 5-9: the landing is 7, settled before any other key.
            assert.IsFalse(TestDom.Arrow(surface, "ArrowDown", surface.ChildNodes[1].FirstChild.FirstChild, 2), "ArrowDown is the browser's");
            assert.Equal(seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), "7..7", "the selectionchange settled the browser's landing");
            TypeAtCaret(surface, "x");

            assert.Equal(Paragraphs(seat), "Top|Woxrld", "the letter types where the browser put the caret");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review (thread at InputRouter.cs:345): an Enter at the start of the paragraph after a table, undone,
        // leaves its break there, hidden. ArrowDown from above the table took that hidden break for the next paragraph's
        // and stopped before the visible one, in the table's paragraph. Fails if the letter lands anywhere but the start
        // of World.
        [Test]
        public static void ArrowDown_over_a_table_past_an_undone_Enter_types_at_the_next_paragraphs_start(Assert assert)
        {
            // Break 0, "Hello" 1-5, the table's break 6, the table 7, World's break 8, "World" 9-13.
            var seat = new Relay("Hello\nWorld", 1).Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Table(2, 2));
            Select(seat, 9, 9);
            seat.Execute(Commands.Enter);
            seat.Undo();
            assert.Equal(Paragraphs(seat), "Hello|" + ParaText.Island + "|World", "the Enter is undone");
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 5);

            assert.IsFalse(TestDom.Arrow(surface, "ArrowDown", surface.QuerySelectorAll("[data-test=cell]")[0].FirstChild, 0), "ArrowDown is the browser's");
            var body = seat.Doc.Open(Doc.Body);
            var world = ParaText.Starts(body, seat.Specs)[2] + 1;
            assert.Equal(seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), world.ToString() + ".." + world.ToString(), "the caret is at World's start");
            TypeAtCaret(surface, "x");

            assert.Equal(Paragraphs(seat), "Hello|" + ParaText.Island + "|xWorld", "the letter starts World");
            assert.Equal(surface.QuerySelectorAll("[data-test=cell]")[0].TextContent, "", "and no cell");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        // PR #249 review (thread at InputRouter.cs:354): an arrow CrossTable redirected returned before the note
        // cleanup, so "Nothing of yours to undo" stayed after the caret crossed the table. The table comes from the other
        // seat, so this one has nothing to undo. Fails if the note stays.
        [Test]
        public static void A_redirected_arrow_clears_the_last_commands_note(Assert assert)
        {
            var relay = new Relay("Hello\nWorld", 2);
            Select(relay.Seats[1], 6, 6);
            relay.Seats[1].Execute(Commands.Table(2, 2));
            relay.Drain();
            var seat = relay.Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            TestDom.Caret(surface.FirstChild.FirstChild.FirstChild, 5);
            assert.IsTrue(TestDom.KeyCtrl(surface, "z"), "Ctrl+Z is the editor's");
            assert.Equal(stage.Note, "Nothing of yours to undo", "an undo with no history says so");

            assert.IsFalse(TestDom.Arrow(surface, "ArrowDown", surface.QuerySelectorAll("[data-test=cell]")[0].FirstChild, 0), "ArrowDown is the browser's");

            assert.Equal(seat.Selection.From.ToString(), "9", "the caret crossed the table to the start of World");
            assert.Equal(stage.Note, "", "and the note went");
            assert.Equal(seat.Status, "", "in the session too");
            stage.Clear();
        }

        // The body's paragraphs as text, joined by "|". An undo hides items and keeps them, so the starts are read.
        // Observed: Tab in the body was ignored and the browser moved the focus into the first table cell.
        [Test]
        public static void Tab_in_a_bullet_item_raises_its_level_and_Shift_Tab_lowers_it_and_the_caret_stays_in_the_body(Assert assert)
        {
            var seat = new Relay("Hello", 1).Seats[0];
            Select(seat, 0, 0);
            seat.Execute(Commands.Block(SpecTable.List, "bullet"));
            Select(seat, 0, 0);
            var stage = new Stage();
            var surface = stage.Mount(seat);
            surface.Focus();
            var text = surface.FirstChild.FirstChild.FirstChild;
            DomShims.Selection().SetBaseAndExtent(text, 0, text, 0);

            assert.IsTrue(TestDom.Key(surface, "Tab", false), "Tab is the editor's: the browser does not move the focus");
            assert.Equal(LevelOf(seat), 2, "the item is one level deeper");
            assert.IsTrue(InBody(surface), "the caret is still in the body");

            assert.IsTrue(TestDom.Key(surface, "Tab", true), "Shift+Tab is the editor's");
            assert.Equal(LevelOf(seat), 1, "the item is back at the first level");
            assert.IsTrue(stage.Fault == null, stage.Fault == null ? "the editor shows its document" : stage.Fault);
            stage.Clear();
        }

        private static bool InBody(Element surface)
        {
            for (var node = DomShims.Selection().FocusNode; node != null; node = node.ParentNode) if (node == surface) return true;
            return false;
        }

        private static int LevelOf(Session seat)
        {
            var body = seat.Doc.Open(Doc.Body);
            var head = ParaText.Head(body, ParaText.Starts(body, seat.Specs)[0], seat.Specs);
            return SpecTable.LevelOf(body.Items[head].Props.Get(SpecTable.Level));
        }

        private static string Paragraphs(Session seat)
        {
            var body = seat.Doc.Open(Doc.Body);
            var starts = ParaText.Starts(body, seat.Specs);
            var text = "";
            for (var i = 0; i < starts.Count; i++) text += (i > 0 ? "|" : "") + ParaText.Text(body, starts[i], seat.Specs);
            return text;
        }

        // The first paragraph's text, a space, and its value of a paragraph property ("none" for none).
        private static string Shaped(Session seat, string key)
        {
            var body = seat.Doc.Open(Doc.Body);
            var start = ParaText.Starts(body, seat.Specs)[0];
            var head = ParaText.Head(body, start, seat.Specs);
            var value = head < 0 ? null : body.Items[head].Props.Get(key);
            return ParaText.Text(body, start, seat.Specs) + " " + (value ?? "none");
        }

        private static void Select(Session seat, int from, int to)
        {
            seat.Select(new Sel(new Pos(Doc.Body, from, Bias.Before), new Pos(Doc.Body, to, Bias.Before)));
        }

        // One key at a place in the first paragraph's text.
        private static void Type(Element surface, int at, string letter)
        {
            var text = surface.FirstChild.FirstChild.FirstChild;
            DomShims.Selection().SetBaseAndExtent(text, at, text, at);
            TypeAtCaret(surface, letter);
        }

        // One key, as Chromium plays it: the caret is in place, the browser asks ("beforeinput"),
        // and unless that was stopped it changes the text itself and tells ("input").
        private static void TypeAtCaret(Element surface, string letter)
        {
            var selection = DomShims.Selection();
            var text = selection.FocusNode;
            var at = selection.FocusOffset;
            if (TestDom.Fire(surface, "beforeinput", "insertText", letter)) return;

            var old = text.TextContent;
            text.TextContent = old.Substring(0, at) + letter + old.Substring(at);
            selection.SetBaseAndExtent(text, at + 1, text, at + 1);
            TestDom.Fire(surface, "input", "insertText", letter);
        }
    }
}
