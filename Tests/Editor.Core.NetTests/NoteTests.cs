namespace Editor.Core.NetTests
{
    using System;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // The note object and the cross-flow meet. A note owns the
    // flow "b/<id>". A delete over the note and an edit in that flow, made without seeing each
    // other, meet: the note shows struck, with the edit in it, never hidden.
    public class NoteTests
    {
        // "Hello world": the break is item 0, "Hello" 1-5, the space 6. A's note goes in at 6,
        // so "o" is 5, the note 6 and the space 7.
        private const string Hello = "Hello world";

        // Hand row "note-A, then note-text-A": the note and its text reach both seats. A Retext of
        // a flow nobody made, such as a new table cell, reads it as empty: no text
        // makes no flow anywhere, and text makes it on both seats, never on one only.
        // Fails if Object does not fill the note's own flow, Retext writes the wrong diff, or
        // Retext opens a flow on its own seat.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_note_and_its_new_text_reach_both_seats()
        {
            var room = WithNote();
            Assert.Equal("A.1 live note", room.Notes());
            room.AllRead(Hello, 2);

            room.At("B").Execute(Commands.Retext("b/A.1", "note!"));
            Assert.Equal("A.1 live note!", room.Notes());
            room.AllRead(Hello, 3);

            room.At("A").Execute(Commands.Retext("b/A.9", ""));
            Assert.DoesNotContain(room.At("A").Doc.Flows, f => f.Path == "b/A.9");
            room.AllRead(Hello, 3);
            room.At("A").Execute(Commands.Retext("b/A.9", "x"));
            room.AllRead(Hello, 4);
        }

        // A paragraph's text counts a note as U+FFFC, so a literal
        // U+FFFC that comes in as text becomes U+FFFD at every entry: Markdown, Html, DocJson and a
        // plain paste. Fails if an entry lets it through as a character the unit walk would read
        // as a note.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_literal_object_mark_in_text_comes_in_as_a_replacement_character_at_every_entry()
        {
            Assert.Equal("\na�b", Reconcile.Content(Markdown.Read("a￼b").Items));
            Assert.Equal("\na�b", Reconcile.Content(new Html(AngleMarkup.Parse, SpecTable.Standard()).Read("<p>a￼b</p>").Items));
            var doc = DocJson.Read("{\"flows\":[{\"path\":\"b\",\"runs\":[{\"break\":1},{\"text\":\"a\\ufffcb\"}]}]}");
            Assert.Equal("\na�b", Reconcile.Content(doc.Open(Doc.Body).Items));

            var room = new Room("ab");
            room.Selects("A", 3, 3);
            room.At("A").Paste(null, "x￼y");
            room.AllRead("abx�y", 2);
        }

        // In both commit orders: A deletes across the note while B, unseen, types in it. The
        // note shows struck with B's text; Accept then hides it, Keep makes it live again.
        // Fails without the cross-flow meet (the note is hidden), or if a Set loses its list.
        [Fact]
        [Trait("Priority", "P0")]
        public void S6_a_delete_across_a_note_and_an_edit_in_it_leave_the_note_struck_with_the_edit()
        {
            foreach (var first in new[] { "A", "B" })
            {
                foreach (var accept in new[] { true, false })
                {
                    var room = WithNote();
                    room.Selects("A", 5, 8);
                    Crossing(room, first, s => s.Execute(Commands.Delete), Edit("note!"));

                    Assert.Equal("A.1 struck note!", room.Notes());
                    Assert.Equal("o ", room.Struck());
                    room.AllRead(Hello, 4);

                    room.Selects("A", 6, 6);
                    room.At("A").Execute(accept ? (Command)Commands.Accept : Commands.Keep);
                    Assert.Equal(accept ? "A.1 hidden note!" : "A.1 live note!", room.Notes());
                    room.AllRead(accept ? "Hellworld" : Hello, 5);
                }
            }
        }

        // Undo row "my note insert | typed in its note": A's undo meets B's edit, which it never
        // saw when the step was made, so the note shows struck, with B's text.
        // Fails if Own does not list the note on the step's inverse Set (it is hidden then).
        [Fact]
        [Trait("Priority", "P0")]
        public void An_undo_of_my_note_after_another_seat_typed_in_it_leaves_it_struck()
        {
            var room = WithNote();
            room.At("B").Execute(Commands.Retext("b/A.1", "noXte"));
            room.AllRead(Hello, 3);

            room.At("A").Undo();
            Assert.Equal("A.1 struck noXte", room.Notes());
            room.AllRead(Hello, 4);
        }

        // In both commit orders: A moves Three, which holds the note, above Two. Offline,
        // A deletes Three at its new place, or deleted it before the move, while B types in the
        // note. The note shows struck at the new place, with B's text.
        // Fails if a Set loses its object list through a Move, or the meet misses it.
        [Fact]
        [Trait("Priority", "P0")]
        public void M19_a_note_in_a_moved_paragraph_deleted_against_an_edit_in_it_shows_struck_at_its_new_place()
        {
            foreach (var first in new[] { "A", "B" })
            {
                foreach (var deleteFirst in new[] { false, true })
                {
                    // Break 0, "One" 1-3, break 4, "Two" 5-7, break 8, "Th" 9-10, the note 11, "ree" 12-14.
                    var room = new Room("One\nTwo\nThree");
                    room.Selects("A", 11, 11);
                    room.At("A").Execute(Commands.Object("note", "note"));
                    var before = 2;
                    if (!deleteFirst)
                    {
                        // Three is now 4..11 above Two: break 4, "Th" 5-6, the note 7, "ree" 8-10.
                        room.At("A").Execute(Commands.MoveUp);
                        before = 3;
                    }

                    room.AllRead(deleteFirst ? "One¶Two¶Three" : "One¶Three¶Two", before);
                    room.Selects("A", deleteFirst ? 9 : 5, deleteFirst ? 15 : 11);
                    Action<Session> delete = s => s.Execute(Commands.Delete);
                    if (deleteFirst) delete = s => { s.Execute(Commands.Delete); s.Execute(Commands.MoveUp); };
                    Crossing(room, first, delete, Edit("note!"));

                    Assert.Equal("A.1 struck note!", room.Notes());
                    Assert.Equal("Three", room.Struck());
                    room.AllRead("One¶Three¶Two", 5);
                }
            }
        }

        // Two notes: A.2 at 3 and A.1 at 7 ("He", A.2, "llo", A.1, " world"). A delete over both
        // meets B's edit in the second; a delete over A.2 alone does not meet an edit in A.1.
        // Fails if a Set lists only the first object in its range, or an edit in one note meets
        // a delete that holds another (the path's segments are not checked).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_delete_meets_an_edit_in_any_note_it_holds_and_in_no_other()
        {
            foreach (var both in new[] { true, false })
            {
                var room = WithNote();
                room.Selects("A", 3, 3);
                room.At("A").Execute(Commands.Object("note", "note"));
                room.Selects("A", both ? 2 : 3, both ? 8 : 4);
                Crossing(room, "A", s => s.Execute(Commands.Delete), Edit("note!"));

                Assert.Equal(both ? "A.2 struck note; A.1 struck note!" : "A.2 hidden note; A.1 live note!", room.Notes());
                Assert.Equal(both ? "ello" : "", room.Struck());
                room.AllRead(Hello, 5);
            }
        }

        // Typing "abc" in the note, as the island editor does (one typed
        // Retext a letter), then Undo: the caret goes after the note, in the body, and both seats
        // read "note" again. Fails if Session.After puts the caret in the note's flow
        // ("b/A.1" at 8): the view read 8 as a body offset and threw, and the undo was never sent.
        [Fact]
        [Trait("Priority", "P1")]
        public void Undoing_typing_in_a_note_puts_the_caret_after_the_note_and_both_seats_agree()
        {
            var room = WithNote();
            var seat = room.At("A");
            foreach (var text in new[] { "notea", "noteab", "noteabc" }) seat.Execute(Commands.Retext("b/A.1", text), Origins.Typed);
            Assert.Equal("A.1 live noteabc", room.Notes());

            seat.Undo();
            Assert.Equal("b 7 7", seat.Selection.Path + " " + seat.Selection.From + " " + seat.Selection.To);
            Assert.Equal("A.1 live note", room.Notes());
            room.AllRead(Hello, 6);
        }

        // The step-2 adjacent find: undoing the note's insert puts the caret where the note was
        // (the end of what the undo hid in the body), not at the note's own text end read as a
        // body offset (5). Fails if Session.After takes the flow of the step's first op.
        [Fact]
        [Trait("Priority", "P1")]
        public void Undoing_a_note_insert_puts_the_caret_where_the_note_was()
        {
            var room = WithNote();
            var seat = room.At("A");
            seat.Undo();
            Assert.Equal("b 7 7", seat.Selection.Path + " " + seat.Selection.From + " " + seat.Selection.To);
            room.AllRead(Hello, 3);
        }

        // A's note "note" at 6, committed as version 2.
        private static Room WithNote()
        {
            var room = new Room(Hello);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Object("note", "note"));
            return room;
        }

        // The seat makes A's note read text, as note-text does.
        private static Action<Session> Edit(string text)
        {
            return s => s.Execute(Commands.Retext("b/A.1", text));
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
