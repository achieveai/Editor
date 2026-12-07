namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Xunit;

    // Paragraph moves. At the op level two
    // lists cross as the authority crosses them; between seats, as the demo page's rows run.
    public class MoveTests
    {
        // Break 0, "One" 1-3, break 4, "Two" 5-7, break 8, "Three" 9-13, break 14, "Four" 15-18.
        private const string Paras = "One\nTwo\nThree\nFour";

        // One seat moves Three above Two while the other types X inside
        // Three. In both commit orders X lands in Three at its new place, and nothing is left at
        // the old one. Fails if an Insert over a Move does not follow its item, or a Move over
        // an Insert does not take the typed text along.
        [Fact]
        [Trait("Priority", "P0")]
        public void M1_text_typed_in_a_paragraph_another_seat_moves_lands_in_it_at_its_new_place()
        {
            var cases = new[]
            {
                new { A = (Command)Commands.MoveUp, AAt = 10, B = Commands.Type("X"), BAt = 11, Lines = "A#1 1→2 Move b 8..14 >4|B#1 1→3 Insert b@7 \"X\"" },
                new { A = Commands.Type("X"), AAt = 11, B = (Command)Commands.MoveUp, BAt = 10, Lines = "A#1 1→2 Insert b@11 \"X\"|B#1 1→3 Move b 8..15 >4" },
            };

            foreach (var c in cases)
            {
                var room = new Room(Paras);
                Crossing(room, c.AAt, c.AAt, c.A, c.BAt, c.BAt, c.B);

                Assert.Equal(c.Lines, string.Join("|", room.Committed));
                room.AllRead("One¶ThXree¶Two¶Four", 3);
            }
        }

        // Two seats move Three at once, A up and B down. The first commit wins and the
        // later move is dropped. A's undo puts Three back; B's undo is a dead press: it sends
        // nothing and only moves the step to redo. Fails if the later move wins a conflict, or
        // a step that lost sends anything.
        [Fact]
        [Trait("Priority", "P0")]
        public void M6_two_moves_of_one_paragraph_at_once_end_where_the_first_commit_put_it()
        {
            var room = new Room(Paras);
            Crossing(room, 10, 10, Commands.MoveUp, 10, 10, Commands.MoveDown);

            Assert.Equal(new[] { "A#1 1→2 Move b 8..14 >4", "B#1 1→3 " }, room.Committed);
            room.AllRead("One¶Three¶Two¶Four", 3);

            room.At("A").Undo();
            room.AllRead("One¶Two¶Three¶Four", 4);
            room.At("B").Undo();
            Assert.Equal(0, room.At("B").UndoDepth);
            Assert.Equal(1, room.At("B").RedoDepth);
            room.AllRead("One¶Two¶Three¶Four", 4);
        }

        // Attach and tie, each in both commit orders. Attach: Three up while Two goes
        // up: Two takes Three along. Tie: One down and Four up land on the same place: the
        // first commit sits first. Fails without attach, or if a tie ignores which came first.
        [Fact]
        [Trait("Priority", "P1")]
        public void M10_M11_moves_that_meet_end_the_same_in_both_commit_orders()
        {
            var cases = new[]
            {
                new { A = (Command)Commands.MoveUp, AAt = 10, B = (Command)Commands.MoveUp, BAt = 6, Text = "Three¶Two¶One¶Four" },
                new { A = (Command)Commands.MoveUp, AAt = 6, B = (Command)Commands.MoveUp, BAt = 10, Text = "Three¶Two¶One¶Four" },
                new { A = (Command)Commands.MoveDown, AAt = 2, B = (Command)Commands.MoveUp, BAt = 16, Text = "Two¶One¶Four¶Three" },
                new { A = (Command)Commands.MoveUp, AAt = 16, B = (Command)Commands.MoveDown, BAt = 2, Text = "Two¶Four¶One¶Three" },
            };

            foreach (var c in cases)
            {
                var room = new Room(Paras);
                Crossing(room, c.AAt, c.AAt, c.A, c.BAt, c.BAt, c.B);
                room.AllRead(c.Text, 3);
            }
        }

        // A moves Three up; B, having seen it, moves it up again. B's undo puts it
        // where A put it; A's undo is then a dead press. Fails if a step crosses a Move it
        // conflicts with and still moves something.
        [Fact]
        [Trait("Priority", "P0")]
        public void M13_an_undo_of_a_move_someone_moved_on_since_is_a_dead_press()
        {
            var room = new Room(Paras);
            room.Selects("A", 10, 10);
            room.At("A").Execute(Commands.MoveUp);
            room.Selects("B", 6, 6);
            room.At("B").Execute(Commands.MoveUp);
            room.AllRead("Three¶One¶Two¶Four", 3);

            room.At("B").Undo();
            room.AllRead("One¶Three¶Two¶Four", 4);
            room.At("A").Undo();
            Assert.Equal(0, room.At("A").UndoDepth);
            Assert.Equal(1, room.At("A").RedoDepth);
            room.AllRead("One¶Three¶Two¶Four", 4);
        }

        // A moves Four up; B then moves One down, right above Four. A's undo takes
        // Four back alone. Fails if undo steps cross with attach on.
        [Fact]
        [Trait("Priority", "P1")]
        public void M14_an_undo_of_a_move_leaves_a_paragraph_another_seat_put_above_it()
        {
            var room = new Room(Paras);
            room.Selects("A", 16, 16);
            room.At("A").Execute(Commands.MoveUp);
            room.Selects("B", 2, 2);
            room.At("B").Execute(Commands.MoveDown);
            room.AllRead("Two¶One¶Four¶Three", 3);

            room.At("A").Undo();
            room.AllRead("Two¶One¶Three¶Four", 4);
        }

        // A moves cd up, then ab up. That leaves the first move's undo step idle for a
        // while: it would put cd where it is. B then moves gh above ef. A's two undos bring back
        // ab, cd, ef in that order: each block goes back before ef, the paragraph that followed
        // it, below gh, which B put there first (as in the fact above). Fails if an undo step that is idle when
        // another seat's Move crosses it is dropped: the second undo then does nothing.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_step_a_later_move_left_idle_still_undoes_after_another_seat_moves()
        {
            var room = new Room("ab\ncd\nef\ngh");
            var a = room.At("A");
            room.Selects("A", 5, 5);
            a.Execute(Commands.MoveUp);
            room.Selects("A", 5, 5);
            a.Execute(Commands.MoveUp);
            room.Selects("B", 11, 11);
            room.At("B").Execute(Commands.MoveUp);
            room.AllRead("ab¶cd¶gh¶ef", 4);

            a.Undo();
            room.AllRead("cd¶gh¶ab¶ef", 5);
            a.Undo();
            room.AllRead("gh¶ab¶cd¶ef", 6);

            // Each undo batch is the one Move that does something: no idle Move rides along.
            Assert.Equal(new[] { "A#3 4→5 Move b 0..3 >9", "A#4 5→6 Move b 0..3 >9" }, room.Committed.GetRange(3, 2));
        }

        // Round 1: A moves cd up and back down (its first step is idle now), then B moves
        // ij above gh, away from A's paragraphs. A's two undos still bring back cd, ab, then ab,
        // cd. Fails if a step that comes in idle is dropped when another seat's Move crosses it:
        // the second undo then sends nothing.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_idle_undo_step_survives_another_seats_move_elsewhere()
        {
            var room = new Room("ab\ncd\nef\ngh\nij");
            var a = room.At("A");
            room.Selects("A", 5, 5);
            a.Execute(Commands.MoveUp);
            room.Selects("A", 5, 5);
            a.Execute(Commands.MoveUp);
            room.Selects("B", 14, 14);
            room.At("B").Execute(Commands.MoveUp);
            room.AllRead("ab¶cd¶ef¶ij¶gh", 4);

            a.Undo();
            room.AllRead("cd¶ab¶ef¶ij¶gh", 5);
            a.Undo();
            room.AllRead("ab¶cd¶ef¶ij¶gh", 6);
        }

        // With the step B empties: A moves cd up, then ab up (its first step is idle now);
        // B moves ab up past zz, which A's second step would undo, so that step is dropped. A's
        // undos then change nothing, and no batch carries the idle Move. Fails if an undo sends
        // an idle Move (UndoChain.Live).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_of_an_idle_step_sends_no_move()
        {
            var room = new Room("zz\nab\ncd\nef");
            var a = room.At("A");
            room.Selects("A", 8, 8);
            a.Execute(Commands.MoveUp);
            room.Selects("A", 8, 8);
            a.Execute(Commands.MoveUp);
            room.Selects("B", 5, 5);
            room.At("B").Execute(Commands.MoveUp);
            room.AllRead("ab¶zz¶cd¶ef", 4);

            a.Undo();
            a.Undo();
            room.AllRead("ab¶zz¶cd¶ef", 4);
            Assert.Equal(new[] { "A#1 1→2 Move b 6..9 >3", "A#2 2→3 Move b 6..9 >3", "B#1 3→4 Move b 3..6 >0" }, room.Committed);
        }

        // A moves Three up, types X at the end of One, and undoes both: Three goes back whole.
        // Fails if a Move step does not follow the seat's own later ops.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_of_a_move_after_typing_above_it_puts_the_paragraph_back_whole()
        {
            var room = new Room(Paras);
            var a = room.At("A");
            room.Selects("A", 10, 10);
            a.Execute(Commands.MoveUp);
            room.Selects("A", 4, 4);
            a.Execute(Commands.Type("X"));
            room.AllRead("OneX¶Three¶Two¶Four", 3);

            a.Undo();
            a.Undo();
            room.AllRead("One¶Two¶Three¶Four", 5);
        }

        // A moves Three up, bolds from inside Three into Two, and undoes both. B then makes the
        // same move. A's first redo is a dead press (B's move did it); the second bolds what A
        // bolded. Fails if redo steps do not move over the seat's own undo of the move, or if a
        // Set step over the seat's own Move does not split into pieces.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_redo_of_a_bold_after_another_seat_made_the_same_move_bolds_what_it_bolded()
        {
            var room = new Room(Paras);
            var a = room.At("A");
            room.Selects("A", 10, 10);
            a.Execute(Commands.MoveUp);
            room.Selects("A", 6, 13);
            a.Execute(Commands.Toggle(SpecTable.Bold));
            a.Undo();
            a.Undo();
            room.Selects("B", 10, 10);
            room.At("B").Execute(Commands.MoveUp);

            a.Redo();
            room.AllRead("One¶Three¶Two¶Four", 6);
            a.Redo();
            room.AllRead("One¶Three¶Two¶Four", 7);
            Assert.Equal("hreeTw", room.Bold());
        }

        // An undo of a move that another seat typed into since takes the text back with the
        // paragraph, and leaves the caret at the end of it. Fails if a Move step does not grow
        // over text typed inside its block.
        [Fact]
        [Trait("Priority", "P1")]
        public void M12_an_undo_of_a_move_takes_back_text_typed_in_the_paragraph_since()
        {
            var room = new Room(Paras);
            room.Selects("A", 10, 10);
            room.At("A").Execute(Commands.MoveUp);
            room.Selects("B", 7, 7);
            room.At("B").Execute(Commands.Type("X"));

            room.At("A").Undo();
            room.AllRead("One¶Two¶ThXree¶Four", 4);
            Assert.Equal(15, room.At("A").Selection.Head.Offset);
        }

        // What the move buttons take. At the top or the bottom nothing is sent and no
        // step is made. A range that ends at the very start of a paragraph's text leaves that
        // paragraph out; one that ends inside it takes it. The selection travels with the block.
        // Fails if the edges send a Move, or if the start-of-text rule is missing.
        [Fact]
        [Trait("Priority", "P1")]
        public void Move_up_and_down_take_the_paragraphs_a_selection_touches_and_stop_at_the_edges()
        {
            var room = new Room(Paras);
            var a = room.At("A");
            room.Selects("A", 2, 2);
            a.Execute(Commands.MoveUp);
            room.Selects("A", 16, 16);
            a.Execute(Commands.MoveDown);
            Assert.Empty(room.Committed);
            Assert.Equal(0, a.UndoDepth);

            room.Selects("A", 5, 9);
            a.Execute(Commands.MoveDown);
            room.AllRead("One¶Three¶Two¶Four", 2);
            Assert.Equal("11 5", a.Selection.Anchor.Offset.ToString() + " " + a.Selection.Head.Offset.ToString());

            room.Selects("A", 6, 12);
            a.Execute(Commands.MoveUp);
            Assert.Equal("A#2 2→3 Move b 4..14 >0", room.Committed[1]);
            room.AllRead("Three¶Two¶One¶Four", 3);
        }
        // Four up above Two, and Two down below Three, made at once. Each alone is
        // fine; both would put Two and Four each before the other. The move already on the
        // server wins and the other is dropped.
        // Fails if Move over Move has no cycle test, or lets the later move win.
        [Fact]
        [Trait("Priority", "P0")]
        public void M24_two_moves_that_would_cross_end_as_the_first_one_left_the_paragraphs()
        {
            // The break is item 0, "One" items 1 to 3, breaks at 4, 8 and 14, "Four" items 15 to 18.
            var fourUp = new MoveOp(Doc.Body, 14, 19, 4);
            var twoDown = new MoveOp(Doc.Body, 4, 8, 14);

            Assert.Equal("One/Four/Two/Three", Crossed(fourUp, twoDown));
            Assert.Equal("One/Three/Two/Four", Crossed(twoDown, fourUp));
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

        // The paragraphs once first is in and then later as Cross made it current; the other
        // order must give the same.
        private static string Crossed(Op first, Op later)
        {
            var specs = SpecTable.Standard();
            var laterOut = new List<Op>();
            var firstOut = OpLists.Cross(new List<Op> { first }, new List<Op> { later }, laterOut, specs);
            var one = Paragraphs(Applied(first, laterOut, specs));
            Assert.Equal(one, Paragraphs(Applied(later, firstOut, specs)));
            return one;
        }

        private static Doc Applied(Op op, List<Op> more, SpecTable specs)
        {
            var doc = new Doc();
            var items = doc.Open(Doc.Body).Items;
            var words = new[] { "One", "Two", "Three", "Four" };
            for (var w = 0; w < words.Length; w++)
            {
                if (w > 0) items.Add(Item.OfBreak(Props.Empty));
                items.AddRange(Item.Chars(words[w], Props.Empty));
            }

            op.Apply(doc, specs, "t");
            for (var i = 0; i < more.Count; i++) more[i].Apply(doc, specs, "t");
            return doc;
        }

        // Every item after the flow's own break: text as it is, a break as "/".
        private static string Paragraphs(Doc doc)
        {
            var items = doc.Open(Doc.Body).Items;
            var text = "";
            for (var i = 1; i < items.Count; i++) text += items[i].Kind == ItemKind.Break ? "/" : items[i].Text;
            return text;
        }
    }
}
