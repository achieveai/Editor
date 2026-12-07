namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Xunit;

    // The merge table's rows that have no feature home, one fact per row. Two seats
    // act at once: B's edit is made before A's commit reaches it, and is sent after. The expected
    // lines are the ones the Tester saw in the demo page's ops log.
    public class MergeTableTests
    {
        // The break is item 0, "Hello" items 1 to 5, and "big" items 7 to 9.
        private const string Seed = "Hello big world";

        // Two paragraphs: break 0, "Hello" 1-5, break 6, "big world" 7-15.
        private const string Paras = "Hello\nbig world";

        // Text typed inside a run another seat coloured meanwhile takes its colour.
        // Fails if an Insert inside a Set's range does not take the Set's value.
        [Fact]
        [Trait("Priority", "P1")]
        public void F1_text_typed_inside_a_run_coloured_meanwhile_takes_the_colour()
        {
            var room = new Room(Seed);
            Crossing(room, 7, 10, Commands.Mark(SpecTable.Color, "red"), 8, 8, Commands.Type("Z"));

            Assert.Equal(new[] { "A#1 1→2 Set b 7..10 color=red", "B#1 1→3 Insert b@8 \"Z\" color=red" }, room.Committed);
            Assert.Equal("1..7 -; 7..11 red; 11..17 -", room.Runs(SpecTable.Color));
            room.AllRead("Hello bZig world", 3);
        }

        // At the run's end edge the typed text stays plain.
        [Fact]
        [Trait("Priority", "P1")]
        public void F2_text_typed_at_the_end_edge_of_a_run_coloured_meanwhile_stays_plain()
        {
            var room = new Room(Seed);
            Crossing(room, 7, 10, Commands.Mark(SpecTable.Color, "red"), 10, 10, Commands.Type("Z"));

            Assert.Equal(new[] { "A#1 1→2 Set b 7..10 color=red", "B#1 1→3 Insert b@10 \"Z\"" }, room.Committed);
            Assert.Equal("1..7 -; 7..10 red; 10..17 -", room.Runs(SpecTable.Color));
            room.AllRead("Hello bigZ world", 3);
        }

        // Text hidden while another seat coloured it keeps the colour, hidden.
        [Fact]
        [Trait("Priority", "P1")]
        public void F3_text_hidden_while_another_seat_coloured_it_keeps_the_colour()
        {
            var room = new Room(Seed);
            Crossing(room, 7, 10, Commands.Mark(SpecTable.Color, "red"), 8, 10, Commands.Delete);

            Assert.Equal(new[] { "A#1 1→2 Set b 7..10 color=red", "B#1 1→3 Set b 8..10 deleted:B.1=1" }, room.Committed);
            Assert.Equal("1..7 -; 7..10 red; 10..16 -", room.Runs(SpecTable.Color));
            room.AllRead("Hello b world", 3);
        }

        // Bold and colour set at once on overlapping text are two properties: both stay.
        [Fact]
        [Trait("Priority", "P1")]
        public void F4_bold_and_colour_set_at_once_on_overlapping_text_both_stay()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 10, Commands.Toggle(SpecTable.Bold), 7, 16, Commands.Mark(SpecTable.Color, "red"));

            Assert.Equal(new[] { "A#1 1→2 Set b 1..10 bold=1", "B#1 1→3 Set b 7..16 color=red" }, room.Committed);
            Assert.Equal("1..10 1; 10..16 -", room.Runs(SpecTable.Bold));
            Assert.Equal("1..7 -; 7..16 red", room.Runs(SpecTable.Color));
            room.AllRead(Seed, 3);
        }

        // Two seats set one property at once; the later commit wins where they overlap.
        // Bold: "Hello big" starts bold; A takes it off "big", B puts it on "big world".
        [Fact]
        [Trait("Priority", "P0")]
        public void F5_two_seats_setting_one_property_at_once_end_with_the_later_commit()
        {
            var cases = new[]
            {
                new { Name = "bold", Seeded = SpecTable.Bold, Was = SpecTable.On, Key = SpecTable.Bold, A = Commands.Toggle(SpecTable.Bold), SeedFrom = 1, B = Commands.Toggle(SpecTable.Bold), BTo = 16, Lines = "A#1 1→2 Set b 7..10 bold=null|B#1 1→3 Set b 7..16 bold=1", Runs = "1..16 1" },
                new { Name = "red | blue", Seeded = (string)null, Was = (string)null, Key = SpecTable.Color, A = Commands.Mark(SpecTable.Color, "red"), SeedFrom = 7, B = Commands.Mark(SpecTable.Color, "blue"), BTo = 10, Lines = "A#1 1→2 Set b 7..10 color=red|B#1 1→3 Set b 7..10 color=blue", Runs = "1..7 -; 7..10 blue; 10..16 -" },
                new { Name = "blue | none", Seeded = SpecTable.Color, Was = "red", Key = SpecTable.Color, A = Commands.Mark(SpecTable.Color, "blue"), SeedFrom = 7, B = Commands.Mark(SpecTable.Color, null), BTo = 10, Lines = "A#1 1→2 Set b 7..10 color=blue|B#1 1→3 Set b 7..10 color=null", Runs = "1..16 -" },
            };

            foreach (var c in cases)
            {
                var room = c.Seeded == null ? new Room(Seed) : new Room(Seed, new SetOp(Doc.Body, c.SeedFrom, 10, c.Seeded, c.Was));
                Crossing(room, 7, 10, c.A, 7, c.BTo, c.B);

                Assert.Equal(c.Name + ": " + c.Lines, c.Name + ": " + string.Join("|", room.Committed));
                Assert.Equal(c.Name + ": " + c.Runs, c.Name + ": " + room.Runs(c.Key));
                room.AllRead(Seed, 3);
            }
        }

        // Two comments at once on overlapping text, with a test-only `comment:` row: two
        // keys, so both stay, each on its own range. Fails if two keys of one row overlap as one.
        [Fact]
        [Trait("Priority", "P1")]
        public void F6_two_comments_at_once_on_overlapping_text_both_stay()
        {
            var specs = SpecTable.Standard().Add(new PropSpec("comment:", false, false, null, false));
            var room = new Room(specs, Seed);
            Crossing(room, 1, 10, Commands.Mark("comment:A.1", SpecTable.On), 7, 16, Commands.Mark("comment:B.1", SpecTable.On));

            Assert.Equal(new[] { "A#1 1→2 Set b 1..10 comment:A.1=1", "B#1 1→3 Set b 7..16 comment:B.1=1" }, room.Committed);
            Assert.Equal("1..10 1; 10..16 -", room.Runs("comment:A.1"));
            Assert.Equal("1..7 -; 7..16 1", room.Runs("comment:B.1"));
            room.AllRead(Seed, 3);
        }

        // An undo of typed text hides it, whatever another seat set on it since; the redo
        // shows it again with that look.
        [Fact]
        [Trait("Priority", "P1")]
        public void U3_undo_and_redo_of_typed_text_another_seat_bolded_and_coloured_keep_its_look()
        {
            var room = new Room(Seed);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Type("XY"));
            room.Selects("B", 6, 8);
            room.At("B").Execute(Commands.Toggle(SpecTable.Bold));
            room.At("B").Execute(Commands.Mark(SpecTable.Color, "red"));

            room.At("A").Undo();
            room.AllRead(Seed, 5);
            room.At("A").Redo();

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Insert b@6 \"XY\"", "B#1 2→3 Set b 6..8 bold=1", "B#2 3→4 Set b 6..8 color=red",
                    "A#2 4→5 Set b 6..8 deleted:A.u.1=1 under", "A#3 5→6 Set b 6..8 deleted:A.u.1=null under",
                },
                room.Committed);
            Assert.Equal("XY", room.Bold());
            Assert.Equal("1..6 -; 6..8 red; 8..18 -", room.Runs(SpecTable.Color));
            room.AllRead("HelloXY big world", 6);
        }

        // An undo of bold leaves the colour another seat set on the same text.
        [Fact]
        [Trait("Priority", "P1")]
        public void U4_an_undo_of_bold_leaves_another_seats_colour()
        {
            var room = new Room(Seed);
            room.Selects("A", 7, 10);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            room.Selects("B", 7, 10);
            room.At("B").Execute(Commands.Mark(SpecTable.Color, "red"));
            room.At("A").Undo();

            Assert.Equal("A#2 3→4 Set b 7..10 bold=null under", room.Committed[2]);
            Assert.Equal("", room.Bold());
            Assert.Equal("1..7 -; 7..10 red; 10..16 -", room.Runs(SpecTable.Color));
            Assert.Equal(0, room.At("A").UndoDepth);
            room.AllRead(Seed, 4);
        }

        // An undo of a colour gives way where another seat set the colour since.
        [Fact]
        [Trait("Priority", "P1")]
        public void U5_an_undo_of_a_colour_gives_way_where_another_seat_coloured_since()
        {
            var room = new Room(Seed);
            room.Selects("A", 7, 10);
            room.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
            room.Selects("B", 8, 10);
            room.At("B").Execute(Commands.Mark(SpecTable.Color, "blue"));
            room.At("A").Undo();

            Assert.Equal("A#2 3→4 Set b 7..8 color=null under", room.Committed[2]);
            Assert.Equal("1..8 -; 8..10 blue; 10..16 -", room.Runs(SpecTable.Color));
            room.AllRead(Seed, 4);
        }

        // Two alignments at once: the later commit wins, as for any one property.
        [Fact]
        [Trait("Priority", "P1")]
        public void F7_two_alignments_at_once_end_with_the_later_commit()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 1, Commands.Block(SpecTable.Align, "left"), 3, 3, Commands.Block(SpecTable.Align, "right"));

            Assert.Equal(new[] { "A#1 1→2 Set b 0..16 align=left", "B#1 1→3 Set b 0..16 align=right" }, room.Committed);
            Assert.Equal("right", room.Shapes(SpecTable.Align));
            room.AllRead(Seed, 3);
        }

        // Two indents at once give one level, not two: Indent writes a level, not a step.
        // Fails if Indent sends a relative change.
        [Fact]
        [Trait("Priority", "P1")]
        public void F8_two_indents_at_once_give_one_level()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 1, Commands.Indent(1), 3, 3, Commands.Indent(1));

            Assert.Equal(new[] { "A#1 1→2 Set b 0..16 level=2", "B#1 1→3 Set b 0..16 level=2" }, room.Committed);
            Assert.Equal("2", room.Shapes(SpecTable.Level));
            room.AllRead(Seed, 3);
        }

        // A paragraph made a heading while another seat retypes a word in it: a heading
        // with the new word. The typed text takes the heading row too; a run never draws it.
        [Fact]
        [Trait("Priority", "P1")]
        public void F9_a_heading_made_while_another_seat_edits_its_text_keeps_both()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 1, Commands.Block(SpecTable.Heading, "1"), 7, 10, Commands.Type("tiny"));

            Assert.Equal(new[] { "A#1 1→2 Set b 0..16 heading=1", "B#1 1→3 Insert b@7 \"tiny\" heading=1; Set b 11..14 deleted:B.1=1" }, room.Committed);
            Assert.Equal("1", room.Shapes(SpecTable.Heading));
            room.AllRead("Hello tiny world", 3);
        }

        // Paragraph form: an empty paragraph centred by one seat and made a bullet by
        // another has both.
        [Fact]
        [Trait("Priority", "P1")]
        public void F10_an_empty_paragraph_centred_and_made_a_bullet_at_once_has_both()
        {
            var room = new Room(Seed);
            room.Selects("A", 16, 16);
            room.At("A").Execute(Commands.Enter);
            Crossing(room, 17, 17, Commands.Block(SpecTable.Align, "center"), 17, 17, Commands.Block(SpecTable.List, "bullet"));

            Assert.Equal(new[] { "A#2 2→3 Set b 16..17 align=center", "B#1 2→4 Set b 16..17 list=bullet" }, room.Committed.GetRange(1, 2));
            Assert.Equal("-; center", room.Shapes(SpecTable.Align));
            Assert.Equal("-; bullet", room.Shapes(SpecTable.List));
            room.AllRead("Hello big world¶", 4);
        }

        // A paragraph split while another seat makes it a list item gives two list
        // items, in both commit orders: Block's Set spans the whole paragraph, so the new break
        // lands strictly inside it. Fails if Block sets only the paragraph's break.
        [Fact]
        [Trait("Priority", "P0")]
        public void S1_a_paragraph_split_while_another_seat_makes_it_a_list_item_gives_two_list_items()
        {
            var list = Commands.Block(SpecTable.List, "bullet");
            var cases = new[]
            {
                new { A = list, AAt = 1, B = (Command)Commands.Enter, BAt = 6, Lines = "A#1 1→2 Set b 0..16 list=bullet|B#1 1→3 Insert b@6 \"¶\" list=bullet" },
                new { A = (Command)Commands.Enter, AAt = 6, B = list, BAt = 1, Lines = "A#1 1→2 Insert b@6 \"¶\"|B#1 1→3 Set b 0..17 list=bullet" },
            };

            foreach (var c in cases)
            {
                var room = new Room(Seed);
                Crossing(room, c.AAt, c.AAt, c.A, c.BAt, c.BAt, c.B);

                Assert.Equal(c.Lines, string.Join("|", room.Committed));
                Assert.Equal("bullet; bullet", room.Shapes(SpecTable.List));
                room.AllRead("Hello¶ big world", 3);
            }
        }

        // A paragraph deleted while another seat makes it a list item stays deleted, and the
        // paragraph before it does not become one.
        [Fact]
        [Trait("Priority", "P1")]
        public void S5_a_paragraph_deleted_while_another_seat_formats_it_stays_deleted()
        {
            var room = new Room(Seed);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Enter);
            Crossing(room, 6, 17, Commands.Delete, 8, 8, Commands.Block(SpecTable.List, "bullet"));

            Assert.Equal(new[] { "A#2 2→3 Set b 6..17 deleted:A.1=1", "B#1 2→4 Set b 6..17 list=bullet" }, room.Committed.GetRange(1, 2));
            Assert.Equal("-", room.Shapes(SpecTable.List));
            room.AllRead("Hello", 4);
        }

        // Enter at the start of a paragraph while another seat makes it a heading: the
        // heading lands on the text, never on the new empty line, in both commit orders. Fails
        // if Enter at a paragraph's start splits at the caret.
        [Fact]
        [Trait("Priority", "P1")]
        public void E2_Enter_at_a_paragraph_start_while_another_seat_makes_it_a_heading_leaves_the_empty_line_plain()
        {
            var heading = Commands.Block(SpecTable.Heading, "2");
            var cases = new[]
            {
                new { A = (Command)Commands.Enter, AAt = 1, B = heading, BAt = 3, Lines = "A#1 1→2 Insert b@0 \"¶\"|B#1 1→3 Set b 1..17 heading=2" },
                new { A = heading, AAt = 3, B = (Command)Commands.Enter, BAt = 1, Lines = "A#1 1→2 Set b 0..16 heading=2|B#1 1→3 Insert b@0 \"¶\"" },
            };

            foreach (var c in cases)
            {
                var room = new Room(Seed);
                Crossing(room, c.AAt, c.AAt, c.A, c.BAt, c.BAt, c.B);

                Assert.Equal(c.Lines, string.Join("|", room.Committed));
                Assert.Equal("-; 2", room.Shapes(SpecTable.Heading));
                room.AllRead("¶Hello big world", 3);
            }
        }

        // Enter inside a sentence another seat deleted meanwhile: the sentence stays struck,
        // now in two paragraphs. Fails if a break typed inside a delete does not meet it.
        [Fact]
        [Trait("Priority", "P1")]
        public void T3_Enter_inside_a_sentence_deleted_meanwhile_leaves_it_struck_in_two_paragraphs()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 16, Commands.Delete, 8, 8, Commands.Enter);

            Assert.Equal(new[] { "A#1 1→2 Set b 1..16 deleted:A.1=1", "B#1 1→3 Insert b@8 \"¶\" deleted:A.1=1; Set b 1..17 struck:A.1=1 under" }, room.Committed);
            Assert.Equal("Hello big world", room.Struck());
            room.AllRead("Hello b¶ig world", 3);
        }

        // Two overlapping deletes at once: both ranges are hidden, and nothing is struck.
        [Fact]
        [Trait("Priority", "P1")]
        public void T4_two_overlapping_deletes_at_once_hide_both_ranges()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 7, Commands.Delete, 5, 10, Commands.Delete);

            Assert.Equal(new[] { "A#1 1→2 Set b 1..7 deleted:A.1=1", "B#1 1→3 Set b 5..10 deleted:B.1=1" }, room.Committed);
            Assert.Equal("", room.Struck());
            room.AllRead(" world", 3);
        }

        // A sentence deleted while another seat retypes a word in it: struck with the typed
        // text, and the word the other seat deleted stays hidden inside the piece.
        [Fact]
        [Trait("Priority", "P1")]
        public void T5_a_sentence_deleted_while_another_seat_retypes_a_word_in_it_is_struck_with_the_new_word()
        {
            var room = new Room(Seed);
            Crossing(room, 1, 16, Commands.Delete, 7, 10, Commands.Type("tiny"));

            Assert.Equal(new[] { "A#1 1→2 Set b 1..16 deleted:A.1=1", "B#1 1→3 Insert b@7 \"tiny\" deleted:A.1=1; Set b 1..20 struck:A.1=1 under; Set b 11..14 deleted:B.1=1" }, room.Committed);
            Assert.Equal("Hello tiny world", room.Struck());
            room.AllRead("Hello tiny world", 3);
        }

        // Two paragraphs joined while another seat types in the second: the text is in the
        // joined paragraph.
        [Fact]
        [Trait("Priority", "P1")]
        public void S2_a_join_while_another_seat_types_in_the_second_paragraph_keeps_the_text_in_the_joined_one()
        {
            var room = new Room(Paras);
            Crossing(room, 7, 7, Commands.Backspace, 10, 10, Commands.Type("Z"));

            Assert.Equal(new[] { "A#1 1→2 Set b 6..7 deleted:A.1=1", "B#1 1→3 Insert b@10 \"Z\"" }, room.Committed);
            room.AllRead("HellobigZ world", 3);
        }

        // Two paragraphs joined while another seat puts a paragraph between them: the second
        // joins onto the new one. Fails if a Set's start does not stay after text inserted at it.
        [Fact]
        [Trait("Priority", "P1")]
        public void S3_a_join_while_another_seat_puts_a_paragraph_between_joins_the_second_onto_the_new_one()
        {
            var room = new Room(Paras);
            room.Stall("B");
            room.Selects("A", 7, 7);
            room.At("A").Execute(Commands.Backspace);
            room.Selects("B", 6, 6);
            room.At("B").Execute(Commands.Enter);
            room.At("B").Execute(Commands.Type("new"));
            room.Unstall("B");

            Assert.Equal(new[] { "A#1 1→2 Set b 6..7 deleted:A.1=1", "B#1 1→3 Insert b@6 \"¶\"", "B#2 3→4 Insert b@7 \"new\"" }, room.Committed);
            room.AllRead("Hello¶newbig world", 4);
        }

        // Paragraph and typing: a paragraph deleted while another seat types in it is struck
        // with the new text.
        [Fact]
        [Trait("Priority", "P1")]
        public void S4_a_paragraph_deleted_while_another_seat_types_in_it_is_struck_with_the_new_text()
        {
            var room = new Room(Paras);
            Crossing(room, 6, 16, Commands.Delete, 8, 8, Commands.Type("Z"));

            Assert.Equal(new[] { "A#1 1→2 Set b 6..16 deleted:A.1=1", "B#1 1→3 Insert b@8 \"Z\" deleted:A.1=1; Set b 6..17 struck:A.1=1 under" }, room.Committed);
            Assert.Equal("bZig world", room.Struck());
            room.AllRead("Hello¶bZig world", 3);
        }

        // A struck piece accepted while another seat types inside it stays struck, with that text.
        [Fact]
        [Trait("Priority", "P1")]
        public void S9_a_struck_piece_accepted_while_another_seat_types_inside_it_stays_struck()
        {
            var room = new Room(Seed);
            Crossing(room, 7, 10, Commands.Delete, 8, 8, Commands.Type("Z"));
            Assert.Equal("bZig", room.Struck());

            Crossing(room, 8, 8, Commands.Accept, 9, 9, Commands.Type("Q"));

            Assert.Equal(new[] { "A#2 3→4 Set b 7..11 deleted:A.2=1", "B#2 3→5 Insert b@9 \"Q\" deleted:A.2=1; Set b 7..12 struck:A.2=1 under" }, room.Committed.GetRange(2, 2));
            Assert.Equal("bZQig", room.Struck());
            room.AllRead("Hello bZQig world", 5);
        }

        // A paragraph deleted while another seat joins the next one into it: the next one's
        // text joins the paragraph above.
        [Fact]
        [Trait("Priority", "P1")]
        public void S10_a_paragraph_deleted_while_another_seat_joins_the_next_one_into_it_joins_the_text_to_the_one_above()
        {
            var room = new Room("Hello\nbig\nworld");
            Crossing(room, 6, 10, Commands.Delete, 11, 11, Commands.Backspace);

            Assert.Equal(new[] { "A#1 1→2 Set b 6..10 deleted:A.1=1", "B#1 1→3 Set b 10..11 deleted:B.1=1" }, room.Committed);
            Assert.Equal("-", room.Shapes(SpecTable.List));
            room.AllRead("Helloworld", 3);
        }

        // A paragraph moved while another seat bolds or deletes inside it: the change lands
        // on the moved paragraph, in its new place.
        [Fact]
        [Trait("Priority", "P1")]
        public void S12_a_format_or_a_delete_inside_a_paragraph_another_seat_moves_lands_on_it_at_its_new_place()
        {
            var cases = new[]
            {
                new { B = Commands.Toggle(SpecTable.Bold), BFrom = 9, BTo = 14, Lines = "A#1 1→2 Move b 8..14 >4|B#1 1→3 Set b 5..10 bold=1", Bold = "Three", Text = "One¶Three¶Two¶Four" },
                new { B = (Command)Commands.Delete, BFrom = 10, BTo = 12, Lines = "A#1 1→2 Move b 8..14 >4|B#1 1→3 Set b 6..8 deleted:B.1=1", Bold = "", Text = "One¶Tee¶Two¶Four" },
            };

            // Break 0, "One" 1-3, break 4, "Two" 5-7, break 8, "Three" 9-13, break 14, "Four" 15-18.
            foreach (var c in cases)
            {
                var room = new Room("One\nTwo\nThree\nFour");
                Crossing(room, 10, 10, Commands.MoveUp, c.BFrom, c.BTo, c.B);

                Assert.Equal(c.Lines, string.Join("|", room.Committed));
                Assert.Equal(c.Bold, room.Bold());
                room.AllRead(c.Text, 3);
            }
        }

        // A runs a on its selection and commits; B runs b on its own before A's commit reaches it.
        private static void Crossing(Room room, int aFrom, int aTo, Command a, int bFrom, int bTo, Command b)
        {
            room.Stall("B");
            room.Selects("A", aFrom, aTo);
            room.At("A").Execute(a);
            room.Selects("B", bFrom, bTo);
            room.At("B").Execute(b);
            room.Unstall("B");
        }
    }
}
