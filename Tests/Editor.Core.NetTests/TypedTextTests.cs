namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "typed text to ops": a paragraph that now reads differently becomes an Insert of
    // the new characters and a Set that hides the removed ones. The lines are the ones the demo
    // page's ops log showed for the same keys.
    public class TypedTextTests
    {
        private const string Seed = "Hello big world";

        [Fact]
        [Trait("Priority", "P0")]
        public void Typed_text_is_inserted_where_it_lands_and_a_removed_character_is_hidden_where_it_sits()
        {
            var seat = new TypingSeat(Seed);

            seat.Reads("Hello big worldh");
            seat.Reads("Hello big worldhi");
            seat.Reads("Hello big worldh");

            // In the middle: Backspace takes the "b", then Delete takes the "i" that follows the hidden "b".
            seat.Reads("Hello ig worldh");
            seat.Reads("Hello g worldh");

            Assert.Equal(
                new[]
                {
                    "Insert b@16 \"h\"", "Insert b@17 \"i\"", "Set b 17..18 deleted:A.1=1",
                    "Set b 7..8 deleted:A.2=1", "Set b 8..9 deleted:A.3=1",
                },
                seat.Committed);
            Assert.Equal("Hello g worldh", seat.Text);

            // The break, the 15 seeded characters, "h", and "i": hidden, never removed.
            Assert.Equal(18, seat.ItemCount);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Typing_over_all_the_text_is_one_batch_with_an_insert_and_one_set_over_the_old_text()
        {
            var seat = new TypingSeat(Seed);

            seat.Reads("Q");

            Assert.Equal(new[] { "Insert b@1 \"Q\"; Set b 2..17 deleted:A.1=1" }, seat.Committed);
            Assert.Equal("Q", seat.Text);
            Assert.Equal(17, seat.ItemCount);
        }

        // The Tester's first case: "b" typed just before the struck "bZig " goes in at the caret,
        // live and ahead of the word, and the "r" typed next goes after it. Fails if the
        // read-back diff ignores the caret: it then matches the typed "b" to the struck one and
        // puts it after that, and the "r" lands between them, so the live text reads "rb".
        [Fact]
        [Trait("Priority", "P1")]
        public void A_letter_typed_just_before_a_struck_word_that_starts_with_it_lands_at_the_caret_ahead_of_the_word()
        {
            var room = new Room(Seed);
            room.Stall("B");
            room.Selects("A", 7, 11);
            room.At("A").Execute(Commands.Delete);
            room.Selects("B", 8, 8);
            room.At("B").Execute(Commands.Type("Z"));
            room.Unstall("B");

            room.Reads("A", "Hello bbZig world", 7);
            room.Reads("A", "Hello brbZig world", 8);

            Assert.Equal(new[] { "A#2 3→4 Insert b@7 \"b\"", "A#3 4→5 Insert b@8 \"r\"" }, room.Committed.GetRange(2, 2));
            Assert.Equal("1..9 -; 9..14 1; 14..19 -", room.Runs("struck:A.1"));
            room.AllRead("Hello brbZig world", 5);
        }

        // The Tester's second case: "l" typed at the end of the bold "Hel", where a plain "l"
        // follows, goes in at the caret and is bold, as the browser types it into the bold run.
        // Fails if the diff ignores the caret: the "l" then lands after the plain "l", plain.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_letter_typed_at_the_end_of_a_bold_run_before_the_same_letter_lands_at_the_caret_and_is_bold()
        {
            var room = new Room(Seed, new SetOp(Doc.Body, 1, 4, SpecTable.Bold, SpecTable.On));

            room.Reads("A", "Helllo big world", 4);

            Assert.Equal(new[] { "A#1 1→2 Insert b@4 \"l\" bold=1" }, room.Committed);
            Assert.Equal("Hell", room.Bold());
            room.AllRead("Helllo big world", 2);
        }

        // The same for a delete: Backspace after the bold "l" of "Hello" ("Hel" bold) takes that
        // "l", so the bold run is one letter shorter. Fails if the diff ignores the caret: it
        // then hides the plain "l" after it, and the bold run stays "Hel".
        [Fact]
        [Trait("Priority", "P1")]
        public void Backspace_at_the_end_of_a_bold_run_before_the_same_letter_hides_the_bold_letter()
        {
            var room = new Room(Seed, new SetOp(Doc.Body, 1, 4, SpecTable.Bold, SpecTable.On));

            room.Reads("A", "Helo big world", 2);

            Assert.Equal(new[] { "A#1 1→2 Set b 3..4 deleted:A.1=1" }, room.Committed);
            Assert.Equal("He", room.Bold());
            room.AllRead("Helo big world", 2);
        }

        // Typing over a selection that starts with the typed letter: "l" over
        // the "ll" of "Hello". The read-back sees only the text and the caret after, not where
        // the selection started, so it keeps the first old "l" and hides the second. The text
        // reads right; the kept "l" is the old item, with its look and address, not a new one.
        // The exact rule (the prefix ends at the selection's start, the suffix at the caret)
        // would insert one new "l" and hide both: "Insert b@3 \"l\"; Set b 4..6 deleted:A.1=1".
        [Fact]
        [Trait("Priority", "P1")]
        public void Typing_a_letter_over_a_selection_that_starts_with_it_keeps_the_first_old_letter()
        {
            var room = new Room(Seed);

            room.Reads("A", "Helo big world", 3);

            Assert.Equal(new[] { "A#1 1→2 Set b 4..5 deleted:A.1=1" }, room.Committed);
            room.AllRead("Helo big world", 2);
        }

        // Slice 4 step 2: a seat holds others' ops while its user composes (an IME), so nothing
        // redraws under the composition. B's "X" waits; A's composed text reads back against the
        // view A still shows, goes out at once, and the release takes the "X" in. Fails if a
        // release keeps the held ops (A never gets the "X"), or if A's read-back is not crossed
        // with what it holds (the composed text lands one character early, before the "d").
        [Fact]
        [Trait("Priority", "P1")]
        public void A_seat_that_holds_while_composing_sends_its_text_and_takes_in_what_it_held_on_release()
        {
            var room = new Room(Seed);
            room.At("A").Hold = true;
            room.Selects("B", 1, 1);
            room.At("B").Execute(Commands.Type("X"));
            Assert.Equal(1, room.At("A").Held);

            room.Reads("A", "Hello big world日本");
            Assert.Equal("Hello big world日本", ParaText.Text(room.At("A").Doc.Open(Doc.Body), 0, SpecTable.Standard()));
            room.At("A").Hold = false;

            Assert.Equal(new[] { "B#1 1→2 Insert b@1 \"X\"", "A#1 2→3 Insert b@17 \"日本\"" }, room.Committed);
            Assert.Equal(0, room.At("A").Held);
            room.AllRead("XHello big world日本", 3);
        }

        // Pending marks (Ctrl+B at a caret) go to a composition's text, which
        // End reads back with them, but not to other text the browser changes, such as a
        // spell-check fix: that takes the look of the text it replaces. Fails if the plain
        // read-back takes the pending marks again (the fixed "he" of "the" turns bold, as row
        // spell-a1 showed before the fix), or if the read-back with marks drops them.
        [Fact]
        [Trait("Priority", "P1")]
        public void Pending_marks_go_to_a_composition_read_back_but_not_to_a_spell_check_fix()
        {
            var spell = new Room("teh");
            spell.Selects("A", 4, 4);
            spell.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            spell.Reads("A", "the");

            Assert.Equal(new[] { "A#1 1→2 Insert b@2 \"he\"; Set b 4..6 deleted:A.1=1" }, spell.Committed);
            Assert.Equal("", spell.Bold());
            spell.AllRead("the", 2);

            var ime = new Room("abc");
            ime.Selects("A", 4, 4);
            ime.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            ime.At("A").ReadBack(Doc.Body, 0, "abc日本", 5, ime.At("A").Marks);

            Assert.Equal(new[] { "A#1 1→2 Insert b@4 \"日本\" bold=1" }, ime.Committed);
            Assert.Equal("日本", ime.Bold());
            ime.AllRead("abc日本", 2);
        }

        // PR #229 review (TypedTextTests.cs:127): a read-back whose text holds a character Clean
        // drops ahead of the caret (a carriage return, a NUL) counts the caret in what is left, so
        // the X lands after "Hel" and the committed caret sits right after it. Fails if the caret
        // counts the dropped characters (it lands after the next "l"), or the X lands elsewhere.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_read_back_that_drops_characters_before_the_caret_commits_the_caret_after_the_typed_text()
        {
            var room = new Room(Seed);

            room.Reads("A", "He\rl\0Xlo big world", 6);

            Assert.Equal(new[] { "A#1 1→2 Insert b@4 \"X\"" }, room.Committed);
            room.AllRead("HelXlo big world", 2);
            var caret = room.At("A").Selection;
            Assert.Equal(Doc.Body, caret.Head.Path);
            Assert.Equal(5, caret.Anchor.Offset);
            Assert.Equal(5, caret.Head.Offset);
        }

        // Seat A and an authority joined with no delay, as on the demo page. It records each
        // committed batch as its ops-log text.
        private sealed class TypingSeat
        {
            public readonly List<string> Committed = new List<string>();

            private readonly SpecTable specs = SpecTable.Standard();
            private readonly Session session;

            public TypingSeat(string seed)
            {
                var caret = Sel.Caret(Doc.Body, 1);
                var authority = new Authority(new Doc(), 0, this.specs);
                authority.Submit(new Batch(
                    "seed#1", "seed", "seed", 0, new Op[] { new InsertOp(Doc.Body, 1, Item.Chars(seed, Props.Empty)) }, caret, caret, "seed"));

                this.session = new Session("A", "user-A", authority.Doc.Clone(), authority.Version, this.specs);
                this.session.Outgoing += authority.Submit;
                authority.Acked += this.session.Ack;
                authority.Committed += (batch, version) =>
                {
                    var ops = new List<string>();
                    foreach (var op in batch.Ops) ops.Add(op.Describe());
                    this.Committed.Add(string.Join("; ", ops));
                };
            }

            public string Text { get { return ParaText.Text(this.session.Doc.Open(Doc.Body), 0, this.specs); } }

            public int ItemCount { get { return this.session.Doc.Open(Doc.Body).Items.Count; } }

            // The first paragraph now reads this, with the caret at its end: what the view reports after a key.
            public void Reads(string text)
            {
                this.session.ReadBack(Doc.Body, 0, text, text.Length);
            }
        }
    }
}
