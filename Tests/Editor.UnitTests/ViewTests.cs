namespace Editor.UnitTests
{
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>What the editor draws for a document.</summary>
    [TestFixture]
    public class ViewTests
    {
        [Test]
        public static void Bold_text_is_drawn_with_the_bold_class_and_a_struck_piece_as_a_del(Assert assert)
        {
            // A deletes "big " and B types "X" inside it without seeing that, so "biXg " is
            // struck. Then A makes "Hello" bold.
            var relay = new Relay("Hello big world", 2);
            var seat = relay.Seats[0];
            Select(seat, 7, 11);
            seat.Execute(Commands.Delete);
            Select(relay.Seats[1], 9, 9);
            relay.Seats[1].Execute(Commands.Type("X"));
            relay.Drain();
            Select(seat, 1, 6);
            seat.Execute(Commands.Toggle(SpecTable.Bold));

            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.Equal(surface.ChildNodes.Length, 1, "one paragraph is drawn");
            assert.Equal(
                surface.FirstChild.As<Element>().OuterHTML,
                "<p><span class=\"bold\">Hello</span><span> </span><del data-test=\"struck\">biXg </del><span>world</span></p>",
                "a run for each look: bold text has the bold class, the struck piece is a del, plain text has neither");

            stage.Clear();
        }

        // A paragraph is drawn with the look of its break: a heading's break gives
        // it the heading class, a plain break none. Slice 3 step 3 adds data-heading for a level
        // other than 1, which the H2 rule draws. Fails if the view stops giving a paragraph the
        // look of its break.
        [Test]
        public static void A_heading_is_drawn_as_a_paragraph_with_the_heading_class(Assert assert)
        {
            var relay = new Relay("Hello big world", 1);
            var seat = relay.Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Enter);
            var edit = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("Hello", "## Hello") });
            assert.IsTrue(edit.Error == null, "the heading Edit is made");

            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.Equal(
                surface.InnerHTML,
                "<p class=\"heading\" data-heading=\"2\"><span>Hello</span></p><p><span> big world</span></p>",
                "the heading's paragraph has the heading class; the plain one after it has no class");

            stage.Clear();
        }

        // Step 3, the <p> data split. A paragraph is drawn with its paragraph rows only, each
        // value but on as data-<name> too; a run with its character rows only, and text that
        // differs only in paragraph rows is one run. Fails if a <p> draws a character row (the
        // colour on a break gave <p class="color">), drops data-list, or a run draws a paragraph
        // row or splits on one ("X" typed in the list item has no list row).
        [Test]
        public static void A_paragraph_draws_its_paragraph_rows_and_a_run_its_character_rows(Assert assert)
        {
            var relay = new Relay("Hello big world", 1);
            var seat = relay.Seats[0];
            Select(seat, 6, 6);
            seat.Execute(Commands.Enter);
            Select(seat, 3, 10);
            seat.Execute(Commands.Mark(SpecTable.Color, "red"));
            Select(seat, 6, 17);
            seat.Execute(Commands.Mark(SpecTable.List, "number"));
            Select(seat, 12, 12);
            seat.Execute(Commands.Type("X"));

            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.Equal(
                surface.InnerHTML,
                "<p><span>He</span><span class=\"color\" data-color=\"red\">llo</span></p>"
                    + "<p class=\"list\" data-list=\"number\"><span class=\"color\" data-color=\"red\"> bi</span><span>g Xworld</span></p>",
                "the list item's <p> has the list row and no colour; its runs have the colour and no list row");

            stage.Clear();
        }

        // Seat 0's Enter at the top, X typed in the new line by seat 1, then seat 0's undo:
        // X lies ahead of a hidden first break, which holds the line's shape. A bullet there is
        // drawn on X's paragraph. Fails if the view draws that line without the shape of its
        // hidden break (a plain <p> with the bullet set).
        [Test]
        public static void The_line_ahead_of_a_hidden_first_break_is_drawn_with_the_shape_of_that_break(Assert assert)
        {
            var relay = new Relay("Hello big world", 2);
            var seat = relay.Seats[0];
            Select(seat, 1, 1);
            seat.Execute(Commands.Enter);
            relay.Drain();
            Select(relay.Seats[1], 1, 1);
            relay.Seats[1].Execute(Commands.Type("X"));
            relay.Drain();
            seat.Undo();
            relay.Drain();
            Select(seat, 2, 2);
            seat.Execute(Commands.Block(SpecTable.List, "bullet"));
            relay.Drain();

            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.Equal(
                surface.InnerHTML,
                "<p class=\"list\" data-list=\"bullet\"><span>X</span></p><p><span>Hello big world</span></p>",
                "X's paragraph has the list row of the hidden break ahead of it");

            stage.Clear();
        }

        // Step 4. A link is a run with the link class and its address as data-link, not an <a>:
        // a click would navigate. Text typed at its end is a run of its own. Fails if the view
        // does not draw the link row.
        [Test]
        public static void A_link_is_drawn_as_a_run_with_its_address(Assert assert)
        {
            var relay = new Relay("Hello big world", 1);
            var seat = relay.Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Mark(SpecTable.Link, "https://example.test"));
            Select(seat, 10, 10);
            seat.Execute(Commands.Type("s"));

            var stage = new Stage();
            var surface = stage.Mount(seat);

            assert.Equal(
                surface.InnerHTML,
                "<p><span>Hello </span><span class=\"link\" data-link=\"https://example.test\">big</span><span>s world</span></p>",
                "the link is a span with its address; the text typed at its end is plain");

            stage.Clear();
        }

        // Slice 3 step 6. A note is an island holding its id, type and the text of the flow it
        // owns; a struck one sits in a del. B's view is mounted before the edits, so A's new
        // note text reaches it as a change in another flow only. Fails if the view draws no
        // island, does not split the run at it, keeps the old text (no redraw past the body,
        // Touched.Beyond), or draws a struck note outside a del.
        [Test]
        public static void A_note_is_an_island_with_its_text_and_a_struck_one_sits_in_a_del(Assert assert)
        {
            var relay = new Relay("Hello world", 2);
            var a = relay.Seats[0];
            var stage = new Stage();
            var surface = stage.Mount(relay.Seats[1]);

            Select(a, 6, 6);
            a.Execute(Commands.Object("note", "note"));
            relay.Drain();
            a.Execute(Commands.Retext("b/A.1", "note!"));
            relay.Drain();
            var island = "<span contenteditable=\"false\" data-test=\"object\" class=\"ed-island\" data-type=\"note\" data-id=\"A.1\" data-text=\"note!\"></span>";
            assert.Equal(surface.InnerHTML, "<p><span>Hello</span>" + island + "<span> world</span></p>", "the note is an island between two runs, with its new text");

            // A deletes "o", the note and the space while B, unseen, types in the note.
            Select(a, 5, 8);
            a.Execute(Commands.Delete);
            relay.Seats[1].Execute(Commands.Retext("b/A.1", "note!?"));
            relay.Drain();
            assert.Equal(
                surface.InnerHTML,
                "<p><span>Hell</span><del data-test=\"struck\">o</del><del data-test=\"struck\">" + island.Replace("note!", "note!?")
                    + "</del><del data-test=\"struck\"> </del><span>world</span></p>",
                "the note shows struck, in a del, with B's text");

            stage.Clear();
        }

        // Slice 3 step 6, changed by slice 5 step 1. The caret never goes into an island, where
        // the browser cannot type. A paragraph that begins with a struck note has the del first;
        // the caret at its start is before the note: the paragraph's own point ahead of the del,
        // since the note is one unit (it used to go into the text after the note). Fails if ToDom
        // takes the first run with a child for the caret (the island inside the del), or skips
        // the note as if it had no width.
        [Test]
        public static void The_caret_at_the_start_of_a_paragraph_that_begins_with_a_struck_note_goes_before_the_note(Assert assert)
        {
            // Break 0, the note 1, "Hello" 2-6. A deletes the note while B, unseen, types in it.
            var relay = new Relay("Hello", 2);
            var a = relay.Seats[0];
            Select(a, 1, 1);
            a.Execute(Commands.Object("note", "note"));
            relay.Drain();
            Select(a, 1, 2);
            a.Execute(Commands.Delete);
            relay.Seats[1].Execute(Commands.Retext("b/A.1", "note!"));
            relay.Drain();

            var stage = new Stage();
            var surface = stage.Mount(a);
            var selection = DomShims.Selection();
            var hello = surface.FirstChild.LastChild.FirstChild;
            selection.SetBaseAndExtent(hello, 0, hello, 0);

            // Enter before the note: the new paragraph begins with it.
            Select(a, 1, 1);
            a.Execute(Commands.Enter);

            var island = "<span contenteditable=\"false\" data-test=\"object\" class=\"ed-island\" data-type=\"note\" data-id=\"A.1\" data-text=\"note!\"></span>";
            assert.Equal(surface.InnerHTML, "<p><br></p><p><del data-test=\"struck\">" + island + "</del><span>Hello</span></p>", "the struck note begins the second paragraph");
            var paragraph = surface.LastChild;
            assert.IsTrue(selection.AnchorNode == paragraph && selection.FocusNode == paragraph, "the caret is a point of the paragraph, not in the note or the text after it");
            assert.Equal(selection.FocusOffset, 0, "ahead of the note's del");

            stage.Clear();
        }

        private static void Select(Session seat, int from, int to)
        {
            seat.Select(new Sel(new Pos(Doc.Body, from, Bias.Before), new Pos(Doc.Body, to, Bias.Before)));
        }
    }
}
