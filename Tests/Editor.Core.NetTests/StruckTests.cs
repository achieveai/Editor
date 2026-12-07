namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Xunit;

    // Contract "a delete that meets new content is struck, not hidden": the piece shows struck
    // at every seat whichever batch is committed first, text typed at its edge stays out of it,
    // Accept hides it, and Keep makes it plain live text. A piece can span paragraphs, and an
    // Accept wins over a Keep made without seeing it. The lines read as the demo page's ops
    // log shows them: "under" marks a Set nobody made on purpose, here the strike a delete gains.
    public class StruckTests
    {
        // The break is item 0, and "big " items 7 to 10.
        private const string Seed = "Hello big world";

        [Fact]
        [Trait("Priority", "P0")]
        public void A_delete_and_text_typed_inside_it_unseen_strike_the_piece_in_either_commit_order_and_text_at_its_edge_does_not()
        {
            var room = Met("Hello biXg world", "A");
            Assert.Equal(new[] { "A#1 1→2 Set b 7..11 deleted:A.1=1", "B#1 1→3 Insert b@9 \"X\" deleted:A.1=1; Set b 7..12 struck:A.1=1 under" }, room.Committed);
            Assert.Equal("biXg ", room.Struck());
            room.AllRead("Hello biXg world", 3);

            room = Met("Hello biXg world", "B");
            Assert.Equal(new[] { "B#1 1→2 Insert b@9 \"X\"", "A#1 1→3 Set b 7..12 deleted:A.1=1; Set b 7..12 struck:A.1=1 under" }, room.Committed);
            Assert.Equal("biXg ", room.Struck());
            room.AllRead("Hello biXg world", 3);

            // At the start of the deleted text, and at its end: the delete is an ordinary one.
            room = Met("Hello Xbig world", "A");
            Assert.Equal(new[] { "A#1 1→2 Set b 7..11 deleted:A.1=1", "B#1 1→3 Insert b@7 \"X\"" }, room.Committed);
            Assert.Equal("", room.Struck());
            room.AllRead("Hello Xworld", 3);

            room = Met("Hello big Xworld", "B");
            Assert.Equal(new[] { "B#1 1→2 Insert b@11 \"X\"", "A#1 1→3 Set b 7..11 deleted:A.1=1" }, room.Committed);
            Assert.Equal("", room.Struck());
            room.AllRead("Hello Xworld", 3);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Accept_hides_the_struck_piece_with_the_text_typed_inside_it()
        {
            var room = Met("Hello biXg world", "A");
            var seat = room.At("A");

            room.Selects("A", 9, 9);
            seat.Execute(Commands.Accept);

            Assert.Equal("A#2 3→4 Set b 7..12 deleted:A.2=1", room.Committed[2]);
            Assert.Equal("", room.Struck());
            room.AllRead("Hello world", 4);

            // The caret went to where the piece began.
            Assert.Equal(7, seat.Selection.From);
            Assert.Equal(7, seat.Selection.To);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Keep_clears_the_delete_and_its_strike_and_a_letter_hidden_earlier_inside_the_piece_stays_hidden()
        {
            var room = new Room(Seed);

            // B hides the "i" first, and both seats have that.
            room.Selects("B", 8, 9);
            room.At("B").Execute(Commands.Delete);

            Meet(room, "Hello bXg world", "A");
            Assert.Equal("bXg ", room.Struck());

            room.Selects("A", 8, 8);
            room.At("A").Execute(Commands.Keep);

            Assert.Equal(
                new[]
                {
                    "B#1 1→2 Set b 8..9 deleted:B.1=1", "A#1 2→3 Set b 7..11 deleted:A.1=1",
                    "B#2 2→4 Insert b@8 \"X\" deleted:A.1=1; Set b 7..12 struck:A.1=1 under",
                    "A#2 4→5 Set b 7..12 deleted:A.1=null; Set b 7..12 struck:A.1=null",
                },
                room.Committed);
            Assert.Equal("", room.Struck());
            room.AllRead("Hello bXg world", 5);
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void A_struck_piece_can_span_two_paragraphs_and_an_Accept_wins_over_a_Keep_of_it_in_either_commit_order()
        {
            foreach (var first in new[] { "A", "B" })
            {
                // Two paragraphs, "Hello" and " big world": the new break is item 6, and " big" items 7 to 10.
                var room = new Room(Seed);
                room.Selects("A", 6, 6);
                room.At("A").Execute(Commands.Enter);

                // A deletes "lo", the break and " bi". B types "X" after the "b" without seeing it.
                room.Stall("A");
                room.Stall("B");
                room.Selects("A", 4, 10);
                room.At("A").Execute(Commands.Delete);
                room.Selects("B", 9, 9);
                room.At("B").Execute(Commands.Type("X"));
                room.Unstall("A");
                room.Unstall("B");
                Assert.Equal("B#1 2→4 Insert b@9 \"X\" deleted:A.1=1; Set b 4..11 struck:A.1=1 under", room.Committed[2]);
                Assert.Equal("lo bXi", room.Struck());
                room.AllRead("Hello¶ bXig world", 4);

                // A accepts the piece from the first paragraph and B keeps it from the second.
                // Neither seat has the other's batch yet.
                room.Stall("A");
                room.Stall("B");
                room.Selects("A", 5, 5);
                room.At("A").Execute(Commands.Accept);
                room.Selects("B", 9, 9);
                room.At("B").Execute(Commands.Keep);
                room.Unstall(first);
                room.Unstall(first == "A" ? "B" : "A");

                var accept = "Set b 4..11 deleted:A.2=1";
                var keep = "Set b 4..11 deleted:A.1=null; Set b 4..11 struck:A.1=null";
                Assert.Equal(
                    first == "A" ? new[] { "A#3 4→5 " + accept, "B#2 4→6 " + keep } : new[] { "B#2 4→5 " + keep, "A#3 4→6 " + accept },
                    room.Committed.GetRange(3, 2));
                Assert.Equal("", room.Struck());
                room.AllRead("Helg world", 6);
            }
        }

        // Three seats, struck once, with both texts: A deletes
        // "big "; B and C, neither having it, each type a letter inside it. In either order of
        // their commits the piece is one struck run that holds both letters, the same on every
        // seat; one Accept hides all of it, and one Keep makes all of it live.
        // Fails if SetOp.Meet skips the partner Set, the strike, for an insert it meets.
        [Fact]
        [Trait("Priority", "P0")]
        public void Three_seats_a_delete_met_by_two_typists_is_one_struck_piece_with_both_texts()
        {
            foreach (var first in new[] { "B", "C" })
            {
                foreach (var accept in new[] { true, false })
                {
                    var room = new Room(Seed);
                    room.Join("C");
                    room.Stall("B");
                    room.Stall("C");
                    room.Selects("A", 7, 11);
                    room.At("A").Execute(Commands.Delete);
                    room.Reads("B", "Hello biXg world");
                    room.Reads("C", "Hello bYig world");
                    room.Unstall(first);
                    room.Unstall(first == "B" ? "C" : "B");
                    Assert.Equal("bYiXg ", room.Struck());
                    Assert.Equal(1, Pieces(room));
                    room.AllRead("Hello bYiXg world", 4);

                    room.Selects("A", 9, 9);
                    room.At("A").Execute(accept ? (Command)Commands.Accept : Commands.Keep);
                    Assert.Equal("", room.Struck());
                    room.AllRead(accept ? "Hello world" : "Hello bYiXg world", 5);
                }
            }
        }

        private static Room Met(string typed, string first)
        {
            var room = new Room(Seed);
            Meet(room, typed, first);
            return room;
        }

        // A deletes "big " and B types one letter, so that its paragraph reads `typed`. Neither
        // seat has the other's key yet. The batch of `first` is committed first.
        private static void Meet(Room room, string typed, string first)
        {
            room.Stall("A");
            room.Stall("B");
            room.Selects("A", 7, 11);
            room.At("A").Execute(Commands.Delete);
            room.Reads("B", typed);
            room.Unstall(first);
            room.Unstall(first == "A" ? "B" : "A");
        }

        // The runs of struck items in A's body, items that do not show skipped: one per piece.
        private static int Pieces(Room room)
        {
            var specs = SpecTable.Standard();
            var pieces = 0;
            var was = false;
            foreach (var item in room.At("A").Doc.Open(Doc.Body).Items)
            {
                if (specs.IsHidden(item.Props)) continue;
                var struck = specs.IsStruck(item.Props);
                if (struck && !was) pieces++;
                was = struck;
            }

            return pieces;
        }
    }
}
