namespace Editor.Core.NetTests
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "a holding seat sees others' edits only when it Reads": while it holds, other
    // seats' batches move its version and wait, and its document stays as it last read it. A
    // Read takes them in, names the blocks they touched (more is allowed, never fewer), moves its
    // caret over them and makes its undo steps current over them.
    public class LlmSeatTests
    {
        private const string Seed = "Hello big world";

        // Fails if Receive takes the ops in while the seat holds, if the
        // version waits for the Read, if Read leaves an op held, leaves out a block they touched,
        // leaves the caret where it was, or does not cross the undo steps over them (Crossed not
        // called: the undo then hides a letter of A's).
        [Fact]
        [Trait("Priority", "P0")]
        public void A_holding_seat_keeps_others_edits_until_Read_which_takes_them_in_names_their_blocks_moves_the_caret_and_keeps_undo_current()
        {
            // Two paragraphs, "Hello" and " big world": the new break is item 6, the end 17.
            var room = new Room(Seed);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Enter);

            // B holds, then types "!" at the end. Its caret is then at 18.
            var seat = room.At("B");
            seat.Hold = true;
            room.Selects("B", 17, 17);
            seat.Execute(Commands.Type("!"), Origins.Typed);
            var before = DocDump.Write(seat.Doc);

            // A types "very " before "big" (item 8), then "," after "Hello" (item 6). B gets both batches.
            room.Selects("A", 8, 8);
            room.At("A").Execute(Commands.Type("very "), Origins.Typed);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Type(","), Origins.Typed);

            Assert.Equal(5, seat.Version);
            Assert.Equal(2, seat.Held);
            Assert.Equal(before, DocDump.Write(seat.Doc));

            var read = seat.Read(Markdown.Format);

            Assert.Equal("Hello,\n\n very big world!", read.Text);
            Assert.Contains(1, read.Changed);
            Assert.Contains(2, read.Changed);
            Assert.Equal(0, seat.Held);
            Assert.Equal(24, seat.Selection.From);
            Assert.Equal(24, seat.Selection.To);
            room.AllRead("Hello,¶ very big world!", 5);

            // The undo step takes back B's "!", where A's text moved it, and nothing of A's.
            seat.Undo();
            room.AllRead("Hello,¶ very big world", 6);
        }

        // Step 3a, the plan's worked example. B reads at v1 and holds. A types "very " ahead of
        // "big" (v2) and bolds "world" (v3). B, on its v1 view, changes "big" to "small". Fails
        // if Edit sends its ops as made on the view, not crossed over the held ops (the Insert
        // then lands inside "very "), rewrites "big" instead of hiding it beside the new text,
        // sends more than one batch, or drops A's bold.
        [Fact]
        [Trait("Priority", "P0")]
        public void Read_then_a_human_types_then_Edit_both_land()
        {
            var room = new Room(Seed);
            var seat = room.At("B");
            seat.Hold = true;
            Assert.Equal("Hello big world", seat.Read(Markdown.Format).Text);

            room.Selects("A", 7, 7);
            room.At("A").Execute(Commands.Type("very "), Origins.Typed);
            room.Selects("A", 16, 21);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));

            var result = seat.Edit(Markdown.Format, Pairs("big", "small"));

            Assert.Null(result.Error);
            Assert.Equal(new List<int> { 1 }, result.Changed);
            Assert.Equal(3, room.Committed.Count);
            Assert.Equal("B#1 3→4 Insert b@12 \"small\"; Set b 17..20 deleted:B.1=1", room.Committed[2]);
            Assert.Equal("Hello very small **world**", seat.Read(Markdown.Format).Text);
            room.AllRead("Hello very small world", 4);
            Assert.Equal("world", room.Bold());
        }

        // Step 3a. The view is "Hello", then " big world". Fails if a refused Edit applies or
        // sends anything (a Committed line, a moved version, an undo step, a changed document),
        // names the wrong error, pair or blocks of the matches, or adds a reason to a code that
        // says it all; or if Read or Edit takes a format other than Markdown (coverage review,
        // mutants CV-RS, CV-Fr and CV-Fe).
        [Fact]
        [Trait("Priority", "P0")]
        public void A_quote_not_found_or_found_twice_is_refused_and_nothing_is_sent()
        {
            var room = new Room(Seed);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Enter);
            var seat = room.At("B");
            var before = DocDump.Write(seat.Doc);

            var missing = seat.Edit(Markdown.Format, Pairs("bog", "small"));
            Assert.Equal(EditResult.NotFound, missing.Error);
            Assert.Equal(1, missing.Pair);
            Assert.Empty(missing.Changed);
            Assert.Equal("", missing.Reason);

            var twice = seat.Edit(Markdown.Format, Pairs("o", "0"));
            Assert.Equal(EditResult.FoundTwice, twice.Error);
            Assert.Equal(1, twice.Pair);
            Assert.Equal(new List<int> { 1, 2 }, twice.Blocks);
            Assert.Empty(twice.Changed);
            Assert.Equal("", twice.Reason);

            Assert.Throws<InvalidOperationException>(() => seat.Read("html"));
            Assert.Throws<InvalidOperationException>(() => seat.Edit("html", Pairs("big", "small")));

            Assert.Single(room.Committed);
            Assert.Equal(0, seat.UndoDepth);
            Assert.Equal(before, DocDump.Write(seat.Doc));
            room.AllRead("Hello¶ big world", 2);
        }

        // Step 3a. Fails if Edit turns a change of look into new text: the log then shows an
        // Insert of "big" and a Set that hides the old one, not one Set of bold.
        [Fact]
        [Trait("Priority", "P1")]
        public void Bold_written_in_Markdown_is_a_Set_not_a_rewrite()
        {
            var room = new Room(Seed);

            var result = room.At("B").Edit(Markdown.Format, Pairs("big", "**big**"));

            Assert.Equal(new List<int> { 1 }, result.Changed);
            Assert.Equal(new List<string> { "B#1 1→2 Set b 7..10 bold=1" }, room.Committed);
            room.AllRead("Hello big world", 2);
            Assert.Equal("big", room.Bold());
        }

        // The agent seat's Undo of a heading. A heading's level is on its
        // break, so the # of an Edit is one Set there, never new text. Fails if Edit rewrites the
        // paragraph (an Insert and a hide Set), if an Edit with the text Read gave makes an op or
        // an undo step, if taking the # away leaves the level on the break, or if UndoEdit does
        // not put back the level the break had.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_heading_in_Markdown_is_one_Set_on_its_break_and_UndoEdit_takes_it_back()
        {
            var room = new Room(Seed);
            var seat = room.At("B");

            Assert.Equal(new List<int> { 1 }, seat.Edit(Markdown.Format, Pairs("Hello", "## Hello")).Changed);
            var read = seat.Read(Markdown.Format).Text;
            Assert.Equal("## Hello big world", read);
            Assert.Equal(read, room.At("A").Read(Markdown.Format).Text);

            var same = seat.Edit(Markdown.Format, Pairs("", read));
            Assert.Null(same.Error);
            Assert.Empty(same.Changed);
            Assert.Equal(1, seat.UndoDepth);

            Assert.Equal(new List<int> { 1 }, seat.Edit(Markdown.Format, Pairs("## ", "")).Changed);
            Assert.Equal(new List<string> { "B#1 1→2 Set b 0..1 heading=2", "B#2 2→3 Set b 0..1 heading=null" }, room.Committed);
            room.AllRead(Seed, 3);

            Assert.Equal(new List<int> { 1 }, seat.UndoEdit().Changed);
            Assert.Equal(read, seat.Read(Markdown.Format).Text);
            Assert.Equal(new List<int> { 1 }, seat.UndoEdit().Changed);
            Assert.Equal(Seed, seat.Read(Markdown.Format).Text);
            Assert.Equal(new List<string> { "B#3 3→4 Set b 0..1 heading=2 under", "B#4 4→5 Set b 0..1 heading=null under" }, room.Committed.GetRange(2, 2));
            Assert.Equal(Seed, room.At("A").Read(Markdown.Format).Text);
            room.AllRead(Seed, 5);
        }

        // "A", an empty paragraph and "B" are three blocks; the empty one is the
        // line <br>. Fails if one Edit cannot join them into one paragraph: a quote across the
        // <br> line not found, a break left showing, or a seat that reads otherwise.
        [Fact]
        [Trait("Priority", "P0")]
        public void One_Edit_joins_a_paragraph_an_empty_one_and_the_next()
        {
            var room = new Room("A");
            room.Selects("A", 2, 2);
            room.At("A").Execute(Commands.Enter);
            room.At("A").Execute(Commands.Enter);
            room.At("A").Execute(Commands.Type("B"), Origins.Typed);
            var seat = room.At("B");
            Assert.Equal("A\n\n<br>\n\nB", seat.Read(Markdown.Format).Text);

            var result = seat.Edit(Markdown.Format, Pairs("A\n\n<br>\n\nB", "A B"));

            Assert.Null(result.Error);
            Assert.Equal("A B", seat.Read(Markdown.Format).Text);
            room.AllRead("A B", 5);
        }

        // Fails if Quote finds text with .NET's culture search, which passes over a
        // soft hyphen (U+00AD): it then finds "abc" in "ab\u00ADc". A browser's search does not.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_quote_matches_unit_by_unit_so_a_soft_hyphen_counts()
        {
            var room = new Room("ab\u00ADc");
            var seat = room.At("B");

            Assert.Equal(EditResult.NotFound, seat.Edit(Markdown.Format, Pairs("abc", "x")).Error);
            Assert.Null(seat.Edit(Markdown.Format, Pairs("b\u00ADc", "x")).Error);
            room.AllRead("ax", 2);
        }

        // Coverage review (mutant CV-Qo). A quote is found at every place it starts, overlapping
        // ones too: "ana" is twice in "banana". Fails if the matches are counted without overlap:
        // the Edit then changes the first "ana" though the quote does not say which one.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_quote_that_overlaps_itself_is_found_twice()
        {
            var room = new Room("banana");

            var result = room.At("B").Edit(Markdown.Format, Pairs("ana", "x"));

            Assert.Equal(EditResult.FoundTwice, result.Error);
            Assert.Equal(new List<int> { 1, 1 }, result.Blocks);
            Assert.Empty(room.Committed);
            room.AllRead("banana", 1);
        }

        // Step 3b. Each pair quotes the text the pair before it left: "small world" is only in
        // pair 1's output, and pair 1 takes "big" away. Fails if a pair quotes the view instead,
        // if a refused pair 2 lets pair 1 apply or send or use an id (the hide key would then be
        // B.2), if one call goes out as more than one batch or undo step, or if Unseen names a
        // block while the seat holds nothing.
        [Fact]
        [Trait("Priority", "P0")]
        public void The_edits_of_one_call_apply_in_order_as_one_batch()
        {
            var room = new Room(Seed);
            var seat = room.At("B");
            var before = DocDump.Write(seat.Doc);

            var refused = seat.Edit(Markdown.Format, Pairs("big", "small", "big", "x"));
            Assert.Equal(EditResult.NotFound, refused.Error);
            Assert.Equal(2, refused.Pair);
            Assert.Empty(room.Committed);
            Assert.Equal(0, seat.UndoDepth);
            Assert.Equal(before, DocDump.Write(seat.Doc));

            var result = seat.Edit(Markdown.Format, Pairs("big", "small", "small world", "small **world**"));

            Assert.Null(result.Error);
            Assert.Empty(result.Unseen);
            Assert.Equal(new List<string> { "B#1 1→2 Insert b@7 \"small\"; Set b 12..15 deleted:B.1=1; Set b 16..21 bold=1" }, room.Committed);
            Assert.Equal(1, seat.UndoDepth);
            room.AllRead("Hello small world", 2);
            Assert.Equal("world", room.Bold());

            seat.Undo();
            room.AllRead("Hello big world", 3);
            Assert.Equal("", room.Bold());
        }

        // Step 3b, the nearest rule as built. The view is "Hi", then "The quick brown fox jumps
        // over the lazy dog", then "End". The hint is a window of the quote's length on the
        // longest start of the quote that the text holds (or its end, when that is longer),
        // widened by up to 10 characters each side and kept inside that block. Fails if the
        // window runs into the block before or after, if the end of a quote is never tried, or
        // if a quote with no character in the text still gets a hint or a block.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_quote_not_found_names_the_nearest_text_inside_its_block()
        {
            var room = new Room("Hi");
            room.Selects("A", 3, 3);
            room.At("A").Execute(Commands.Enter);
            room.At("A").Execute(Commands.Type("The quick brown fox jumps over the lazy dog"), Origins.Typed);
            room.At("A").Execute(Commands.Enter);
            room.At("A").Execute(Commands.Type("End"), Origins.Typed);
            var seat = room.At("B");
            Assert.Equal("Hi\n\nThe quick brown fox jumps over the lazy dog\n\nEnd", seat.Read(Markdown.Format).Text);

            // "quick br" is the longest start; 10 characters back would reach into block 1.
            Nearest(seat, "quick brawn", "The quick brown fox jumps", 2);
            // "lazy " is the longest start; 10 characters on would reach into block 3.
            Nearest(seat, "lazy cat", " over the lazy dog", 2);
            // " brown fox", the end, is longer than the start "s".
            Nearest(seat, "slow brown fox", "The quick brown fox jumps ove", 2);

            var none = seat.Edit(Markdown.Format, Pairs("ZX", "x"));
            Assert.Equal(EditResult.NotFound, none.Error);
            Assert.Equal("", none.Nearest);
            Assert.Empty(none.Blocks);
        }

        // Step 3b. B holds "One" and "Two"; A types "!" at the end of "Two", block 2. B's own
        // Edit then adds a block ahead of it, so the "!" is in block 3 when B next reads. Fails
        // if Unseen is left empty, is counted before the seat's own edit, or is not what the
        // next Read names as changed.
        [Fact]
        [Trait("Priority", "P0")]
        public void Unseen_names_the_blocks_the_next_Read_names_as_changed()
        {
            var room = new Room("One");
            room.Selects("A", 4, 4);
            room.At("A").Execute(Commands.Enter);
            room.At("A").Execute(Commands.Type("Two"), Origins.Typed);
            var seat = room.At("B");
            seat.Hold = true;
            Assert.Equal("One\n\nTwo", seat.Read(Markdown.Format).Text);

            room.Selects("A", 8, 8);
            room.At("A").Execute(Commands.Type("!"), Origins.Typed);

            Assert.Equal(new List<int> { 2 }, seat.Edit(Markdown.Format, Pairs("Three", "3")).Unseen);

            var result = seat.Edit(Markdown.Format, Pairs("One", "One\n\nOne and a half"));
            Assert.Null(result.Error);
            Assert.Equal(new List<int> { 3 }, result.Unseen);

            var read = seat.Read(Markdown.Format);
            Assert.Equal(result.Unseen, read.Changed);
            Assert.Equal("One\n\nOne and a half\n\nTwo!", read.Text);
            room.AllRead("One¶One and a half¶Two!", 5);
        }

        // Step 4. B holds and reads "Hello big world", then "Two". A types "!" at the end of
        // "Two" (item 20); B holds it. B, on its view, changes "world" to "earth and all": an
        // Insert of 13 items at 11, so the "!" is at 33 once in. B reads, then undoes. Fails if
        // the undo takes back anything of A's or leaves part of B's edit (H-c: the ops held for
        // the undo steps do not move over B's own edit, so at the Read the steps meet A's "!"
        // at 20, inside B's new text; the step that hides it grows and keeps the "w" of "world"
        // hidden), if UndoEdit names the wrong blocks, sends something when nothing is left to
        // undo, or changes A's undo steps.
        [Fact]
        [Trait("Priority", "P0")]
        public void Undo_takes_back_only_the_seats_own_edit()
        {
            var room = new Room(Seed);
            var a = room.At("A");
            room.Selects("A", 16, 16);
            a.Execute(Commands.Enter);
            a.Execute(Commands.Type("Two"), Origins.Typed);
            var seat = room.At("B");
            seat.Hold = true;
            Assert.Equal("Hello big world\n\nTwo", seat.Read(Markdown.Format).Text);

            // The caret moves away and back, so the "!" is an undo step of its own.
            room.Selects("A", 19, 19);
            room.Selects("A", 20, 20);
            a.Execute(Commands.Type("!"), Origins.Typed);
            Assert.Equal(3, a.UndoDepth);

            Assert.Null(seat.Edit(Markdown.Format, Pairs("world", "earth and all")).Error);
            Assert.Equal("Hello big earth and all\n\nTwo!", seat.Read(Markdown.Format).Text);

            var undo = seat.UndoEdit();

            Assert.Null(undo.Error);
            Assert.Equal(new List<int> { 1 }, undo.Changed);
            Assert.Empty(undo.Unseen);
            Assert.Equal(0, seat.UndoDepth);
            Assert.Equal(3, a.UndoDepth);
            room.AllRead("Hello big world¶Two!", 6);

            var none = seat.UndoEdit();
            Assert.Null(none.Error);
            Assert.Empty(none.Changed);
            Assert.Equal(5, room.Committed.Count);

            // A's own undo still takes back its "!". B holds it until it reads.
            a.Undo();
            Assert.Equal(1, seat.Held);
            Assert.Equal("Hello big world\n\nTwo", seat.Read(Markdown.Format).Text);
            room.AllRead("Hello big world¶Two", 7);
        }

        // Step 4. B bolds "world" through Edit. A, on a slow wire, has not seen it and bolds
        // "wor": committed after B's, and held by B. B undoes before it reads, on a view where
        // "world" is all its own bold. Fails if that undo, as sent, does not give way to A's Set
        // on purpose ("wor" would end plain everywhere), or if UndoEdit names the wrong blocks.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_made_while_holding_gives_way()
        {
            var room = new Room(Seed);
            var seat = room.At("B");
            seat.Hold = true;
            seat.Read(Markdown.Format);
            room.Stall("A");
            Assert.Null(seat.Edit(Markdown.Format, Pairs("world", "**world**")).Error);
            room.Selects("A", 11, 14);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            room.Unstall("A");
            Assert.Equal(1, seat.Held);

            var undo = seat.UndoEdit();

            Assert.Equal(new List<int> { 1 }, undo.Changed);
            Assert.Equal(new List<int> { 1 }, undo.Unseen);
            Assert.Equal("Hello big **wor**ld", seat.Read(Markdown.Format).Text);
            room.AllRead("Hello big world", 4);
            Assert.Equal("wor", room.Bold());
        }

        // Step 4b (lead ruling on concern 1). B bolds the whole line; A types "X" ahead of it and
        // bolds "big", and both commit first, while B's batch is still in flight; then B undoes.
        // "big" stays bold whether B holds or not, and whether it Reads before the undo or after.
        // Fails if an undo made before Read meets only the held ops as they land on B's own edit
        // (B's bold covered A's, so nothing is left to give way to and "big" ends plain), or
        // meets A's bold at its own offsets, not brought back over the "X" ahead of it ("ig "
        // stays bold).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_before_Read_keeps_formatting_committed_under_it()
        {
            foreach (var path in new[] { "not holding", "Read first", "undo before Read" })
            {
                var room = new Room(Seed);
                var seat = room.At("B");
                seat.Hold = path != "not holding";
                seat.Read(Markdown.Format);
                room.Stall("B");
                Assert.Null(seat.Edit(Markdown.Format, Pairs(Seed, "**" + Seed + "**")).Error);
                room.Selects("A", 1, 1);
                room.At("A").Execute(Commands.Type("X"), Origins.Typed);
                room.Selects("A", 8, 11);
                room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
                room.Unstall("B");
                Assert.Equal(new List<string> { "A#1 1→2 Insert b@1 \"X\"", "A#2 2→3 Set b 8..11 bold=1", "B#1 1→4 Set b 2..17 bold=1" }, room.Committed);

                if (path == "Read first") seat.Read(Markdown.Format);
                Assert.Equal(new List<int> { 1 }, seat.UndoEdit().Changed);
                seat.Read(Markdown.Format);

                room.AllRead("X" + Seed, 5);
                Assert.Equal(path + ": big", path + ": " + room.Bold());
            }
        }

        // B bolds "world" through Edit and, unseen, A bolds all of
        // it after. B's undo, made while it holds A's bold, has nothing left to take back: it
        // changes nothing in B's view, sends nothing and names no block, so the console says
        // "undo: no change". Fails if the undo changes B's view before it meets A's bold (it
        // named block 1 though nothing was sent).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_that_gives_way_completely_changes_nothing_and_names_no_block()
        {
            var room = new Room(Seed);
            var seat = room.At("B");
            seat.Hold = true;
            seat.Read(Markdown.Format);
            room.Stall("A");
            Assert.Null(seat.Edit(Markdown.Format, Pairs("world", "**world**")).Error);
            room.Selects("A", 11, 16);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            room.Unstall("A");
            Assert.Equal(1, seat.Held);

            var undo = seat.UndoEdit();

            Assert.Empty(undo.Changed);
            Assert.Equal(new List<int> { 1 }, undo.Unseen);
            Assert.Equal(0, seat.UndoDepth);
            Assert.Equal(2, room.Committed.Count);
            Assert.Equal("Hello big **world**", seat.Read(Markdown.Format).Text);
            room.AllRead(Seed, 3);
            Assert.Equal("world", room.Bold());
        }

        // The holding seat. A colours "big" blue (v2), unseen by B, which holds
        // and colours the whole line red on its own view (v3). B undoes after Read or before it.
        // A's blue stays and the rest is plain again: under B's red, "big" was blue. Fails if
        // the undo gives way on "big" ("big" keeps B's red).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_holding_seats_undo_puts_back_the_colour_committed_under_its_edit_before_or_after_Read()
        {
            foreach (var path in new[] { "Read first", "undo before Read" })
            {
                var room = new Room(Seed);
                var seat = room.At("B");
                seat.Hold = true;
                seat.Read(Markdown.Format);
                room.Selects("A", 7, 10);
                room.At("A").Execute(Commands.Mark(SpecTable.Color, "blue"));
                room.Selects("B", 1, 16);
                seat.Execute(Commands.Mark(SpecTable.Color, "red"));
                if (path == "Read first") seat.Read(Markdown.Format);

                seat.Undo();
                seat.Read(Markdown.Format);

                Assert.Equal(path + ": 1..7 -; 7..10 blue; 10..16 -", path + ": " + room.Runs(SpecTable.Color));
                room.AllRead(Seed, 4);
            }
        }

        // The Tester's row: A colours "big" red; B holds, Reads and Edits
        // big → large. Markdown cannot show the colour, so "large" takes it from what it replaces.
        // With a pair ahead of it ("Hello" → "Oh hello", 4 items in, 1 hidden), the second pair's
        // look is read where the first left the text. UndoEdit brings "big" back, still red.
        // Fails if new items get only what the Markdown shows ("large" plain), or if a later
        // pair reads its look where the text was before the pairs ahead of it ("wor": plain).
        [Fact]
        [Trait("Priority", "P0")]
        public void F8_a_red_word_stays_red_when_an_Edit_replaces_it()
        {
            foreach (var first in new[] { false, true })
            {
                var room = new Room(Seed);
                room.Selects("A", 7, 10);
                room.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
                var seat = room.At("B");
                seat.Hold = true;
                seat.Read(Markdown.Format);

                var pairs = first ? Pairs("Hello", "Oh hello", "big", "large") : Pairs("big", "large");
                Assert.Null(seat.Edit(Markdown.Format, pairs).Error);
                var text = first ? "Oh hello large world" : "Hello large world";
                room.AllRead(text, 3);
                Assert.Equal(first ? "1..11 -; 11..19 red; 19..25 -" : "1..7 -; 7..15 red; 15..21 -", room.Runs(SpecTable.Color));

                seat.UndoEdit();
                room.AllRead(Seed, 4);
                Assert.Equal(first ? "1..11 -; 11..19 red; 19..25 -" : "1..7 -; 7..15 red; 15..21 -", room.Runs(SpecTable.Color));
            }
        }

        // The look an Edit adds leaves bold to the Markdown. On a red "big", big → **large** makes
        // "large" bold and red; on a bold red "big", **big** → large makes it red and not bold.
        // Fails if the look the Edit adds carries bold (the unbolded "large" stays bold), or replaces
        // what the Markdown shows ("**large**" is not bold).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_bold_edit_still_sets_bold_and_an_unbold_one_clears_it_on_a_red_word()
        {
            foreach (var bold in new[] { false, true })
            {
                var room = bold ? new Room(Seed, BigBold()) : new Room(Seed);
                room.Selects("A", 7, 10);
                room.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
                var seat = room.At("B");
                seat.Read(Markdown.Format);

                Assert.Null(seat.Edit(Markdown.Format, bold ? Pairs("**big**", "large") : Pairs("big", "**large**")).Error);
                room.AllRead("Hello large world", 3);
                Assert.Equal(bold ? "" : "large", room.Bold());
                Assert.Equal("1..7 -; 7..15 red; 15..21 -", room.Runs(SpecTable.Color));
            }
        }

        // The unbold case (see Unbolded). B's undo takes its bold off all of
        // the line, "big" too: under B's bold, "big" was plain (A's). Holding or not, Read before
        // the undo or after. Fails if the undo gives way on "big" ("big" stays bold).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_puts_back_the_unbold_committed_under_it_on_every_path()
        {
            foreach (var path in Paths)
            {
                var room = Unbolded(path);
                var seat = room.At("B");

                seat.UndoEdit();
                seat.Read(Markdown.Format);

                Assert.Equal(path + ": ", path + ": " + room.Bold());
                room.AllRead("X" + Seed, 5);
            }
        }

        // The unbold case, then B redoes: B's bold is back on all of its text, and
        // "X" stays plain. Fails if the redo gives way again to A's unbold, which the undo made
        // before Read already took in ("big" plain after the redo).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_redo_after_the_unbold_undo_brings_back_all_of_its_bold_on_every_path()
        {
            foreach (var path in Paths)
            {
                var room = Unbolded(path);
                var seat = room.At("B");
                seat.UndoEdit();
                seat.Read(Markdown.Format);
                Assert.Equal(path + ": ", path + ": " + room.Bold());

                seat.Redo();
                seat.Read(Markdown.Format);

                Assert.Equal(path + ": Hello big world", path + ": " + room.Bold());
                room.AllRead("X" + Seed, 6);
            }
        }

        // A redo where the undo's correction does not reach. A greens "big" while B holds. B reds the line, blues
        // "big", and undoes the blue before Read: its older red edit takes A's green, so the
        // undone step takes none of it and opens no skip for its redo. After Read B redoes:
        // "big" is blue again. Fails if a step meets again a held Set it took in at the undo
        // (the redo gives way to the green and "big" stays red).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_redo_after_Read_brings_back_an_edit_undone_before_it_when_an_older_edit_took_the_held_Set()
        {
            var room = new Room(Seed);
            var seat = room.At("B");
            seat.Hold = true;
            room.Selects("A", 7, 10);
            room.At("A").Execute(Commands.Mark(SpecTable.Color, "green"));
            room.Selects("B", 1, 16);
            seat.Execute(Commands.Mark(SpecTable.Color, "red"));
            room.Selects("B", 7, 10);
            seat.Execute(Commands.Mark(SpecTable.Color, "blue"));
            seat.Undo();
            seat.Read(Markdown.Format);
            Assert.Equal("1..16 red", room.Runs(SpecTable.Color));

            seat.Redo();

            Assert.Equal("1..7 red; 7..10 blue; 10..16 red", room.Runs(SpecTable.Color));
            room.AllRead(Seed, 6);
        }

        // B holds. A moves Two above One and bolds "Tw"; B holds both. B, on its own view,
        // bolds One and Two through Edit, committed after A's bold, and undoes before Read. B's
        // bold goes, all of it; A's "Tw" stays: under B's edit it was bold. Fails if the held
        // bold meets B's step at its offsets after the move, not before it: the undo then keeps
        // B's bold on "On" and takes A's off "Tw".
        [Fact]
        [Trait("Priority", "P1")]
        public void A_holding_seats_undo_meets_a_held_Set_where_it_lay_before_a_held_Move()
        {
            var room = new Room("One\nTwo");
            var seat = room.At("B");
            seat.Hold = true;
            seat.Read(Markdown.Format);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.MoveUp);
            room.Selects("A", 1, 3);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            Assert.Null(seat.Edit(Markdown.Format, Pairs("One", "**One**", "Two", "**Two**")).Error);

            seat.UndoEdit();
            seat.Read(Markdown.Format);

            room.AllRead("Two¶One", 5);
            Assert.Equal("Tw", room.Bold());
        }

        // B holds and bolds "big" through Edit. A, having seen it, types a bold "Z" inside
        // it, unbolds the Z and bolds "world"; B holds all three. B undoes before Read, Reads and
        // redoes: "big" is bold again and the Z stays plain, as when B does not hold. Fails if the
        // redo step skips A's unbold, which the undo met nowhere: it set only A's held Z.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_redo_after_Read_leaves_plain_what_another_seat_unbolded_inside_its_range()
        {
            foreach (var hold in new[] { false, true })
            {
                var room = new Room(Seed);
                var seat = room.At("B");
                seat.Hold = hold;
                seat.Read(Markdown.Format);
                Assert.Null(seat.Edit(Markdown.Format, Pairs("big", "**big**")).Error);
                room.Selects("A", 8, 8);
                room.At("A").Execute(Commands.Type("Z"));
                room.Selects("A", 8, 9);
                room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
                room.Selects("A", 12, 17);
                room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
                Assert.Equal(hold ? 3 : 0, seat.Held);

                seat.UndoEdit();
                seat.Read(Markdown.Format);
                seat.Redo();

                room.AllRead("Hello bZig world", 7);
                Assert.Equal("hold " + hold.ToString() + ": bigworld", "hold " + hold.ToString() + ": " + room.Bold());
            }
        }

        // A makes "Two" a bullet at level 2, quoted and right-aligned. Markdown shows all of
        // it but the alignment (step 6), so B's pairs carry the markers and the alignment rides
        // on the break. B adds a paragraph above "Two" through Edit, then takes out the two above
        // it. Each time the shape stays on "Two", and "New" is plain. A split, as Enter, gives both
        // halves the shape, and a join keeps the first's. Fails if the break the diff keeps
        // carries its shape to other text: after the add "New" has it and "Two" is plain; after
        // the removal "Two" is plain, as "One" was; after the join the line takes the second's shape.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_Edit_that_adds_or_removes_a_paragraph_leaves_each_shape_on_its_own_paragraph()
        {
            var room = new Room("One\nTwo");
            room.Selects("A", 6, 6);
            foreach (var command in new[] { Commands.Block(SpecTable.List, "bullet"), Commands.Indent(1), Commands.Block(SpecTable.Quote, SpecTable.On), Commands.Block(SpecTable.Align, "right") })
            {
                room.At("A").Execute(command);
            }

            string Shapes() => room.Shapes(SpecTable.List) + " | " + room.Shapes(SpecTable.Level) + " | " + room.Shapes(SpecTable.Quote) + " | " + room.Shapes(SpecTable.Align);
            var seat = room.At("B");
            seat.Read(Markdown.Format);
            Assert.Null(seat.Edit(Markdown.Format, Pairs(">   - Two", "New\n\n>   - Two")).Error);
            room.AllRead("One¶New¶Two", 6);
            Assert.Equal("adds: -; -; bullet | -; -; 2 | -; -; 1 | -; -; right", "adds: " + Shapes());

            Assert.Null(seat.Edit(Markdown.Format, Pairs("One\n\nNew\n\n", "")).Error);
            room.AllRead("Two", 7);
            Assert.Equal("removes: bullet | 2 | 1 | right", "removes: " + Shapes());

            Assert.Null(seat.Edit(Markdown.Format, Pairs("Two", "Tw\n\n>   - o")).Error);
            room.AllRead("Tw¶o", 8);
            Assert.Equal("splits: bullet; bullet | 2; 2 | 1; 1 | right; right", "splits: " + Shapes());

            // A takes the list off "o" (item 12: the struck items stay in the model), which keeps its level, now a comment
            // line above it; B joins the two again, and the line keeps the first's shape.
            room.Selects("A", 13, 13);
            room.At("A").Execute(Commands.Block(SpecTable.List, "bullet"));
            Assert.Equal("toggled: bullet; - | 2; 2 | 1; 1 | right; right", "toggled: " + Shapes());
            Assert.Null(seat.Edit(Markdown.Format, Pairs("Tw\n\n<!-- level: 2 -->\n> o", "Two")).Error);
            room.AllRead("Two", 10);
            Assert.Equal("joins: bullet | 2 | 1 | right", "joins: " + Shapes());
        }

        // The same, round 1: the paragraph B removes or adds starts with the same letters as "Two",
        // which A shaped as in the fact above (B's pair carries its markers, as there). Removing
        // "Tea" leaves "Two" shaped; adding "Tall"
        // above it leaves "Tall" plain. Fails if the change is placed where the common start of
        // the two texts ends, inside the kept paragraph: the shape then goes with the wrong break.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_Edit_next_to_a_paragraph_with_the_same_first_letters_leaves_its_shape_on_it()
        {
            var cases = new[]
            {
                new { Start = "One\nTwo", At = 6, Find = ">   - Two", Replace = "Tall\n\n>   - Two", Text = "One¶Tall¶Two", Shapes = "-; -; bullet | -; -; 2 | -; -; 1 | -; -; right" },
                new { Start = "Tea\nTwo", At = 6, Find = "Tea\n\n", Replace = "", Text = "Two", Shapes = "bullet | 2 | 1 | right" },
            };

            foreach (var c in cases)
            {
                var room = new Room(c.Start);
                room.Selects("A", c.At, c.At);
                foreach (var command in new[] { Commands.Block(SpecTable.List, "bullet"), Commands.Indent(1), Commands.Block(SpecTable.Quote, SpecTable.On), Commands.Block(SpecTable.Align, "right") })
                {
                    room.At("A").Execute(command);
                }

                var seat = room.At("B");
                seat.Read(Markdown.Format);
                Assert.Null(seat.Edit(Markdown.Format, Pairs(c.Find, c.Replace)).Error);
                room.AllRead(c.Text, 6);
                var shapes = room.Shapes(SpecTable.List) + " | " + room.Shapes(SpecTable.Level) + " | " + room.Shapes(SpecTable.Quote) + " | " + room.Shapes(SpecTable.Align);
                Assert.Equal(c.Find + ": " + c.Shapes, c.Find + ": " + shapes);
            }
        }

        // B removes the last paragraph, and the two texts share their last
        // letter ("."). A types "!" at the end of "Hello." while B holds. Every seat reads "Hello.!".
        // Fails if the change, which starts at the break after "Hello.", slides back over the "."
        // the paragraphs share: B's hide then covers the offset where "!" went in, and hides it.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_Edit_that_removes_the_last_paragraph_keeps_text_typed_at_the_end_of_the_one_before()
        {
            var room = new Room("Hello.\nWorld.");
            var seat = room.At("B");
            seat.Hold = true;
            seat.Read(Markdown.Format);
            room.Selects("A", 7, 7);
            room.At("A").Execute(Commands.Type("!"), Origins.Typed);

            Assert.Null(seat.Edit(Markdown.Format, Pairs("\n\nWorld.", "")).Error);
            seat.Read(Markdown.Format);
            room.AllRead("Hello.!", 3);
        }

        // B removes or adds the last paragraph after "Done.", which A right-aligned, a shape
        // Markdown does not show (since step 6 it shows a bullet); both end in "Done.". The
        // alignment stays on "Done.". An added paragraph below takes the shape of the one it
        // follows, as Enter at its end does. And when B removes a red "World." after "Hello.", the
        // "." left is Hello's own, not red. Fails if the change slides back from the break into
        // "Done." or "Hello.": the removal then gives "Done." the second break's shape (none), the
        // add takes the alignment off "Done.", and the "." left is World's.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_Edit_that_adds_or_removes_the_last_paragraph_leaves_the_one_before_its_shape_and_its_own_letters()
        {
            var cases = new[]
            {
                new { Start = "Done.\nAll Done.", Find = "\n\nAll Done.", Replace = "", Text = "Done.", Shapes = "right" },
                new { Start = "Done.", Find = "Done.", Replace = "Done.\n\nAll Done.", Text = "Done.¶All Done.", Shapes = "right; right" },
            };

            foreach (var c in cases)
            {
                var room = new Room(c.Start);
                room.Selects("A", 1, 1);
                room.At("A").Execute(Commands.Block(SpecTable.Align, "right"));
                var seat = room.At("B");
                seat.Read(Markdown.Format);
                Assert.Null(seat.Edit(Markdown.Format, Pairs(c.Find, c.Replace)).Error);
                room.AllRead(c.Text, 3);
                Assert.Equal(c.Text + ": " + c.Shapes, c.Text + ": " + room.Shapes(SpecTable.Align));
            }

            var red = new Room("Hello.\nWorld.");
            red.Selects("A", 8, 14);
            red.At("A").Execute(Commands.Mark(SpecTable.Color, "red"));
            var b = red.At("B");
            b.Read(Markdown.Format);
            Assert.Null(b.Edit(Markdown.Format, Pairs("\n\nWorld.", "")).Error);
            red.AllRead("Hello.", 3);
            var shown = b.Doc.Open(Doc.Body).Items.FindAll(item => ParaText.IsText(item, b.Specs) && item.Props.Get(SpecTable.Color) != null);
            Assert.Equal("red text shown: ", "red text shown: " + string.Concat(shown.ConvertAll(item => item.Text)));
        }

        // B reds "big" while holding. A types "Oh " at the start, then blues "big"; B holds both.
        // B types "X" inside "big", Reads, and undoes the X and then the red: "big" keeps A's
        // newer blue, all of it. Fails if B's own ops reach the held blue without moving past
        // the held "Oh " first (the blue then misses "b", and the undo takes "b" back to plain).
        [Fact]
        [Trait("Priority", "P1")]
        public void An_undo_after_Read_gives_way_to_a_held_Set_behind_a_held_Insert_with_typing_between()
        {
            var room = new Room(Seed);
            var seat = room.At("B");
            seat.Hold = true;
            room.Selects("B", 7, 10);
            seat.Execute(Commands.Mark(SpecTable.Color, "red"));
            room.Selects("A", 1, 1);
            room.At("A").Execute(Commands.Type("Oh "));
            room.Selects("A", 10, 13);
            room.At("A").Execute(Commands.Mark(SpecTable.Color, "blue"));
            room.Selects("B", 8, 8);
            seat.Execute(Commands.Type("X"));
            seat.Read(Markdown.Format);

            seat.Undo();
            seat.Undo();

            // "X", hidden, is blue too: typed inside the blue run, it took it.
            Assert.Equal("1..10 -; 10..14 blue; 14..20 -", room.Runs(SpecTable.Color));

            // The red's undo gave way completely: no batch.
            room.AllRead("Oh " + Seed, 6);
        }

        // B undoes before its edit commits (see Slow). The undo op restored
        // B's own view, which lacks A's Set, so at B's next Read B sends a correction (B#3): "big"
        // ends as A set it. Fails if nothing corrects the undo op (bold: nothing bold; unbold:
        // "big" bold).
        [Fact]
        [Trait("Priority", "P0")]
        public void An_undo_made_before_its_edit_commits_is_corrected_at_the_next_Read()
        {
            foreach (var unbold in new[] { false, true })
            {
                var room = Slow(unbold, false);
                var seat = room.At("B");

                seat.UndoEdit();
                room.Unstall("B");
                seat.Read(Markdown.Format);

                var name = unbold ? "unbold" : "bold";
                Assert.Equal(name + ": " + (unbold ? "" : "big"), name + ": " + room.Bold());
                Assert.Equal("B#3 4→5 Set b 7..10 bold=" + (unbold ? "null" : "1") + " under", room.Committed[3]);
                room.AllRead(Seed, 5);
            }
        }

        // The same with a held Insert: A also types "Oh " at the start (v3) before B Reads. The
        // correction made at A's Set is carried over the Insert after it. Fails without the carry
        // (it lands on "lo ", not "big").
        [Fact]
        [Trait("Priority", "P1")]
        public void A_correction_lands_on_the_text_it_corrects_after_a_held_Insert_ahead_of_it()
        {
            foreach (var unbold in new[] { false, true })
            {
                var room = Slow(unbold, true);
                var seat = room.At("B");

                seat.UndoEdit();
                room.Unstall("B");
                seat.Read(Markdown.Format);

                var name = unbold ? "unbold" : "bold";
                Assert.Equal(name + ": " + (unbold ? "" : "big"), name + ": " + room.Bold());
                Assert.Equal("B#3 5→6 Set b 10..13 bold=" + (unbold ? "null" : "1") + " under", room.Committed[4]);
                room.AllRead("Oh " + Seed, 6);
            }
        }

        // The redo link. After that undo before the commit, B redoes, after its Read or before it. The redo
        // brings back B's bold on all of the line. Fails if the redo of a corrected undo gives
        // way to A's Set (redo after Read, bold: "big" plain). The other three cases pass without
        // the undo's correction and guard a redo that drops or doubles the correction.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_redo_of_a_corrected_undo_brings_back_the_whole_edit()
        {
            foreach (var unbold in new[] { false, true })
            {
                foreach (var beforeRead in new[] { false, true })
                {
                    var room = Slow(unbold, false);
                    var seat = room.At("B");
                    seat.UndoEdit();
                    if (beforeRead) seat.Redo();
                    room.Unstall("B");
                    seat.Read(Markdown.Format);
                    if (!beforeRead) seat.Redo();
                    seat.Read(Markdown.Format);

                    var name = (unbold ? "unbold" : "bold") + (beforeRead ? ", redo before Read" : ", redo after Read");
                    Assert.Equal(name + ": Hello big world", name + ": " + room.Bold());
                    room.AllRead(Seed, room.Committed.Count + 1);
                }
            }
        }

        private static readonly string[] Paths = { "not holding", "Read first", "undo before Read" };

        // "big" starts bold. B bolds the whole line, in flight; A types "X" ahead of it and
        // un-bolds "big", and both commit first. B Reads first when the path says so.
        private static Room Unbolded(string path)
        {
            var room = new Room(Seed, BigBold());
            var seat = room.At("B");
            seat.Hold = path != "not holding";
            seat.Read(Markdown.Format);
            room.Stall("B");
            room.Selects("B", 1, 16);
            seat.Execute(Commands.Toggle(SpecTable.Bold));
            room.Selects("A", 1, 1);
            room.At("A").Execute(Commands.Type("X"), Origins.Typed);
            room.Selects("A", 8, 11);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            room.Unstall("B");
            if (path == "Read first") seat.Read(Markdown.Format);
            return room;
        }

        // How an undo before the commit starts: B holds and Reads; its wire is slow. A bolds
        // "big" (v2), or un-bolds it when unbold ("big" starts bold), and with insert then types
        // "Oh " at the start (v3). B, not having seen them, bolds the whole line: through Edit,
        // or with the toolbar when unbold.
        private static Room Slow(bool unbold, bool insert)
        {
            var room = unbold ? new Room(Seed, BigBold()) : new Room(Seed);
            var seat = room.At("B");
            seat.Hold = true;
            seat.Read(Markdown.Format);
            room.Stall("B");
            room.Selects("A", 7, 10);
            room.At("A").Execute(Commands.Toggle(SpecTable.Bold));
            if (insert)
            {
                room.Selects("A", 1, 1);
                room.At("A").Execute(Commands.Type("Oh "), Origins.Typed);
            }

            if (unbold)
            {
                room.Selects("B", 1, 16);
                seat.Execute(Commands.Toggle(SpecTable.Bold));
            }
            else
            {
                Assert.Null(seat.Edit(Markdown.Format, Pairs(Seed, "**" + Seed + "**")).Error);
            }

            return room;
        }

        private static SetOp BigBold()
        {
            return new SetOp(Doc.Body, 7, 10, SpecTable.Bold, SpecTable.On);
        }

        // A refused Edit of one pair, its hint and the one block it names.
        private static void Nearest(Session seat, string find, string nearest, int block)
        {
            var result = seat.Edit(Markdown.Format, Pairs(find, "x"));
            Assert.Equal(EditResult.NotFound, result.Error);
            Assert.Equal(nearest, result.Nearest);
            Assert.Equal(new List<int> { block }, result.Blocks);
        }

        // Find, replace, find, replace, ...
        // Slice 5 step 4, found by hand: an Edit that changes only an equation's source said "no
        // change". Its ops are all in the flow the equation owns, and its block is changed: for the
        // Edit, for its undo, and for a holding seat's Read. Fails if BlocksUnder looks only at the
        // body's own items and not at the flows its objects own.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_change_to_an_objects_source_names_its_block_as_changed()
        {
            var room = new Room(Seed);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Object("math", "x"));
            room.At("A").Hold = true;
            var seat = room.At("B");

            Assert.Equal(new List<int> { 1 }, seat.Edit(Markdown.Format, Pairs("$x$", "$y$")).Changed);
            Assert.Equal(new List<int> { 1 }, room.At("A").Read(Markdown.Format).Changed);
            Assert.Equal(new List<int> { 1 }, seat.UndoEdit().Changed);
        }

        // An LLM's view names a picture by its label and never holds its data (Amendment 2): an Edit of the text
        // around it, and a whole replace with the view, keep the picture; a label no definition gives is refused.
        // Fails if Read shows base64, if either Edit drops or changes the picture, or if a made-up label is applied.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_LLM_view_names_a_picture_by_its_label_and_an_Edit_keeps_its_data()
        {
            const string Red = "data:image/png;base64,UkVE";
            var seat = new Session("L", "user-L", new Doc(), 0, SpecTable.Standard());
            Assert.Null(seat.Edit(Markdown.Format, Pairs("", "Hello ![p](" + Red + ") world")).Error);
            var view = seat.Read(Markdown.Format).Text;
            Assert.DoesNotContain("base64", view);

            Assert.Null(seat.Edit(Markdown.Format, Pairs("world", "there")).Error);
            var refused = seat.Edit(Markdown.Format, Pairs("Hello", "Hello ![x][img-0000]"));
            Assert.Equal(EditResult.NotKept, refused.Error);
            Assert.Contains(Markdown.ImageReference, refused.Lost);
            Assert.Null(seat.Edit(Markdown.Format, Pairs("", seat.Read(Markdown.Format).Text + "\n\nmore")).Error);

            var srcs = "";
            foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Type == Markdown.Image) srcs += item.Props.Get("src") + ";";
            Assert.Equal(Red + ";", srcs);
            Assert.EndsWith(" there\n\nmore", seat.Read(Markdown.Format).Text);
        }

        private static List<FindReplace> Pairs(params string[] findThenReplace)
        {
            var pairs = new List<FindReplace>();
            for (var i = 0; i < findThenReplace.Length; i += 2) pairs.Add(new FindReplace(findThenReplace[i], findThenReplace[i + 1]));
            return pairs;
        }
    }
}
