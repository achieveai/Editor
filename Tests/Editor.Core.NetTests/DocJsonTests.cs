namespace Editor.Core.NetTests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Tests.Shared;
    using Xunit;

    // Step 7: DocJson reads back exactly what DocDump writes and nothing else, a Read in
    // json is that dump, and a seat's new ids skip the ones the document it starts from holds.
    public class DocJsonTests
    {
        private const string Seed = "Hello big world";

        // The dump golden: Write, Read, Write gives the same text, and another writer's
        // whitespace and escapes read as the same document. Fails if DocDump escapes otherwise (a
        // control character as anything but lower-case \u00XX, a character past ASCII escaped),
        // orders flows, runs or props otherwise, or writes the hidden first break otherwise; or if
        // DocJson undoes an escape wrongly (\b and \f swapped, upper-case hex read as other
        // digits), drops a flow, a prop or an object's type, or refuses whitespace JSON allows.
        [Fact]
        [Trait("Priority", "P1")]
        public void G5_writes_reads_and_writes_back_the_same_text()
        {
            Assert.Null(Goldens.CheckG5());
        }

        // DocJson takes a dump or nothing: each row is the golden dump with one thing changed (find made
        // replace), or with find null no dump at all, and Read throws a FormatException; its text is
        // not pinned. A row fails if Read takes that text, or throws another type, such as .NET's
        // index out of range at the end of the text.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("keys out of order", "{\"object\":\"A.1\",\"type\":\"note\"", "{\"type\":\"note\",\"object\":\"A.1\"")]
        [InlineData("a run that is no text, break or object", "{\"text\":\"one\"}", "{\"txt\":\"one\"}")]
        [InlineData("a break other than 1", "{\"break\":1}", "{\"break\":2}")]
        [InlineData("a run of no text", "{\"text\":\"one\"}", "{\"text\":\"\"}")]
        [InlineData("props with no key", ",\"props\":{\"bold\":\"1\"}", ",\"props\":{}")]
        [InlineData("a key twice", "{\"bold\":\"1\"}", "{\"bold\":\"1\",\"bold\":\"1\"}")]
        [InlineData("a path twice", "\"path\":\"b/A.1\"", "\"path\":\"b\"")]
        [InlineData("no flow b", "\"path\":\"b\",", "\"path\":\"c\",")]
        [InlineData("text after the end", "\n]}", "\n]}x")]
        [InlineData("cut short", "\n]}", "\n]")]
        [InlineData("a raw control character", "\"text\":\"one\"", "\"text\":\"o\tne\"")]
        [InlineData("an escape JSON has not", "\"text\":\"one\"", "\"text\":\"o\\qne\"")]
        [InlineData("a short \\u", "\"text\":\"one\"", "\"text\":\"o\\u06e\"")]
        [InlineData("a flow a note owns with no first break (its first character was lost)", "  {\"break\":1},\n  {\"text\":\"q", "  {\"text\":\"q")]
        [InlineData("an object id twice (one island)", "{\"text\":\"gone\"", "{\"object\":\"A.1\",\"type\":\"note\"},{\"text\":\"gone\"")]
        [InlineData("an escaped tab in body text (M1 makes it a space)", "\"text\":\"one\"", "\"text\":\"o\\tne\"")]
        [InlineData("an escaped control character in body text", "\"text\":\"one\"", "\"text\":\"o\\u0001ne\"")]
        [InlineData("a no-break space in body text (M1 makes it a space)", "\"text\":\"one\"", "\"text\":\"o\\u00a0ne\"")]
        [InlineData("no text", null, "")]
        [InlineData("white space only", null, " \r\n\t")]
        public void DocJson_refuses_what_is_not_a_dump(string why, string find, string replace)
        {
            var text = find == null ? replace : Goldens.G5Json.Replace(find, replace);

            Assert.False(text == Goldens.G5Json, why + ": the row changes nothing in G5's dump");
            Assert.Throws<FormatException>(() => DocJson.Read(text));
        }

        // PR #229 review round 4 (DocJson.cs:327, Html.cs:611, Html.cs:672): a loaded document is
        // installed only when Markdown can write it and read it back. Each row is a dump that loads
        // and takes a later Markdown Edit, and the same dump with one value broken, which is refused:
        // an equation's flow of only "xy" (its source is read after the first break, so it showed as
        // $y$), an image whose alt is "" (written as ![](...), read back with no alt, so every later
        // Edit was refused), and a link that holds a blank line (it split the Markdown link). Fails
        // if a broken dump loads, or the good one does not load or refuses the Edit.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData("equation", "{\"object\":\"A.1\",\"type\":\"math\"}", ",{\"path\":\"b/A.1\",\"runs\":[{\"break\":1},{\"text\":\"xy\"}]}", "Hello $xy$ end", "[{\"break\":1},{\"text\":\"xy\"}", "[{\"text\":\"xy\"}")]
        [InlineData("image alt", "{\"object\":\"A.1\",\"type\":\"image\",\"props\":{\"alt\":\"pic\",\"src\":\"a.png\"}}", "", "Hello ![pic](a.png) end", "\"alt\":\"pic\"", "\"alt\":\"\"")]
        [InlineData("link", "{\"text\":\"site\",\"props\":{\"link\":\"https://e.com/ab\"}}", "", "Hello [site](https://e.com/ab) end", "e.com/ab", "e.com/a\\n\\nb")]
        [InlineData("link with a control character", "{\"text\":\"site\",\"props\":{\"link\":\"https://e.com/ab\"}}", "", "Hello [site](https://e.com/ab) end", "e.com/ab", "e.com/a\\u0001b")]
        [InlineData("link with DEL", "{\"text\":\"site\",\"props\":{\"link\":\"https://e.com/ab\"}}", "", "Hello [site](https://e.com/ab) end", "e.com/ab", "e.com/a\\u007fb")]
        public void A_loaded_value_Markdown_cannot_read_back_is_refused_and_a_good_one_takes_a_later_Edit(string why, string run, string flow, string markdown, string find, string replace)
        {
            var good = "{\"flows\":[{\"path\":\"b\",\"runs\":[{\"break\":1},{\"text\":\"Hello \"}," + run + ",{\"text\":\" end\"}]}" + flow + "]}";
            var bad = good.Replace(find, replace);
            Assert.NotEqual(good, bad);

            var seat = new Sync.Session("A", "user-A", DocJson.Read(good), 1, SpecTable.Standard());
            Assert.Equal(markdown, seat.Read(Markdown.Format).Text);
            Assert.Null(seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("end", "fin") }).Error);
            Assert.Equal(markdown.Replace("end", "fin"), seat.Read(Markdown.Format).Text);
            Assert.True(Throws(bad), why + ": the broken dump loads");
        }

        // Gap left after PR #229: DocJson refused a bad alt and a bad link but loaded any image
        // width, which Commands.Prop and the server never take. Fails if a width that is not a
        // whole number from 1 to 2000 (SpecTable.SafeWidth) loads, or a good one does not.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_loaded_image_width_that_is_not_a_whole_number_from_1_to_2000_is_refused()
        {
            var dump = "{\"flows\":[{\"path\":\"b\",\"runs\":[{\"break\":1},{\"object\":\"A.1\",\"type\":\"image\",\"props\":{\"src\":\"a.png\",\"width\":\"120\"}}]}]}";
            Assert.Equal("120", DocJson.Read(dump).Open(Doc.Body).Items[1].Props.Get("width"));
            Assert.False(Throws(dump.Replace("\"120\"", "\"2000\"")), "2000 is refused");
            Assert.False(Throws(dump.Replace("\"120\"", "\"1\"")), "1 is refused");

            foreach (var width in new[] { "0", "0120", "2001", "12px", "", "1.5", "-1" })
            {
                Assert.True(Throws(dump.Replace("\"120\"", "\"" + width + "\"")), "width " + width + " loads");
            }
        }

        // PR #249 review (thread at SpecTable.cs:128): a link with a control character was refused by building the link
        // without it first (SpecTable.NoControls), one character at a time, so a long address copied its prefix once per
        // character: square work before the refusal (a snapshot load here; a server submit the same way). The refusal
        // now reads up to the first control (SpecTable.FirstControl) and copies nothing. Measured in bytes this thread
        // allocates, not in time: a 20,000-unit address took about 400 MB before, and must now take less than 1 MB beyond
        // what the dump's own parse makes. Fails if the refusal copies the address per character, or the link loads.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_long_link_with_an_early_control_character_is_refused_without_copying_it()
        {
            var address = "https://e.com/\\u0001" + new string('a', 20000);
            var dump = "{\"flows\":[{\"path\":\"b\",\"runs\":[{\"break\":1},{\"text\":\"site\",\"props\":{\"link\":\"" + address + "\"}}]}]}";
            var clean = dump.Replace("\\u0001", "", StringComparison.Ordinal);
            Assert.False(Throws(clean), "the same link without the control loads");
            var parse = Allocated(() => Throws(clean));

            var refused = false;
            var spent = Allocated(() => refused = Throws(dump));

            Assert.True(refused, "the link with a control loads");
            Assert.True(spent < parse + 1_000_000, "the refusal allocated " + spent.ToString(CultureInfo.InvariantCulture) + " bytes, the parse alone " + parse.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(14, SpecTable.FirstControl("https://e.com/\u0001" + new string('a', 20000)));
            Assert.Equal(-1, SpecTable.FirstControl("https://e.com/a\u0085b"));
        }

        private static long Allocated(Action run)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            run();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static bool Throws(string dump)
        {
            try
            {
                DocJson.Read(dump);
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        // PR #229 review: DocJson refuses a tab in text Markdown writes (above), but a locked raw
        // block keeps its file bytes, a tab too, and its flow loads back. Fails if the
        // load refuses that flow or changes it.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_raw_block_keeps_its_tab_through_a_dump()
        {
            var seat = new Sync.Session("D", "user-D", new Doc(), 0, SpecTable.Standard());
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", "\tcode\n\nNext\n") }).Error);
            var dump = DocDump.Write(seat.Doc);

            Assert.Contains("\\u0009code", dump);
            Assert.Equal(dump, DocDump.Write(DocJson.Read(dump)));
        }

        // PR #229 review (DocJson.cs:294): A presses Enter at the start of the shared top paragraph
        // (a new break at item 0), B types in the new empty line, A undoes its Enter (item 0 now a
        // hidden break, B's "x" the -1 line), and A types at that line's start, which goes ahead of
        // the hidden break: the body's first item is text. A new tab joins from the snapshot.
        // Fails if DocJson refuses a body that starts with text (the join throws), or moves items.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_tab_joins_after_an_undo_leaves_text_ahead_of_the_bodys_first_break()
        {
            var room = new Room("Top");
            room.Selects("A", 1, 1);
            room.At("A").Execute(Commands.Enter);
            room.Selects("B", 1, 1);
            room.At("B").Execute(Commands.Type("x"));
            room.At("A").Undo();
            room.Selects("A", 0, 0);
            room.At("A").Execute(Commands.Type("y"));
            room.AllRead("yx¶Top", 5);
            Assert.Equal("y", room.At("A").Doc.Open(Doc.Body).Items[0].Text);

            var c = room.Join("C");
            c.Select(Sel.Caret(Doc.Body, 1));
            c.Execute(Commands.Type("z"));
            room.AllRead("yzx¶Top", 6);
        }

        // A seat's new id skips every one the document it starts from holds, as an object's
        // id or inside a delete's key, and so does its next undo step's id. The seed holds note
        // A.1, a delete keyed A.2 and one keyed A.u.4: A's new note is A.3 (not A.2), and its undo
        // hides it under A.u.5. Fails if the ids start at the first number (the note's flow b/A.1
        // is taken), skip objects' ids only (A.2, a key's), or the undo steps skip none (A.u.1).
        [Fact]
        [Trait("Priority", "P0")]
        public void A_new_id_skips_the_ones_a_delete_key_or_an_object_already_holds()
        {
            var specs = SpecTable.Standard();
            var room = new Room(
                Seed,
                new InsertOp(Doc.Body, 16, new[] { Item.OfObject("A.1", "note", Props.Empty) }),
                new InsertOp(Doc.Body + "/A.1", 1, Item.Chars("old", Props.Empty)),
                new SetOp(Doc.Body, 7, 10, specs.HideKey("A.2"), SpecTable.On),
                new SetOp(Doc.Body, 10, 11, specs.HideKey("A.u.4"), SpecTable.On));
            var seat = room.At("A");

            room.Selects("A", 16, 16);
            seat.Execute(Commands.Object("note", "new"));
            Assert.Equal("A.3 live new; A.1 live old", room.Notes());
            seat.Undo();

            Assert.Equal(
                new[]
                {
                    "A#1 1→2 Insert b@16 \"{note A.3}\"; Insert b/A.3@1 \"new\"",
                    "A#2 2→3 Set b/A.3 1..4 deleted:A.u.5=1 under; Set b 16..17 deleted:A.u.5=1 under",
                },
                room.Committed);
        }

        // PR #229 review (Ids.cs:23, Session.cs:710): Ids made a ten-digit id, which a seat that
        // restores the dump does not read back (nine digits at most), so it could make that id
        // again. Generation stops at the restore's bound, Ids.Max: a seat restored on a document
        // that holds A.999999999 refuses a new id and changes nothing. Fails if Next makes
        // A.1000000000, or the refused command still changes the document. Round 3 (Ids.cs:31):
        // the command is refused as other commands are, with a Status line, not a throw out of
        // Execute.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_seat_makes_no_id_past_the_nine_digits_a_restore_reads_back()
        {
            var ids = new Ids("A", Ids.Max - 1);
            Assert.Equal("A." + Ids.Max.ToString(), ids.Next());
            Assert.Throws<InvalidOperationException>(() => ids.Next());
            Assert.Equal(1, ids.Refused);

            var c = Restored(new InsertOp(Doc.Body, 16, new[] { Item.OfObject("A." + Ids.Max.ToString(), "note", Props.Empty) }));
            var before = DocDump.Write(c.Doc);
            c.Select(Sel.Caret(Doc.Body, 3));
            c.Execute(Commands.Object("note", "new"));
            Assert.Equal(Sync.Session.NoIds, c.Status);
            Assert.Equal(before, DocDump.Write(c.Doc));
            Assert.True(c.Selection.SameAs(Sel.Caret(Doc.Body, 3)));
            Assert.Null(c.InFlight);
            Assert.Equal(0, c.UndoDepth);
        }

        // PR #229 review round 3 (Ids.cs:31): running out of ids threw out of every user action.
        // Each entry that can make an id refuses instead and changes nothing: a command whose ids
        // run out part way (a table needs one id per row and column), typed text read back and
        // a typed command once the undo-step counter (A.u.n) is spent, and an Edit, which names
        // its own error. A throw that is not running out still reaches the caller. Fails if any
        // of them throws, applies an op, sends a batch, or swallows the other throw.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_seat_out_of_ids_refuses_each_action_and_changes_nothing()
        {
            var table = Restored(new InsertOp(Doc.Body, 16, new[] { Item.OfObject("A." + (Ids.Max - 2).ToString(), "note", Props.Empty) }));
            var before = DocDump.Write(table.Doc);
            table.Select(Sel.Caret(Doc.Body, 3));
            table.Execute(Commands.Table(2, 2));
            Assert.Equal(Sync.Session.NoIds, table.Status);
            Assert.Equal(before, DocDump.Write(table.Doc));
            Assert.Null(table.InFlight);

            var steps = Restored(new SetOp(Doc.Body, 1, 2, "deleted:A.u." + Ids.Max.ToString(), SpecTable.On));
            before = DocDump.Write(steps.Doc);
            steps.Select(Sel.Caret(Doc.Body, 3));
            steps.Execute(Commands.Type("x"), Sync.Origins.Typed);
            Assert.Equal(Sync.Session.NoIds, steps.Status);
            steps.Status = "";
            steps.ReadBack(Doc.Body, 1, "Hexllo big world", 3);
            Assert.Equal(Sync.Session.NoIds, steps.Status);
            Assert.Equal(before, DocDump.Write(steps.Doc));
            Assert.Null(steps.InFlight);

            var edit = Restored(new InsertOp(Doc.Body, 16, new[] { Item.OfObject("A." + Ids.Max.ToString(), "note", Props.Empty) }));
            before = DocDump.Write(edit.Doc);
            var result = edit.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("big ", "") });
            Assert.Equal(EditResult.NoIds, result.Error);
            Assert.NotEqual("", result.Reason);
            Assert.Empty(result.Changed);
            Assert.Equal(before, DocDump.Write(edit.Doc));
            Assert.Null(edit.InFlight);

            Assert.Throws<ArgumentException>(() => edit.Execute((doc, sel, marks, specs, ids) => throw new ArgumentException("not ids")));
        }

        // Seat A opened on the room's document with more in it, as a restore does: its counters
        // go on past the highest ids the document holds.
        private static Sync.Session Restored(params Op[] more)
        {
            var room = new Room(Seed, more);
            return new Sync.Session("A", "user-A", DocJson.Read(DocDump.Write(room.At("B").Doc)), 1, SpecTable.Standard());
        }

        // A Read in json is the whole document as DocDump writes it, notes' flows too, which
        // DocJson reads back; an Edit takes no json and sends nothing. Fails if a json Read writes
        // the body as Markdown or leaves a flow out, or if Edit plans text edits over a dump.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_json_Read_is_the_dump_and_an_Edit_takes_no_json()
        {
            var room = new Room(
                Seed,
                new InsertOp(Doc.Body, 16, new[] { Item.OfObject("A.1", "note", Props.Empty) }),
                new InsertOp(Doc.Body + "/A.1", 1, Item.Chars("old", Props.Empty)));
            var seat = room.At("B");

            var read = seat.Read(DocJson.Format);

            Assert.Equal(DocDump.Write(seat.Doc), read.Text);
            Assert.Contains("\"path\":\"b/A.1\"", read.Text);
            Assert.Equal(read.Text, DocDump.Write(DocJson.Read(read.Text)));
            Assert.Throws<NotSupportedException>(() => seat.Edit(DocJson.Format, new List<FindReplace> { new FindReplace("Hello", "Hi") }));
            Assert.Empty(room.Committed);
        }
    }
}
