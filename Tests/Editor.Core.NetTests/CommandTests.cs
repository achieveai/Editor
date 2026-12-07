namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Xunit;

    // Contract "a command is composed of the two ops": Enter is an Insert of a break, a join
    // hides that break, typing over a selection is one batch, and bold is a Set or, at a caret,
    // a look the next typed text takes. The lines read as the demo page's ops log shows them.
    // Seat B only follows: every fact ends with both seats agreeing.
    public class CommandTests
    {
        // The break is item 0, "Hello" items 1 to 5, and "world" items 11 to 15.
        private const string Seed = "Hello big world";

        [Fact]
        [Trait("Priority", "P0")]
        public void Enter_starts_a_paragraph_and_Backspace_or_Delete_at_its_edge_joins_the_two_again()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 6, 6);
            seat.Execute(Commands.Enter);
            room.AllRead("Hello¶ big world", 2);

            // The caret went to the start of the new paragraph, where Backspace takes the break.
            seat.Execute(Commands.Backspace);
            room.AllRead("Hello big world", 3);

            seat.Execute(Commands.Enter);
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Delete);

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Insert b@6 \"¶\"", "A#2 2→3 Set b 6..7 deleted:A.1=1",
                    "A#3 3→4 Insert b@6 \"¶\"", "A#4 4→5 Set b 6..7 deleted:A.2=1",
                },
                room.Committed);
            room.AllRead("Hello big world", 5);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Typing_over_a_selection_that_spans_two_paragraphs_is_one_batch_and_leaves_one_paragraph()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Enter);

            // From after "He" to after " big" in the next paragraph.
            room.Selects("A", 3, 11);
            seat.Execute(Commands.Type("X"));

            Assert.Equal("A#2 2→3 Insert b@3 \"X\"; Set b 4..12 deleted:A.1=1", room.Committed[1]);
            room.AllRead("HeX world", 3);

            // The caret sits after the typed text.
            Assert.Equal(4, seat.Selection.From);
            Assert.Equal(4, seat.Selection.To);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Bold_toggles_on_a_selection_and_at_a_caret_it_waits_for_the_next_typed_text_unless_the_caret_moves()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            var bold = Commands.Toggle(SpecTable.Bold);

            // On, then off again because all of the selection is bold.
            room.Selects("A", 11, 16);
            seat.Execute(bold);
            seat.Execute(bold);

            // At a caret the document stays as it is, and the next typed text is bold.
            room.Selects("A", 6, 6);
            seat.Execute(bold);
            Assert.Equal(2, room.Committed.Count);
            Assert.Equal(SpecTable.On, seat.Marks.Get(SpecTable.Bold));
            seat.Execute(Commands.Type("x"));

            // A caret that moves drops it: the text typed there is plain.
            room.Selects("A", 3, 3);
            seat.Execute(bold);
            room.Selects("A", 2, 2);
            Assert.Null(seat.Marks);
            seat.Execute(Commands.Type("y"));

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Set b 11..16 bold=1", "A#2 2→3 Set b 11..16 bold=null",
                    "A#3 3→4 Insert b@6 \"x\" bold=1", "A#4 4→5 Insert b@2 \"y\"",
                },
                room.Committed);
            room.AllRead("Hyellox big world", 5);
        }

        // PR #229 marks. Superscript and subscript never meet: turning one on takes the other off,
        // in the same edit over a selection, and from the pending marks at a caret. Clear
        // formatting takes every mark and the colour off a selection, one Set for each the
        // selection has, and keeps its link; at a caret the next typed text is plain. Fails if
        // Toggle leaves both on or writes a Set for a key the text lacks, or if Clear misses a
        // mark, writes a needless Set or drops the link.
        [Fact]
        [Trait("Priority", "P0")]
        public void Superscript_and_subscript_exclude_each_other_and_Clear_takes_every_mark_off_but_the_link()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            room.Selects("A", 11, 16);
            seat.Execute(Commands.Toggle(SpecTable.Super));
            seat.Execute(Commands.Toggle(SpecTable.Sub));
            seat.Execute(Commands.Toggle(SpecTable.Italic));
            room.Selects("A", 11, 13);
            seat.Execute(Commands.Mark(SpecTable.Color, "red"));
            room.Selects("A", 11, 16);
            seat.Execute(Commands.Link("https://x.io"));
            seat.Execute(Commands.Clear);

            room.Selects("A", 6, 6);
            seat.Execute(Commands.Toggle(SpecTable.Super));
            seat.Execute(Commands.Toggle(SpecTable.Sub));
            Assert.Equal(SpecTable.On, seat.Marks.Get(SpecTable.Sub));
            Assert.Null(seat.Marks.Get(SpecTable.Super));
            seat.Execute(Commands.Toggle(SpecTable.Highlight));
            seat.Execute(Commands.Clear);
            seat.Execute(Commands.Type("x"));

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Set b 11..16 sup=1", "A#2 2→3 Set b 11..16 sub=1; Set b 11..16 sup=null",
                    "A#3 3→4 Set b 11..16 italic=1", "A#4 4→5 Set b 11..13 color=red", "A#5 5→6 Set b 11..16 link=https://x.io",
                    "A#6 6→7 Set b 11..16 italic=null; Set b 11..16 sub=null; Set b 11..16 color=null", "A#7 7→8 Insert b@6 \"x\"",
                },
                room.Committed);
        }

        // Mark sets a value: on a selection one Set; at a caret the next typed text takes it, and
        // a null takes it off, even where the text before the caret has it. Bold twice at a caret
        // is plain again. Fails if a range Set carries On, or a caret ignores the value.
        [Fact]
        [Trait("Priority", "P0")]
        public void Mark_sets_a_value_on_a_selection_and_at_a_caret_the_next_typed_text_takes_it_or_loses_it()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            var red = Commands.Mark(SpecTable.Color, "red");
            var bold = Commands.Toggle(SpecTable.Bold);

            room.Selects("A", 7, 10);
            seat.Execute(red);
            room.Selects("A", 6, 6);
            seat.Execute(red);
            seat.Execute(Commands.Type("XY"));

            // After the red "XY": no colour, then type.
            seat.Execute(red);
            seat.Execute(Commands.Mark(SpecTable.Color, null));
            seat.Execute(Commands.Type("Z"));

            room.Selects("A", 3, 3);
            seat.Execute(bold);
            seat.Execute(bold);
            seat.Execute(Commands.Type("W"));

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Set b 7..10 color=red", "A#2 2→3 Insert b@6 \"XY\" color=red",
                    "A#3 3→4 Insert b@8 \"Z\"", "A#4 4→5 Insert b@3 \"W\"",
                },
                room.Committed);
            room.AllRead("HeWlloXYZ big world", 5);
        }

        // Look-forward. At the start of a paragraph the typed text takes the
        // look of the first visible character after the caret, up to the next visible break: in
        // a paragraph that begins bold it is bold, and in an empty paragraph it is plain even
        // when the next paragraph begins bold. Fails if Look never looks forward, or looks past
        // the paragraph's end.
        [Fact]
        [Trait("Priority", "P0")]
        public void Typing_at_the_start_of_a_paragraph_takes_the_look_of_its_first_character()
        {
            var room = new Room(Seed, new SetOp(Doc.Body, 1, 6, SpecTable.Bold, SpecTable.On));
            var seat = room.At("A");

            room.Selects("A", 1, 1);
            seat.Execute(Commands.Type("X"));

            // Enter at the start puts an empty paragraph above, at 0; its text would go at 1.
            room.Selects("A", 1, 1);
            seat.Execute(Commands.Enter);
            room.Selects("A", 1, 1);
            seat.Execute(Commands.Type("Y"));

            Assert.Equal(
                new[] { "A#1 1→2 Insert b@1 \"X\" bold=1", "A#2 2→3 Insert b@0 \"¶\"", "A#3 3→4 Insert b@1 \"Y\"" },
                room.Committed);
            Assert.Equal("XHello", room.Bold());
            room.AllRead("Y¶XHello big world", 4);
        }

        // A link is a value no text takes by typing (the link row does not
        // continue): text typed at its end is plain, and unlink is a Set of null. Fails if the
        // link row continues.
        [Fact]
        [Trait("Priority", "P1")]
        public void Text_typed_at_the_end_of_a_link_is_not_linked()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link("https://example.test"));
            room.Selects("A", 10, 10);
            seat.Execute(Commands.Type("s"));
            Assert.Equal("1..7 -; 7..10 https://example.test; 10..17 -", room.Runs(SpecTable.Link));

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Mark(SpecTable.Link, null));

            Assert.Equal(
                new[] { "A#1 1→2 Set b 7..10 link=https://example.test", "A#2 2→3 Insert b@10 \"s\"", "A#3 3→4 Set b 7..10 link=null" },
                room.Committed);
            Assert.Equal("1..17 -", room.Runs(SpecTable.Link));
            room.AllRead("Hello bigs world", 4);
        }

        // A link grows inside: text typed between two characters with the same
        // address takes it; at a link's start, or between two different links, it does not.
        // Fails if typed text never takes a link, takes it from one side alone, or joins two
        // different addresses.
        [Fact]
        [Trait("Priority", "P1")]
        public void Text_typed_inside_a_link_is_linked_and_at_its_edges_it_is_not()
        {
            var room = new Room(
                Seed,
                new SetOp(Doc.Body, 7, 10, SpecTable.Link, "https://a.test"),
                new SetOp(Doc.Body, 10, 16, SpecTable.Link, "https://b.test"));
            var seat = room.At("A");

            room.Selects("A", 8, 8);
            seat.Execute(Commands.Type("X"));
            room.Selects("A", 7, 7);
            seat.Execute(Commands.Type("Y"));

            // Where "big" ends, " world" starts with another address.
            room.Selects("A", 12, 12);
            seat.Execute(Commands.Type("Z"));

            Assert.Equal(
                new[] { "A#1 1→2 Insert b@8 \"X\" link=https://a.test", "A#2 2→3 Insert b@7 \"Y\"", "A#3 3→4 Insert b@12 \"Z\"" },
                room.Committed);
            Assert.Equal("1..8 -; 8..12 https://a.test; 12..13 -; 13..19 https://b.test", room.Runs(SpecTable.Link));
            room.AllRead("Hello YbXigZ world", 4);
        }

        // An empty address box links nothing: a blank or white-space address
        // sends no op on a selection, and at a caret leaves the next typed text's look alone.
        // Fails if Link sends a Set for a blank address, or drops the look bold gave the caret.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_with_a_blank_address_sends_nothing()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link(""));
            seat.Execute(Commands.Link("  "));
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Toggle(SpecTable.Bold));
            seat.Execute(Commands.Link(""));

            Assert.Empty(room.Committed);
            Assert.Equal(SpecTable.On, seat.Marks.Get(SpecTable.Bold));
            Assert.Null(seat.Marks.Get(SpecTable.Link));
            Assert.Equal("1..16 -", room.Runs(SpecTable.Link));
        }

        // A link does not continue, so at a caret it would cover only what is typed next:
        // Link at a caret sets nothing, and the look bold gave the caret stays. Fails if Link at
        // a caret puts the address on the caret's look.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_at_a_caret_links_nothing_typed_next()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 6, 6);
            seat.Execute(Commands.Toggle(SpecTable.Bold));
            seat.Execute(Commands.Link("https://example.test"));
            seat.Execute(Commands.Type("ab"));

            Assert.Equal("1..18 -", room.Runs(SpecTable.Link));
            Assert.Equal("1..6 -; 6..8 " + SpecTable.On + "; 8..18 -", room.Runs(SpecTable.Bold));
        }

        // The Enter rule. The new break takes the paragraph rows of the
        // paragraph it splits that continue: a list goes on; a heading, and bold on a break, do
        // not. At the visible start of a paragraph with text, the empty line goes above it, at
        // its own break: the text keeps its break and its look, and the caret stays at the start
        // of the text. Fails if the new break takes no paragraph row, or one that
        // does not continue, or if Enter at a paragraph's start splits at the caret.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData(SpecTable.Heading, "1", 1, "Insert b@0 \"¶\"", "-; 1", "¶Hello big world")]
        [InlineData(SpecTable.List, "bullet", 1, "Insert b@0 \"¶\" list=bullet", "bullet; bullet", "¶Hello big world")]
        [InlineData(SpecTable.Heading, "1", 6, "Insert b@6 \"¶\"", "1; -", "Hello¶ big world")]
        [InlineData(SpecTable.List, "bullet", 6, "Insert b@6 \"¶\" list=bullet", "bullet; bullet", "Hello¶ big world")]
        [InlineData(SpecTable.Bold, SpecTable.On, 6, "Insert b@6 \"¶\"", "1; -", "Hello¶ big world")]
        public void Enter_continues_the_paragraph_rows_that_continue_and_at_a_paragraph_start_puts_the_empty_line_above(string key, string value, int at, string insert, string shapes, string text)
        {
            var room = new Room(Seed, new SetOp(Doc.Body, 0, 16, key, value));
            var seat = room.At("A");
            room.Selects("A", at, at);
            seat.Execute(Commands.Enter);

            Assert.Equal(new[] { "A#1 1→2 " + insert }, room.Committed);
            Assert.Equal(shapes, room.Shapes(key));
            Assert.Equal(at + 1, seat.Selection.From);
            room.AllRead(text, 2);
        }

        // An empty paragraph has no text to keep its break: Enter there starts the new paragraph
        // below, as anywhere else, so an empty heading is followed by a plain line with the
        // caret. Fails if the empty line goes above an empty paragraph too.
        [Fact]
        [Trait("Priority", "P1")]
        public void Enter_in_an_empty_heading_starts_a_plain_paragraph_below_it()
        {
            var room = new Room(Seed, new InsertOp(Doc.Body, 16, new[] { Item.OfBreak(Props.Empty.With(SpecTable.Heading, "1")) }));
            var seat = room.At("A");
            room.Selects("A", 17, 17);
            seat.Execute(Commands.Enter);

            Assert.Equal(new[] { "A#1 1→2 Insert b@17 \"¶\"" }, room.Committed);
            Assert.Equal("-; 1; -", room.Shapes(SpecTable.Heading));
            Assert.Equal(18, seat.Selection.From);
            room.AllRead("Hello big world¶¶", 2);
        }

        // Block gives the paragraphs the selection touches one Set, from the first one's break to
        // the last one's end, and a second press takes it off. Indent writes a level from 1 to 9
        // (1 is none), one Set per run of neighbouring paragraphs that get the same level, and
        // leaves a paragraph that is already at it. Fails if Block sets only the breaks or does
        // not toggle, or if Indent goes past 9 or below 1, writes "1", splits a run of one level
        // or sets a paragraph whose level does not change.
        [Fact]
        [Trait("Priority", "P0")]
        public void Block_sets_whole_paragraphs_and_Indent_writes_levels_1_to_9()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Enter);

            // "Hello" is the paragraph at 0; " big world" the one at 6, ending at 17.
            room.Selects("A", 3, 9);
            seat.Execute(Commands.Block(SpecTable.List, "number"));
            seat.Execute(Commands.Block(SpecTable.List, "number"));
            room.Selects("A", 8, 8);
            seat.Execute(Commands.Indent(1));
            room.Selects("A", 3, 8);
            for (var i = 0; i < 8; i++) seat.Execute(Commands.Indent(1));
            for (var i = 0; i < 9; i++) seat.Execute(Commands.Indent(-1));

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Insert b@6 \"¶\"", "A#2 2→3 Set b 0..17 list=number", "A#3 3→4 Set b 0..17 list=null",
                    "A#4 4→5 Set b 6..17 level=2", "A#5 5→6 Set b 0..6 level=2; Set b 6..17 level=3",
                    "A#6 6→7 Set b 0..6 level=3; Set b 6..17 level=4",
                },
                room.Committed.GetRange(0, 6));
            Assert.Equal("A#11 11→12 Set b 0..6 level=8; Set b 6..17 level=9", room.Committed[10]);
            Assert.Equal("A#12 12→13 Set b 0..6 level=9", room.Committed[11]);
            Assert.Equal("A#13 13→14 Set b 0..17 level=8", room.Committed[12]);
            Assert.Equal("A#20 20→21 Set b 0..17 level=null", room.Committed[19]);
            Assert.Equal(20, room.Committed.Count);
            Assert.Equal("-; -", room.Shapes(SpecTable.Level));
            room.AllRead("Hello¶ big world", 21);
        }
    }
}
