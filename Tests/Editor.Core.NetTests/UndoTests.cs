namespace Editor.Core.NetTests
{
    using System;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Xunit;

    // Contract "each seat undoes only its own edits, and an undo is made of Sets": typing in a
    // row is one step, text another seat typed inside undone text is struck, a struck delete
    // undone is live text, an undo gives way to what the other seat set on purpose, and after an
    // Accept only the accepter's undo brings the piece back. Undoing Enter, a join, a delete
    // another seat overlapped, an Accept or a Keep gives back what that edit took, and nothing
    // of the other seat's. A redo finds its place among text typed since the undo. The lines
    // read as the demo page's ops log shows them: "under" marks a Set made by an undo or a redo.
    public class UndoTests
    {
        // The break is item 0, "Hello" items 1 to 5, "big " items 7 to 10, and the end is 16.
        private const string Seed = "Hello big world";

        [Fact]
        [Trait("Priority", "P0")]
        public void Typing_in_a_row_is_one_undo_step_a_caret_move_starts_the_next_and_undo_and_redo_touch_only_the_seats_own_text()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 16, 16);
            room.Reads("A", "Hello big worlda");
            room.Reads("A", "Hello big worldab");
            Depths(room, "A", 1, 0);

            room.Selects("A", 1, 1);
            room.Reads("A", "QHello big worldab");
            Depths(room, "A", 2, 0);

            room.Reads("B", "QHello cdbig worldab");

            // The newest step first. Then "ab" as one Set, found where A's "Q" and B's "cd" moved it.
            seat.Undo();
            room.AllRead("Hello cdbig worldab", 6);
            seat.Undo();
            room.AllRead("Hello cdbig world", 7);
            Depths(room, "A", 0, 2);
            Depths(room, "B", 1, 0);

            seat.Redo();

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Insert b@16 \"a\"", "A#2 2→3 Insert b@17 \"b\"", "A#3 3→4 Insert b@1 \"Q\"", "B#1 4→5 Insert b@8 \"cd\"",
                    "A#4 5→6 Set b 1..2 deleted:A.u.2=1 under", "A#5 6→7 Set b 19..21 deleted:A.u.1=1 under",
                    "A#6 7→8 Set b 19..21 deleted:A.u.1=null under",
                },
                room.Committed);
            room.AllRead("Hello cdbig worldab", 8);
            Depths(room, "A", 1, 1);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Undoing_typed_text_strikes_it_together_with_text_another_seat_typed_inside_it()
        {
            var room = new Room(Seed);

            room.Selects("A", 16, 16);
            room.Reads("A", "Hello big worldab");
            room.Reads("B", "Hello big worldaXb");
            room.At("A").Undo();

            Assert.Equal("A#2 3→4 Set b 16..19 deleted:A.u.1=1 under; Set b 16..19 struck:A.u.1=1 under", room.Committed[2]);
            Assert.Equal("aXb", room.Struck());
            room.AllRead("Hello big worldaXb", 4);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Undoing_a_struck_delete_makes_the_whole_piece_live_text_in_either_commit_order()
        {
            foreach (var first in new[] { "A", "B" })
            {
                var room = Met(first);
                Assert.Equal("biXg ", room.Struck());

                room.At("A").Undo();

                Assert.Equal("A#2 3→4 Set b 7..12 deleted:A.1=null under; Set b 7..12 struck:A.1=null under", room.Committed[2]);
                Assert.Equal("", room.Struck());
                room.AllRead("Hello biXg world", 4);
                Depths(room, "A", 0, 1);
                Depths(room, "B", 1, 0);
            }
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_gives_way_to_what_the_other_seat_set_on_purpose_in_either_commit_order()
        {
            foreach (var first in new[] { "A", "B" })
            {
                // A bolds "Hello big" and B bolds "big world". Neither seat has the other's batch yet.
                var room = new Room(Seed);
                var bold = Commands.Toggle(SpecTable.Bold);
                room.Stall("A");
                room.Stall("B");
                room.Selects("A", 1, 10);
                room.At("A").Execute(bold);
                room.Selects("B", 7, 16);
                room.At("B").Execute(bold);
                room.Unstall(first);
                room.Unstall(first == "A" ? "B" : "A");
                Assert.Equal("Hello big world", room.Bold());

                room.At("A").Undo();

                // "big" stays bold: B made it so on purpose. A first: B's bold is on top of A's,
                // and A's undo gives way on "big". B first: A's bold is on top, so A's undo puts
                // back B's value there (the undo holds the value under it).
                var expected = first == "A" ? "A#2 3→4 Set b 1..7 bold=null under" : "A#2 3→4 Set b 1..7 bold=null under; Set b 7..10 bold=1 under";
                Assert.Equal(first + ": " + expected, first + ": " + room.Committed[2]);
                Assert.Equal("big world", room.Bold());
                room.AllRead("Hello big world", 4);
            }
        }

        // Undo row 6. B colours "big" blue, A colours the line red, neither has seen the
        // other. A's undo takes A's red off and leaves B's blue, in either commit order. Fails if
        // the undo gives way on "big" when A's red was on top (A first: B's blue was under it, and
        // "big" keeps red), or takes "big" when B's blue was on top.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_undo_of_a_colour_leaves_the_colour_the_other_seat_set_in_either_commit_order()
        {
            foreach (var first in new[] { "A", "B" })
            {
                var room = new Room(Seed);
                room.Stall("A");
                room.Stall("B");
                room.Selects("B", 7, 10);
                room.At("B").Execute(Commands.Mark(SpecTable.Color, "blue"));
                room.Selects("A", 1, 16);
                room.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
                room.Unstall(first);
                room.Unstall(first == "A" ? "B" : "A");

                room.At("A").Undo();

                Assert.Equal(first + ": 1..7 -; 7..10 blue; 10..16 -", first + ": " + room.Runs(SpecTable.Color));
                room.AllRead(Seed, 4);
            }
        }

        // Newer steps. B's blue on "big" commits first. A, stalled, colours the line red
        // and then "big world" green. The first undo takes the green back to red everywhere, the
        // second takes A's red off and leaves B's blue. Fails if the newer step gives way on "big"
        // (the first undo leaves "big" green).
        [Fact]
        [Trait("Priority", "P1")]
        public void Undoing_two_colours_over_another_seats_colour_steps_back_through_them_to_it()
        {
            var room = new Room(Seed);
            room.Stall("A");
            room.Selects("B", 7, 10);
            room.At("B").Execute(Commands.Mark(SpecTable.Color, "blue"));
            room.Selects("A", 1, 16);
            room.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
            room.Selects("A", 7, 16);
            room.At("A").Execute(Commands.Mark(SpecTable.Color, "green"));
            room.Unstall("A");

            room.At("A").Undo();
            Assert.Equal("1..16 red", room.Runs(SpecTable.Color));
            room.At("A").Undo();
            Assert.Equal("1..7 -; 7..10 blue; 10..16 -", room.Runs(SpecTable.Color));
            room.AllRead(Seed, 6);
        }

        // PR #229 review: B's blue on "big" commits first. A, stalled, colours the line red, undoes
        // and redoes it before it hears of B's blue. A redo is A's red again, so its own undo step
        // must meet B's older blue as the first step did: the next undo leaves "big" blue. Fails if
        // the redo's undo step gives way to the blue, dropping its inverse there ("big" stays red).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_after_a_redo_leaves_the_older_colour_the_other_seat_set()
        {
            var room = new Room(Seed);
            room.Stall("A");
            room.Selects("B", 7, 10);
            room.At("B").Execute(Commands.Mark(SpecTable.Color, "blue"));
            room.Selects("A", 1, 16);
            room.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
            room.At("A").Undo();
            room.At("A").Redo();
            room.Unstall("A");
            Assert.Equal("1..16 red", room.Runs(SpecTable.Color));

            room.At("A").Undo();
            Assert.Equal("1..7 -; 7..10 blue; 10..16 -", room.Runs(SpecTable.Color));
            room.AllRead(Seed, 5);
        }

        // An undo before the commit, a person's seat. A bolds the line, still in flight, and B's Set on "big"
        // commits first. A undoes before A#1 is acked. The undo restored what A saw, so when B's
        // Set arrives A sends a correction with its undo: "big" ends as B set it, bold or not.
        // Fails if nothing corrects the undo op (bold: nothing bold; unbold: "big" bold).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_made_before_its_edit_commits_keeps_what_another_seat_set_under_it()
        {
            foreach (var unbold in new[] { false, true })
            {
                var room = unbold ? new Room(Seed, new SetOp(Doc.Body, 7, 10, SpecTable.Bold, SpecTable.On)) : new Room(Seed);
                var bold = Commands.Toggle(SpecTable.Bold);
                room.Stall("A");
                room.Selects("A", 1, 16);
                room.At("A").Execute(bold);
                room.Selects("B", 7, 10);
                room.At("B").Execute(bold);
                room.At("A").Undo();
                room.Unstall("A");

                var name = unbold ? "unbold" : "bold";
                Assert.Equal(name + ": " + (unbold ? "" : "big"), name + ": " + room.Bold());
                // The undo op, then the correction. Unbold: the undo puts "big" back bold, as A saw it.
                var undo = unbold ? "Set b 1..7 bold=null under; Set b 7..10 bold=1 under; Set b 10..16 bold=null under" : "Set b 1..16 bold=null under";
                Assert.Equal("A#2 3→4 " + undo + "; Set b 7..10 bold=" + (unbold ? "null" : "1") + " under", room.Committed[2]);
                room.AllRead(Seed, 4);
            }
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void After_an_accept_the_deleters_undo_leaves_the_piece_hidden_and_the_accepters_undo_brings_it_back_as_live_text()
        {
            var room = Met("A");
            room.Selects("B", 9, 9);
            room.At("B").Execute(Commands.Accept);
            room.AllRead("Hello world", 4);

            room.At("A").Undo();
            room.AllRead("Hello world", 5);
            Depths(room, "A", 0, 1);

            room.At("B").Undo();

            Assert.Equal(
                new[]
                {
                    "B#2 3→4 Set b 7..12 deleted:B.1=1",
                    "A#2 4→5 Set b 7..12 deleted:A.1=null under; Set b 7..12 struck:A.1=null under",
                    "B#3 5→6 Set b 7..12 deleted:B.1=null under",
                },
                room.Committed.GetRange(2, 3));
            Assert.Equal("", room.Struck());
            room.AllRead("Hello biXg world", 6);

            // B's typed "X" is still B's to undo.
            Depths(room, "B", 1, 1);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Undoing_Enter_or_a_join_keeps_the_text_the_other_seat_typed_since_and_a_redo_finds_the_break_where_that_text_moved_it()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            // A starts a paragraph after "Hello", and B types at the end of it.
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Enter);
            room.Selects("B", 17, 17);
            room.At("B").Execute(Commands.Type("Q"));
            room.AllRead("Hello¶ big worldQ", 3);

            seat.Undo();
            room.AllRead("Hello big worldQ", 4);
            Depths(room, "A", 0, 1);
            Depths(room, "B", 1, 0);
            seat.Redo();
            room.AllRead("Hello¶ big worldQ", 5);

            // Backspace at the paragraph's start joins the two, and its undo parts them again.
            seat.Execute(Commands.Backspace);
            room.AllRead("Hello big worldQ", 6);
            seat.Undo();
            room.AllRead("Hello¶ big worldQ", 7);

            // Delete at the end of "Hello" joins them too. B types where they joined, and the
            // break comes back after B's letter. The undo left the caret at the start of the
            // line it brought back, so A puts it at the end of "Hello" first.
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Delete);
            room.Selects("B", 6, 6);
            room.At("B").Execute(Commands.Type("Z"));
            room.AllRead("HelloZ big worldQ", 9);
            seat.Undo();

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Insert b@6 \"¶\"", "B#1 2→3 Insert b@17 \"Q\"",
                    "A#2 3→4 Set b 6..7 deleted:A.u.1=1 under", "A#3 4→5 Set b 6..7 deleted:A.u.1=null under",
                    "A#4 5→6 Set b 6..7 deleted:A.1=1", "A#5 6→7 Set b 6..7 deleted:A.1=null under",
                    "A#6 7→8 Set b 6..7 deleted:A.2=1", "B#2 8→9 Insert b@6 \"Z\"",
                    "A#7 9→10 Set b 7..8 deleted:A.2=null under",
                },
                room.Committed);
            room.AllRead("HelloZ¶ big worldQ", 10);
            Depths(room, "A", 1, 1);
            Depths(room, "B", 2, 0);

            // B types at the start, and A's redo hides the break one place further on.
            room.Selects("B", 1, 1);
            room.At("B").Execute(Commands.Type("W"));
            seat.Redo();

            Assert.Equal("A#8 11→12 Set b 8..9 deleted:A.2=1 under", room.Committed[10]);
            room.AllRead("WHelloZ big worldQ", 12);
            Depths(room, "A", 2, 0);
            Depths(room, "B", 3, 0);
        }

        // Enter at the very top puts the new break ahead of the first one, so its undo hides
        // item 0. Nothing shows ahead of the first visible break then, so no paragraph is there:
        // one paragraph, and a list made at the top lands on it. Fails if an empty paragraph
        // stays ahead of a hidden first break.
        [Fact]
        [Trait("Priority", "P0")]
        public void Undoing_Enter_at_the_top_leaves_one_paragraph_and_a_list_made_at_the_top_shows()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            room.Selects("A", 1, 1);
            seat.Execute(Commands.Enter);
            room.AllRead("¶Hello big world", 2);

            seat.Undo();
            room.AllRead("Hello big world", 3);

            room.Selects("A", 1, 1);
            seat.Execute(Commands.Block(SpecTable.List, "bullet"));

            Assert.Equal(new[] { "A#1 1→2 Insert b@0 \"¶\"", "A#2 2→3 Set b 0..1 deleted:A.u.1=1 under", "A#3 3→4 Set b 1..17 list=bullet" }, room.Committed);
            Assert.Equal("bullet", room.Shapes(SpecTable.List));
            room.AllRead("Hello big world", 4);
        }

        // B types X in the new top paragraph while A undoes the Enter that made it, in either
        // commit order: X lies ahead of the first visible break, so that paragraph stays, with
        // X. Fails if a paragraph ahead of a hidden first break is dropped while text shows there.
        [Fact]
        [Trait("Priority", "P1")]
        public void Text_typed_in_the_new_top_paragraph_while_its_Enter_is_undone_stays_in_either_commit_order()
        {
            foreach (var first in new[] { "A", "B" })
            {
                var room = new Room(Seed);
                room.Selects("A", 1, 1);
                room.At("A").Execute(Commands.Enter);

                room.Stall("A");
                room.Stall("B");
                room.At("A").Undo();
                room.Selects("B", 1, 1);
                room.At("B").Execute(Commands.Type("X"));
                room.Unstall(first);
                room.Unstall(first == "A" ? "B" : "A");

                var undo = "Set b 0..1 deleted:A.u.1=1 under";
                var typed = "Insert b@1 \"X\"";
                Assert.Equal(
                    first == "A" ? new[] { "A#2 2→3 " + undo, "B#1 2→4 " + typed } : new[] { "B#1 2→3 " + typed, "A#2 2→4 " + undo },
                    room.Committed.GetRange(1, 2));
                room.AllRead("X¶Hello big world", 4);
            }
        }

        // The X line of the fact above lies ahead of a hidden first break; its shape lives
        // on that break. Bullet sets it there and shows; a second press reads it and clears it.
        // Fails if the line's shape is not read from its hidden break (the second press sets the
        // bullet again).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_bullet_on_the_line_ahead_of_a_hidden_first_break_shows_and_a_second_press_clears_it()
        {
            var room = XLine();
            room.Selects("A", 2, 2);
            room.At("A").Execute(Commands.Block(SpecTable.List, "bullet"));
            Assert.Equal("A#3 4→5 Set b 0..2 list=bullet", room.Committed[3]);
            Assert.Equal("bullet; -", room.Shapes(SpecTable.List));

            room.At("A").Execute(Commands.Block(SpecTable.List, "bullet"));
            Assert.Equal("A#4 5→6 Set b 0..2 list=null", room.Committed[4]);
            Assert.Equal("-; -", room.Shapes(SpecTable.List));
            room.AllRead("X¶Hello big world", 6);
        }

        // Indent on the same line: the second press reads level 2 and gives 3. Fails if the
        // line's level is not read from its hidden break (level 2 again).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_indent_on_the_line_ahead_of_a_hidden_first_break_reads_its_level()
        {
            var room = XLine();
            room.Selects("A", 2, 2);
            room.At("A").Execute(Commands.Indent(1));
            room.At("A").Execute(Commands.Indent(1));
            Assert.Equal(new[] { "A#3 4→5 Set b 0..2 level=2", "A#4 5→6 Set b 0..2 level=3" }, room.Committed.GetRange(3, 2));
            Assert.Equal("3; -", room.Shapes(SpecTable.Level));
        }

        // The list rule on the X line, bulleted and made a heading. Enter at its end: the
        // new line continues the list. Enter at its start (the caret maps to 0, ahead of the
        // hidden break): one Insert of two breaks, an empty line with the rows that continue,
        // then X's own line with all its paragraph rows. Fails if Enter there makes a plain break
        // (no list on the new line; at the start nothing new shows and X loses its shape).
        [Fact]
        [Trait("Priority", "P1")]
        public void Enter_on_the_line_ahead_of_a_hidden_first_break_continues_its_list_and_at_its_start_adds_an_empty_line_above_it()
        {
            var end = XLine();
            end.Selects("A", 2, 2);
            end.At("A").Execute(Commands.Block(SpecTable.List, "bullet"));
            end.At("A").Execute(Commands.Enter);
            Assert.Equal("A#4 5→6 Insert b@2 \"¶\" list=bullet", end.Committed[4]);
            end.AllRead("X¶¶Hello big world", 6);
            Assert.Equal("bullet; bullet; -", end.Shapes(SpecTable.List));

            var start = XLine();
            start.Selects("A", 2, 2);
            start.At("A").Execute(Commands.Block(SpecTable.List, "bullet"));
            start.At("A").Execute(Commands.Block(SpecTable.Heading, "1"));
            start.Selects("A", 0, 0);
            start.At("A").Execute(Commands.Enter);
            Assert.Equal("A#5 6→7 Insert b@0 \"¶\" list=bullet, \"¶\" heading=1 list=bullet", start.Committed[5]);
            start.AllRead("¶X¶Hello big world", 7);
            Assert.Equal("bullet; bullet; -", start.Shapes(SpecTable.List));
            Assert.Equal("-; 1; -", start.Shapes(SpecTable.Heading));
        }

        // The X line is an edge for a Move: moving it, or moving the next line up across
        // it, sends nothing. Fails if a Move carries or lands by the hidden break, which does not
        // split, so X joins "Hello big world".
        [Fact]
        [Trait("Priority", "P1")]
        public void A_move_of_the_line_ahead_of_a_hidden_first_break_or_across_it_sends_nothing()
        {
            var room = XLine();
            room.Selects("A", 2, 2);
            room.At("A").Execute(Commands.MoveDown);
            room.Selects("A", 5, 5);
            room.At("A").Execute(Commands.MoveUp);
            Assert.Equal(3, room.Committed.Count);
            room.AllRead("X¶Hello big world", 4);
        }

        // The X line: A's Enter at the top, undone while B types X in the new line (A's undo
        // commits first). Item 0 is the hidden break, X is item 1, the first visible break item 2.
        private static Room XLine()
        {
            var room = new Room(Seed);
            room.Selects("A", 1, 1);
            room.At("A").Execute(Commands.Enter);
            room.Stall("A");
            room.Stall("B");
            room.At("A").Undo();
            room.Selects("B", 1, 1);
            room.At("B").Execute(Commands.Type("X"));
            room.Unstall("A");
            room.Unstall("B");
            room.AllRead("X¶Hello big world", 4);
            return room;
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Undoing_a_delete_brings_back_only_the_text_no_other_seat_deleted_in_either_commit_order()
        {
            foreach (var first in new[] { "A", "B" })
            {
                // A deletes "big " and B deletes "ig". Neither seat has the other's batch yet.
                var room = new Room(Seed);
                room.Stall("A");
                room.Stall("B");
                room.Selects("A", 7, 11);
                room.At("A").Execute(Commands.Delete);
                room.Selects("B", 8, 10);
                room.At("B").Execute(Commands.Delete);
                room.Unstall(first);
                room.Unstall(first == "A" ? "B" : "A");
                room.AllRead("Hello world", 3);

                room.At("A").Undo();

                // "ig" stays hidden: B deleted it too.
                Assert.Equal("A#2 3→4 Set b 7..11 deleted:A.1=null under", room.Committed[2]);
                room.AllRead("Hello b world", 4);
                Depths(room, "A", 0, 1);
                Depths(room, "B", 1, 0);

                room.At("B").Undo();
                room.AllRead("Hello big world", 5);
            }
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void Undoing_an_Accept_or_a_Keep_gives_the_struck_piece_back()
        {
            var room = Met("A");
            room.Selects("A", 9, 9);
            room.At("A").Execute(Commands.Accept);
            room.AllRead("Hello world", 4);

            room.At("A").Undo();

            Assert.Equal("A#3 4→5 Set b 7..12 deleted:A.2=null under", room.Committed[3]);
            Assert.Equal("biXg ", room.Struck());
            room.AllRead("Hello biXg world", 5);

            // The delete is still A's to undo, and the Accept A's to redo.
            Depths(room, "A", 1, 1);

            room = Met("A");
            room.Selects("A", 9, 9);
            room.At("A").Execute(Commands.Keep);
            Assert.Equal("", room.Struck());

            room.At("A").Undo();

            Assert.Equal("A#3 4→5 Set b 7..12 struck:A.1=1 under; Set b 7..12 deleted:A.1=1 under", room.Committed[3]);
            Assert.Equal("biXg ", room.Struck());
            room.AllRead("Hello biXg world", 5);
            Depths(room, "A", 1, 1);
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void A_Backspace_inside_a_typing_run_stays_in_its_step_a_new_edit_clears_redo_and_with_nothing_to_take_back_nothing_is_sent()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            Assert.Null(seat.Undo());
            Assert.Null(seat.Redo());
            Assert.Empty(room.Committed);
            room.AllRead(Seed, 1);

            // Letters and a Backspace between them are one step, and it is not B's to undo.
            room.Selects("A", 16, 16);
            room.Reads("A", "Hello big worlda");
            room.Reads("A", "Hello big worldab");
            room.Reads("A", "Hello big worlda");
            room.Reads("A", "Hello big worldac");
            Depths(room, "A", 1, 0);
            Assert.Null(room.At("B").Undo());

            seat.Undo();
            room.AllRead(Seed, 6);
            Depths(room, "A", 0, 1);

            room.Reads("A", "Hello big worldy");
            Depths(room, "A", 1, 0);
            Assert.Null(seat.Redo());
            Assert.Equal(6, room.Committed.Count);
            room.AllRead("Hello big worldy", 7);
        }

        // The view's redraw threw inside Changed, and the edit it was
        // drawing, already in the seat's document, was never sent, so the seats parted. A throw
        // in a Changed handler still reaches the caller, but the seat sends first. Fails if
        // Session.Own (or the undo's path through it) raises Changed before Send without a finally.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_throw_in_a_changed_handler_does_not_keep_the_seats_edit_from_being_sent()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            seat.Changed += touched => throw new NotSupportedException("the view failed");
            room.Selects("A", 16, 16);
            Assert.Throws<NotSupportedException>(() => seat.Execute(Commands.Type("x")));
            room.AllRead("Hello big worldx", 2);

            Assert.Throws<NotSupportedException>(() => seat.Undo());
            room.AllRead(Seed, 3);
        }

        // After its own undo or redo the caret goes to the end of the range
        // the step touched, wherever the user left it. Undoing a join puts it at the start of
        // the line that comes back. Fails if Undo or Redo keeps the selection as it was.
        [Fact]
        [Trait("Priority", "P0")]
        public void After_an_undo_or_a_redo_the_caret_is_at_the_end_of_what_the_step_touched()
        {
            var room = new Room(Seed);
            var seat = room.At("A");
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Enter);
            seat.Execute(Commands.Backspace);

            // The join hid the break at 6; " big world" starts after it, at 7.
            room.Selects("A", 2, 2);
            seat.Undo();
            Assert.Equal("7 7", seat.Selection.From.ToString() + " " + seat.Selection.To.ToString());

            room.Selects("A", 1, 1);
            seat.Execute(Commands.Type("XY"));
            room.Selects("A", 10, 10);
            seat.Undo();
            Assert.Equal("3 3", seat.Selection.From.ToString() + " " + seat.Selection.To.ToString());
            room.Selects("A", 10, 10);
            seat.Redo();
            Assert.Equal("3 3", seat.Selection.From.ToString() + " " + seat.Selection.To.ToString());

            room.AllRead("XYHello¶ big world", 7);
        }

        // A deletes "big " and B types "X" inside it. Neither seat has the other's key yet. The
        // batch of `first` is committed first. The piece "biXg " is struck at version 3.
        // Each row of the plan's undo table once more, from a seat that
        // is holding and with a delay. B makes the row's edit and A the other seat's; then B
        // undoes, and its undo is in flight across the delay. Held: A's ops wait at B, held, when
        // B undoes. Late: they reach B only after its undo has left. B reads last, and each row
        // ends as its own fact does. Fails if a holding seat's undo keeps or takes what the row
        // says it does not.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("U1", false)]
        [InlineData("U1", true)]
        [InlineData("U2", false)]
        [InlineData("U2", true)]
        [InlineData("U3", false)]
        [InlineData("U3", true)]
        [InlineData("U4", false)]
        [InlineData("U4", true)]
        [InlineData("U5", false)]
        [InlineData("U5", true)]
        [InlineData("U6", false)]
        [InlineData("U6", true)]
        [InlineData("U7", false)]
        [InlineData("U7", true)]
        [InlineData("U8", false)]
        [InlineData("U8", true)]
        [InlineData("U9", false)]
        [InlineData("U9", true)]
        public void Each_undo_row_ends_the_same_from_a_holding_seat_with_a_delay(string row, bool late)
        {
            var room = new Room(Seed);
            room.At("B").Hold = true;
            room.At("B").Read(Markdown.Format);
            var (order, mine, theirs, ends) = UndoRow(row);

            if (order == "theirs first")
            {
                // A's edit commits first, unseen by B; B's goes on top. Late: B reads it first.
                room.Stall("B");
                theirs(room);
                mine(room);
                room.Unstall("B");
                if (late) room.At("B").Read(Markdown.Format);
            }
            else if (order == "mine first")
            {
                // A makes its edit before B's reaches it.
                room.Stall("A");
                mine(room);
                theirs(room);
                if (late) room.Stall("B");
                room.Unstall("A");
            }
            else
            {
                mine(room);
                if (late) room.Stall("B");
                theirs(room);
            }

            room.Stall("B");
            room.At("B").Undo();
            room.Unstall("B");
            room.At("B").Read(Markdown.Format);
            ends(room);
        }

        // A row of the undo table: whose edit commits first, B's edit, A's, and how it ends.
        private static (string Order, Action<Room> Mine, Action<Room> Theirs, Action<Room> Ends) UndoRow(string row)
        {
            var typed = Does("B", 16, 16, Commands.Type("ab"));
            var blue = Commands.Mark(SpecTable.Color, "blue");
            switch (row)
            {
                case "U1":
                    return ("seen", typed, room => { }, room =>
                    {
                        room.AllRead(Seed, 3);
                        room.At("B").Redo();
                        room.AllRead("Hello big worldab", 4);
                    });
                case "U2":
                    return ("seen", typed, Does("A", 17, 17, Commands.Type("X")), room =>
                    {
                        room.AllRead("Hello big worldaXb", 4);
                        Assert.Equal("aXb", room.Struck());
                    });
                case "U3":
                    return ("seen", typed, Does("A", 16, 18, Commands.Toggle(SpecTable.Bold)), room =>
                    {
                        room.AllRead(Seed, 4);
                        Assert.Equal("", room.Bold());
                    });
                case "U4":
                    return ("seen", Does("B", 7, 10, Commands.Toggle(SpecTable.Bold)), Does("A", 7, 10, blue), room =>
                    {
                        room.AllRead(Seed, 4);
                        Assert.Equal("", room.Bold());
                        Assert.Equal("1..7 -; 7..10 blue; 10..16 -", room.Runs(SpecTable.Color));
                    });
                case "U5":
                    return ("seen", Does("B", 7, 16, Commands.Mark(SpecTable.Color, "red")), Does("A", 11, 16, blue), room =>
                    {
                        room.AllRead(Seed, 4);
                        Assert.Equal("1..11 -; 11..16 blue", room.Runs(SpecTable.Color));
                    });
                case "U6":
                    return ("theirs first", Does("B", 1, 16, Commands.Mark(SpecTable.Color, "red")), Does("A", 7, 10, blue), room =>
                    {
                        room.AllRead(Seed, 4);
                        Assert.Equal("1..7 -; 7..10 blue; 10..16 -", room.Runs(SpecTable.Color));
                    });
                case "U7":
                    return ("mine first", Does("B", 7, 11, Commands.Delete), Does("A", 9, 9, Commands.Type("X")), room =>
                    {
                        room.AllRead("Hello biXg world", 4);
                        Assert.Equal("", room.Struck());
                    });
                case "U8":
                    return ("mine first", Does("B", 7, 11, Commands.Delete), Does("A", 8, 10, Commands.Delete), room => room.AllRead("Hello b world", 4));
                case "U9":
                    return ("seen", Does("B", 6, 6, Commands.Enter), Does("A", 17, 17, Commands.Type("Q")), room => room.AllRead("Hello big worldQ", 4));
            }

            throw new ArgumentException("No undo row " + row + ".");
        }

        // The seat selects this range and runs the command on it.
        private static Action<Room> Does(string seat, int from, int to, Command command)
        {
            return room =>
            {
                room.Selects(seat, from, to);
                room.At(seat).Execute(command);
            };
        }

        private static Room Met(string first)
        {
            var room = new Room(Seed);
            room.Stall("A");
            room.Stall("B");
            room.Selects("A", 7, 11);
            room.At("A").Execute(Commands.Delete);
            room.Reads("B", "Hello biXg world");
            room.Unstall(first);
            room.Unstall(first == "A" ? "B" : "A");
            return room;
        }

        private static void Depths(Room room, string seat, int undo, int redo)
        {
            Assert.Equal(undo, room.At(seat).UndoDepth);
            Assert.Equal(redo, room.At(seat).RedoDepth);
        }
    }
}
