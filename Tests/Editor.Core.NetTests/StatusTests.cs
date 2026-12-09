namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Xunit;

    // Contract "a command, undo or redo that changes nothing says why, in one line" (step 7, the
    // seat's Status): each note's text, and "" once one does its work.
    public class StatusTests
    {
        private const string Seed = "Hello big world";

        // The notes of Link and Indent. Fails if a white-space address is not "Type a link
        // address", a caret not "Select the text to link", an address that is not safe at a caret
        // not the safe-only line (the caret checked first), an outdent at level 1 not "Already at
        // the first level", or if a command that works keeps the last note.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_and_Indent_say_why_they_change_nothing_and_nothing_when_they_work()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link(" \t"));
            Assert.Equal("Type a link address", seat.Status);
            room.Selects("A", 7, 7);
            seat.Execute(Commands.Link("https://example.test"));
            Assert.Equal("Select the text to link", seat.Status);
            seat.Execute(Commands.Link("javascript:x"));
            Assert.Equal("Links must start with http://, https:// or mailto:, or be a relative path", seat.Status);
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("Already at the first level", seat.Status);
            seat.Execute(Commands.Indent(1));
            Assert.Equal("", seat.Status);
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("", seat.Status);

            Assert.Equal(new[] { "A#1 1→2 Set b 0..16 level=2", "A#2 2→3 Set b 0..16 level=null" }, room.Committed);
        }

        // The notes of undo and redo. Fails if an undo with nothing of the seat's left is not
        // "Nothing of yours to undo", a redo with nothing left or one that works says anything,
        // an undo that works does, or an undo or redo of an edit others already replaced is not
        // "Others already replaced that edit; nothing changed", or sends a batch.
        [Fact]
        [Trait("Priority", "P1")]
        public void Undo_and_redo_say_why_they_change_nothing()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            seat.Undo();
            Assert.Equal("Nothing of yours to undo", seat.Status);
            seat.Redo();
            Assert.Equal("", seat.Status);

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Mark(SpecTable.Color, "red"));
            seat.Undo();
            Assert.Equal("", seat.Status);
            seat.Undo();
            Assert.Equal("Nothing of yours to undo", seat.Status);
            seat.Redo();
            Assert.Equal("", seat.Status);

            // B colours the same text blue, so A's red is replaced: A's undo and redo change nothing.
            room.Selects("B", 7, 10);
            room.At("B").Execute(Commands.Mark(SpecTable.Color, "blue"));
            var sent = room.Committed.Count;
            seat.Undo();
            Assert.Equal("Others already replaced that edit; nothing changed", seat.Status);
            seat.Redo();
            Assert.Equal("Others already replaced that edit; nothing changed", seat.Status);

            Assert.Equal(sent, room.Committed.Count);
            Assert.Equal("1..7 -; 7..10 blue; 10..16 -", room.Runs(SpecTable.Color));
        }

        // An address that is not safe links nothing, sends nothing and leaves no undo step,
        // and the note says why. javascript: and data: run script; a no-break space ahead of the
        // scheme and a soft hyphen inside it look safe and are not. Fails if SafeLink lets
        // one through: trims past ASCII white space, or matches with the soft hyphen in.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData("javascript:alert(1)")]
        [InlineData("data:text/html,x")]
        [InlineData(" https://example.test")]
        [InlineData("ht­tps://example.test")]
        public void An_address_that_is_not_safe_links_nothing_and_says_so(string address)
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link(address));

            Assert.Equal("Links must start with http://, https:// or mailto:, or be a relative path", seat.Status);
            Assert.Empty(room.Committed);
            Assert.Equal(0, seat.UndoDepth);
        }

        // Accept or Keep where no text is struck changes nothing and says so, as
        // Link and Indent do; on struck text each does its work and says nothing. Fails if Accept
        // or Keep gives no note with nothing struck, or keeps it once it works.
        [Fact]
        [Trait("Priority", "P1")]
        public void Accept_and_Keep_with_no_struck_text_say_to_select_it()
        {
            var specs = SpecTable.Standard();
            var big = specs.HideKey("x.1");
            var world = specs.HideKey("x.2");
            var room = new Room(
                Seed,
                new SetOp(Doc.Body, 7, 10, big, SpecTable.On),
                new SetOp(Doc.Body, 7, 10, specs.PartnerOf(big), SpecTable.On),
                new SetOp(Doc.Body, 11, 16, world, SpecTable.On),
                new SetOp(Doc.Body, 11, 16, specs.PartnerOf(world), SpecTable.On));
            var seat = room.At("A");

            room.Selects("A", 1, 6);
            seat.Execute(Commands.Accept);
            Assert.Equal("Select the struck text to accept or keep it", seat.Status);
            room.Selects("A", 3, 3);
            seat.Execute(Commands.Keep);
            Assert.Equal("Select the struck text to accept or keep it", seat.Status);
            Assert.Empty(room.Committed);

            room.Selects("A", 8, 8);
            seat.Execute(Commands.Accept);
            Assert.Equal("", seat.Status);
            Assert.Equal("world", room.Struck());
            room.Selects("A", 12, 12);
            seat.Execute(Commands.Keep);
            Assert.Equal("", seat.Status);
            Assert.Equal("", room.Struck());

            Assert.Equal(
                new[] { "A#1 1→2 Set b 7..10 deleted:A.1=1", "A#2 2→3 Set b 11..16 deleted:x.2=null; Set b 11..16 struck:x.2=null" },
                room.Committed);
        }

        // Gap left after PR #229: Link dropped only tabs and line breaks from a pasted address, so
        // another C0 control character or DEL inside it was stored, and the Markdown link it wrote
        // did not read back as itself. Fails if Link keeps any C0 control character or DEL.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_drops_every_control_character_from_the_address()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link("https://example.test/a\u0001b\u001Fc\u007Fd\u000Be"));

            Assert.Equal("", seat.Status);
            Assert.Equal("1..7 -; 7..10 https://example.test/abcde; 10..16 -", room.Runs(SpecTable.Link));
        }

        // PR #249 review (thread at StatusTests.cs:150): only C0 and DEL go (SpecTable.NoControls); a C1 control such
        // as U+0085 (NEL) inside the address is kept. Fails if Link strips C1 too.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_keeps_a_C1_control_character_in_the_address()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link("https://example.test/a\u0085b"));

            Assert.Equal("", seat.Status);
            Assert.Equal("1..7 -; 7..10 https://example.test/a\u0085b; 10..16 -", room.Runs(SpecTable.Link));
        }

        // Link stores the address without the ASCII white space around it, the
        // string SafeLink checks. Fails if Link stores the address as typed.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_stores_the_address_without_the_white_space_around_it()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link(" \thttps://example.test \n"));

            Assert.Equal("", seat.Status);
            Assert.Equal("1..7 -; 7..10 https://example.test; 10..16 -", room.Runs(SpecTable.Link));
        }

        // PR #229 review (round 4): a link holding a line break split the Markdown link and refused every later Edit.
        // Link drops tabs and line breaks inside the address, as a browser's URL parser and the HTML reader do. Fails
        // if Link stores one.
        [Fact]
        [Trait("Priority", "P1")]
        public void Link_drops_tabs_and_line_breaks_inside_the_address()
        {
            var room = new Room(Seed);
            var seat = room.At("A");

            room.Selects("A", 7, 10);
            seat.Execute(Commands.Link("https://exa\nmple.\r\ntest/\ta"));

            Assert.Equal("", seat.Status);
            Assert.Equal("1..7 -; 7..10 https://example.test/a; 10..16 -", room.Runs(SpecTable.Link));
        }
    }
}
