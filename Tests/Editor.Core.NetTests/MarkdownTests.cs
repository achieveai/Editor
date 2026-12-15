namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using Xunit;

    // Contract "Markdown is the seat's text": the writer writes each visible paragraph as a block,
    // maps each written item to its model offset, and writes what a reader of CommonMark sees;
    // the reader reads it back as the same items.
    public class MarkdownTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // One paragraph of words and $ amounts, written at 30,000 and 60,000 characters: the larger allocates under three
        // times the smaller (twice for a cost that grows with the length, four times for its square). PR #249 review
        // round 3 (thread at MarkdownTests.cs:41): two sizes, not a time limit at one. Fails if the writer builds the
        // paragraph's text or its Markdown by adding to a string, or escapes each $ by scanning the rest of the line.
        [Fact]
        [Trait("Priority", "P1")]
        public void One_long_paragraph_writes_without_copying_the_line_per_character()
        {
            Doc Paragraph(int length)
            {
                var units = new List<Item>();
                while (units.Count < length)
                {
                    foreach (var c in "word $5 a_b ") units.Add(Item.OfChar(c.ToString(), Props.Empty));
                }

                var made = new Doc();
                new InsertOp(Doc.Body, 0, units.ToArray()).Apply(made, Specs, null);
                return made;
            }

            long Cost(Doc paragraph)
            {
                var before = System.GC.GetAllocatedBytesForCurrentThread();
                Markdown.Write(paragraph.Open(Doc.Body), Specs, paragraph);
                return System.GC.GetAllocatedBytesForCurrentThread() - before;
            }

            Cost(Paragraph(1200));
            var small = Cost(Paragraph(30000));
            var doc = Paragraph(60000);
            var big = Cost(doc);
            Assert.True(big < 3 * small, "Write allocated " + small.ToString() + " then " + big.ToString() + " bytes");

            // Round 4 (thread at MarkdownTests.cs:52): a rescan reads and allocates nothing, so the ratio cannot see it.
            // Dollars counts the units it reads back for a closing $ (Written.Scanned): each once, from the line's last
            // unit down to just after its first $ (at 5 of 60,000; round 5). A rescan per $ reads about 10,000 times that.
            var dollars = Paragraph(60000);
            var scanned = Markdown.Write(dollars.Open(Doc.Body), Specs, dollars);
            Assert.Equal(60000 - 1 - 5, scanned.Scanned);

            var written = Markdown.Write(doc.Open(Doc.Body), Specs, doc);
            // The new document's own empty paragraph follows (<br>).
            Assert.Equal(60000 + "\n\n<br>".Length, written.Text.Length);
            Assert.StartsWith("word $5 a_b word $5 a_b", written.Text, System.StringComparison.Ordinal);
            Assert.EndsWith("word $5 a_b \n\n<br>", written.Text, System.StringComparison.Ordinal);
        }

        // PR #249 review (thread at Markdown.cs:1104): bold closes before the spaces that end it, and a run of
        // more than 256 of them reached back past the writer's short tail, which joined the whole line so far each
        // time. Two hundred bold runs of "a" and 300 spaces, each followed by a plain "b": the exact text, and the
        // units copied back (Written.Joined) bounded by the text's length (61,200), not the square of it (1,020,096
        // before the fix).
        // Fails if a closure joins the line, or the markers move.
        [Fact]
        [Trait("Priority", "P1")]
        public void Bold_that_closes_before_long_runs_of_spaces_writes_without_copying_the_line_back()
        {
            var bold = Props.Empty.With(SpecTable.Bold, SpecTable.On);
            var items = new List<Item>();
            var run = new string(' ', 300);
            var expected = "";
            for (var k = 0; k < 200; k++)
            {
                items.Add(Item.OfChar("a", bold));
                foreach (var c in run) items.Add(Item.OfChar(c.ToString(), bold));
                items.Add(Item.OfChar("b", Props.Empty));
                expected += "**a**" + run + "b";
            }

            var doc = new Doc();
            new InsertOp(Doc.Body, 1, items.ToArray()).Apply(doc, Specs, null);
            var written = Markdown.Write(doc.Open(Doc.Body), Specs, doc);

            Assert.Equal(expected, written.Text);
            Assert.True(written.Joined <= written.Text.Length, "the writer copied " + written.Joined.ToString() + " units back");
        }

        // The sample is "Hello big world": its break is item 0, "big"
        // items 7 to 9. Fails if the writer:
        // - writes or maps a hidden item, or maps a ** marker (the sample, bold and hidden rows);
        // - writes an empty paragraph as nothing, or joins A, empty and B into two blocks;
        // - stops escaping \ or *, or a # or < at the start of a line (escapes row);
        // - writes text that does not read back as the same items (every row).
        [Fact]
        [Trait("Priority", "P0")]
        public void The_writer_writes_each_visible_paragraph_as_a_block_and_maps_each_written_item_to_its_model_offset()
        {
            var sample = Paragraph("Hello big world");
            Writes(sample, "Hello big world", "\nHello big world", "0 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15", "0");

            new SetOp(Doc.Body, 7, 10, SpecTable.Bold, SpecTable.On).Apply(sample, Specs, null);
            Writes(sample, "Hello **big** world", "\nHello big world", "0 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15", "0");

            new SetOp(Doc.Body, 7, 11, Specs.HideKey("t.1"), SpecTable.On).Apply(sample, Specs, null);
            Writes(sample, "Hello world", "\nHello world", "0 1 2 3 4 5 6 11 12 13 14 15", "0");

            Writes(new Doc(), "<br>", "\n", "0", "0");

            var blank = Paragraph("A");
            new InsertOp(Doc.Body, 2, new[] { Item.OfBreak(Props.Empty), Item.OfBreak(Props.Empty) }).Apply(blank, Specs, null);
            new InsertOp(Doc.Body, 4, Item.Chars("B", Props.Empty)).Apply(blank, Specs, null);
            Writes(blank, "A\n\n<br>\n\nB", "\nA\n\nB", "0 1 2 3 4", "0 2 3");

            var escapes = Paragraph("#a<b*c\\d");
            new InsertOp(Doc.Body, 9, new[] { Item.OfBreak(Props.Empty) }).Apply(escapes, Specs, null);
            new InsertOp(Doc.Body, 10, Item.Chars("<x#", Props.Empty)).Apply(escapes, Specs, null);
            Writes(escapes, "\\#a<b\\*c\\\\d\n\n\\<x#", "\n#a<b*c\\d\n<x#", "0 1 2 3 4 5 6 7 8 9 10 11 12", "0 9");
        }

        // A defect: every backslash was an escape, so "ab\ world" lost its backslash.
        // Fails if Markdown.Width treats a backslash before a letter, a space or the end as an escape.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_backslash_escapes_only_punctuation_and_is_itself_before_anything_else()
        {
            Assert.Equal("\nab\\ world", Reconcile.Content(Markdown.Read("ab\\ world").Items));
            Assert.Equal("\na\\b end\\", Reconcile.Content(Markdown.Read("a\\b end\\").Items));
            Assert.Equal("\n*\\#<!~", Reconcile.Content(Markdown.Read("\\*\\\\\\#\\<\\!\\~").Items));

            // An escaped star is no bold marker.
            var items = Markdown.Read("\\**a**").Items;
            Assert.Equal("\n**a**", Reconcile.Content(items));
            Assert.All(items, item => Assert.Null(item.Props.Get(SpecTable.Bold)));
        }

        // The Markdown round trip, 200 seeds: random bodies of the characters Markdown marks
        // (* # \ < and spaces) and letters, breaks and empty paragraphs, bold runs, hidden and
        // struck items. Each written item reads back as the view item it maps to: the same
        // break, or the same character with the same bold. Every view item not hidden is
        // written. Fails if the writer leaves out an escape or a ** marker, writes or maps a
        // hidden item, leaves out a struck one, or maps an item to the wrong offset.
        [Fact]
        [Trait("Priority", "P1")]
        public void Every_written_item_reads_back_as_the_view_item_it_maps_to()
        {
            const string units = "*#\\< ab";
            for (var seed = 1; seed <= 200; seed++)
            {
                // Small seeds start xorshift with few bits set, so their first numbers are alike: skip those.
                var rng = new Rng(seed);
                for (var i = 0; i < 8; i++) rng.Next(2);

                var doc = new Doc();
                var flow = doc.Open(Doc.Body);
                for (var count = rng.Next(16); count > 0; count--)
                {
                    var props = rng.Next(3) == 0 ? Props.Empty.With(SpecTable.Bold, SpecTable.On) : Props.Empty;
                    var hide = Specs.HideKey("x." + flow.Items.Count);
                    var look = rng.Next(8);
                    if (look == 0) props = props.With(hide, SpecTable.On);
                    if (look == 1) props = props.With(hide, SpecTable.On).With(Specs.PartnerOf(hide), SpecTable.On);
                    var roll = rng.Next(units.Length + 2);
                    var item = roll < 2 ? Item.OfBreak(props) : Item.OfChar(units.Substring(roll - 2, 1), props);
                    new InsertOp(Doc.Body, flow.Items.Count, new[] { item }).Apply(doc, Specs, null);
                    flow = doc.Open(Doc.Body);
                }

                var written = Markdown.Write(flow, Specs);
                var read = Markdown.Read(written.Text).Items;
                var label = "seed " + seed + ", text \"" + written.Text + "\"";
                Assert.True(read.Count == written.Map.Count, label + ": " + read.Count + " items read, " + written.Map.Count + " written");

                var shown = new List<int>();
                for (var i = 0; i < flow.Items.Count; i++)
                {
                    if (!Specs.IsHidden(flow.Items[i].Props)) shown.Add(i);
                }

                Assert.True(Joined(shown) == Joined(written.Map), label + ": shown " + Joined(shown) + ", written " + Joined(written.Map));
                for (var k = 0; k < read.Count; k++)
                {
                    // A bold space at a run's edge is written outside its markers, so it reads back plain.
                    // One between two bold letters, none of them struck, is inside the run and stays bold
                    // (PR #229 review: MarkdownTests.cs:118).
                    var view = flow.Items[written.Map[k]];
                    var bold = read[k].Props.Get(SpecTable.Bold) != null;
                    var inside = k > 0 && k + 1 < read.Count && BoldLetter(view, " ") && BoldLetter(flow.Items[written.Map[k - 1]], null) && BoldLetter(flow.Items[written.Map[k + 1]], null);
                    var same = view.Kind == read[k].Kind && (view.Kind == ItemKind.Break
                        || (view.Text == read[k].Text && ((view.Props.Get(SpecTable.Bold) != null) == bold || (view.Text == " " && !bold && !inside))));
                    Assert.True(same, label + ": item " + k + " reads back unlike view item " + written.Map[k]);
                }
            }
        }

        // With item 0 a hidden break, Write threw, so no seat could Read or
        // Edit the body. Commands.Hide keeps item 0 visible today; slice 3's Move makes it
        // reachable. As in ParaText, the text ahead of the first visible break is block 1, at -1.
        // Fails if Write throws on a hidden first break or writes or maps that text wrong, if the
        // round-trip guard of TextEdit.Plan refuses it, or if text added at the start of block 1
        // lands anywhere but ahead of the first visible break.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_hidden_first_break_writes_the_text_ahead_of_the_first_visible_break_as_block_1()
        {
            var doc = Paragraph("Hello");
            new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 7, Item.Chars("big", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            Writes(doc, "Hello\n\nbig", "\nHello\nbig", "-1 1 2 3 4 5 6 7 8 9", "-1 6");

            var seat = new Session("L", "user-L", doc, 0, Specs);
            var edit = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("Hello", "Oh Hello") });
            Assert.Null(edit.Error);
            Assert.Equal(new List<int> { 1 }, edit.Changed);
            Writes(seat.Doc, "Oh Hello\n\nbig", "\nOh Hello\nbig", "-1 0 1 2 4 5 6 7 8 9 10 11 12", "-1 9");

            // With nothing ahead of the first visible
            // break there is no block there (an undo of Enter above the first paragraph leaves
            // this), so the text is block 1. The reader reads back what was written, so the
            // round-trip guard lets an Edit of the document through.
            var empty = new Doc();
            new InsertOp(Doc.Body, 1, new[] { Item.OfBreak(Props.Empty) }).Apply(empty, Specs, null);
            new InsertOp(Doc.Body, 2, Item.Chars("big", Props.Empty)).Apply(empty, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(empty, Specs, null);
            Writes(empty, "big", "\nbig", "1 2 3 4", "1");

            var lone = new Session("L", "user-L", empty, 0, Specs);
            Assert.Equal("big", lone.Read(Markdown.Format).Text);
            var fill = lone.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("big", "bigger") });
            Assert.Null(fill.Error);
            Assert.Equal(new List<int> { 1 }, fill.Changed);
            Writes(lone.Doc, "bigger", "\nbigger", "1 2 3 4 5 6 7", "1");
        }

        // Block 1 ahead of a hidden first break has no break of its own (-1),
        // so an Edit that changed its paragraph type made a Set at -1. Now the whole call is
        // refused: nothing applied or sent, and no id used. A text edit in that block still goes
        // through (the fact above), and so does a heading on block 2, which has its own break.
        // Fails if the type check of TextEdit.Plan is dropped (a Set at -1), comes after the ops
        // are made (pair 1 uses id L.1), or refuses a type change of a block with its own break.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_type_change_of_block_1_ahead_of_a_hidden_first_break_is_refused()
        {
            var doc = Paragraph("Hello");
            new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 7, Item.Chars("big", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            var seat = new Session("L", "user-L", doc, 0, Specs);
            var sent = 0;
            seat.Outgoing += batch => sent++;

            var refused = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("big", "bi"), new FindReplace("Hello", "# Hello") });
            Assert.Equal("type_fixed", refused.Error);
            Assert.Equal(2, refused.Pair);
            Assert.Equal(new List<int> { 1 }, refused.Blocks);
            Assert.Equal("block 1 has no paragraph break of its own; its type cannot change", refused.Reason);
            Assert.Empty(refused.Changed);
            Assert.Equal(0, sent);
            Assert.Equal(0, seat.UndoDepth);
            Writes(seat.Doc, "Hello\n\nbig", "\nHello\nbig", "-1 1 2 3 4 5 6 7 8 9", "-1 6");

            var two = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("big", "# bi") });
            Assert.Null(two.Error);
            Assert.Equal(1, sent);
            Writes(seat.Doc, "Hello\n\n# bi", "\nHello\nbi", "-1 1 2 3 4 5 6 7 8", "-1 6");
            Assert.Equal("1", seat.Doc.Open(Doc.Body).Items[6].Props.Get(SpecTable.Heading));
            Assert.NotNull(seat.Doc.Open(Doc.Body).Items[9].Props.Get(Specs.HideKey("L.1")));
        }

        // The line ahead of a hidden first break has its shape on that break: a
        // bullet heading there writes as "- # X". The reader reads it back, so the round-trip
        // guard lets an Edit of its text through, and the shape stays. Fails if the writer reads
        // no shape for that line ("X" with no markers).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_heading_on_the_line_ahead_of_a_hidden_first_break_writes_as_a_heading_and_an_Edit_keeps_it()
        {
            var doc = Paragraph("X");
            new InsertOp(Doc.Body, 2, new[] { Item.OfBreak(Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 3, Item.Chars("Hello big world", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 2, SpecTable.Heading, "1").Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 2, SpecTable.List, "bullet").Apply(doc, Specs, null);
            Writes(doc, "- # X\n\nHello big world", "\nX\nHello big world", "-1 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17", "-1 2");

            var seat = new Session("L", "user-L", doc, 0, Specs);
            var edit = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("X", "Y") });
            Assert.Null(edit.Error);
            Assert.Equal(new List<int> { 1 }, edit.Changed);
            Assert.Equal("- # Y\n\nHello big world", seat.Read(Markdown.Format).Text);
        }

        // A heading is one line of 1 to 6 #, then a space or the
        // line's end, and its level is on its break. Fails if the writer drops or miscounts the #,
        // writes an empty heading as "### " or leaves a paragraph that starts with "# " unescaped
        // (it would read back as a heading); or if the reader takes 7 #, "#nospace" or an escaped
        // # as a heading, takes a bare # for a paragraph, lets a heading line join the paragraph
        // line above it or the one below, or joins two lines of one paragraph without a space
        // (coverage review, mutant CV-Rs).
        [Fact]
        [Trait("Priority", "P0")]
        public void A_heading_is_a_line_of_1_to_6_hashes_and_its_level_is_on_its_break()
        {
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.Heading, "1").Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars("a", Props.Empty)).Apply(doc, Specs, null);
            Block(doc, "2", "b");
            Block(doc, "3", "c");
            Block(doc, "4", "d");
            Block(doc, "5", "e");
            Block(doc, "6", "f");
            Block(doc, "3", "");
            Block(doc, null, "# x");
            Block(doc, null, "####### g");
            var text = "# a\n\n## b\n\n### c\n\n#### d\n\n##### e\n\n###### f\n\n###\n\n\\# x\n\n\\####### g";
            Writes(doc, text, "\na\nb\nc\nd\ne\nf\n\n# x\n####### g", "0 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 21 22 23 24 25 26", "0 2 4 6 8 10 12 13 17");
            Assert.Equal("1:a|2:b|3:c|4:d|5:e|6:f|3:|p:# x|p:####### g", Levels(text));

            // Lines the writer never writes but an AI may.
            Assert.Equal("p:####### g|p:#nospace|1:|1:|p:para line|1:H|p:more", Levels("####### g\n\n#nospace\n\n#\n\n# \n\npara\nline\n# H\nmore"));
        }

        // Slice 3 step 3, a round-trip guard: the first block is
        // an empty heading 1 (raw ops). An Edit that fills it puts the text in the heading block
        // and leaves the next block as it was, and a Read gives the heading back. Fails if an
        // empty heading's block is lost on the way: the text lands in the next block, or reads
        // back as a paragraph.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_empty_heading_1_first_takes_the_text_an_Edit_gives_it_and_reads_back_as_a_heading()
        {
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.Heading, "1").Apply(doc, Specs, null);
            Block(doc, null, "Body");
            var seat = new Session("L", "user-L", doc, 0, Specs);
            Assert.Equal("#\n\nBody", seat.Read(Markdown.Format).Text);

            var edit = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("#", "# Title") });
            Assert.Null(edit.Error);
            Assert.Equal("# Title\n\nBody", seat.Read(Markdown.Format).Text);
            Writes(seat.Doc, "# Title\n\nBody", "\nTitle\nBody", "0 1 2 3 4 5 6 7 8 9 10", "0 6");
            Assert.Equal("1", seat.Doc.Open(Doc.Body).Items[0].Props.Get(SpecTable.Heading));
            Assert.Null(seat.Doc.Open(Doc.Body).Items[6].Props.Get(SpecTable.Heading));
        }

        // The HTML golden document as Markdown. Fails if a heading, list, level,
        // quote or link marker is written or read otherwise, if a loss line is dropped, doubled
        // or names the wrong block, if struck text is left out or hidden text written, or if the
        // read document does not write the same text.
        [Fact]
        [Trait("Priority", "P1")]
        public void G2_the_G1_document_writes_as_its_own_Markdown_and_reads_back_exactly()
        {
            var fault = Goldens.CheckG2();
            Assert.True(fault == null, fault);
        }

        // The object goldens and the reader side of SafeImage
        // (Goldens.CheckObjects), and the ops an Edit of another block makes: none in a flow an
        // object owns, so a left-out object stays as it was. An Edit of an equation's $x$ to $y$
        // makes ops only in the equation's flow. Fails if the left-out object rule, the $ escape rule, the fence,
        // the image form or a loss line changes, if the reader keeps an unsafe src, reads $5 or an
        // inline $$x$$ as an equation or $$x$$ on a line of its own as anything but a Display one, if a read object's source or props differ, or if an Edit touches
        // an object it did not change.
        [Fact]
        [Trait("Priority", "P1")]
        public void Objects_write_read_back_and_survive_an_Edit_elsewhere_untouched()
        {
            var fault = Goldens.CheckObjects();
            Assert.True(fault == null, fault);

            // PR #229 review (MarkdownTests.cs:307): the path check alone passed an Edit with no ops.
            // Each Edit makes ops, all in the body, and they turn the tail into end.
            var tail = new List<FindReplace> { new FindReplace("tail", "end") };
            for (var c = 0; c < Goldens.ObjectCases.Length; c += 4)
            {
                var doc = Goldens.ObjectDoc(Goldens.ObjectCases[c], Specs);
                var plan = TextEdit.Plan(doc.Open(Doc.Body), Specs, new Ids("T"), tail, Markdown.Instance, doc);
                Assert.Null(plan.Error);
                Assert.NotEmpty(plan.Ops);
                Assert.All(plan.Ops, op => Assert.Equal(Doc.Body, op.Path));
                foreach (var op in plan.Ops) op.Apply(doc, Specs, null);
                Assert.EndsWith("\n\nend", Markdown.Write(doc.Open(Doc.Body), Specs, doc).Text);
            }

            var g4 = Goldens.ObjectDoc("a {math x} 5", Specs);
            var source = TextEdit.Plan(g4.Open(Doc.Body), Specs, new Ids("T"), new List<FindReplace> { new FindReplace("$x$", "$y$") }, Markdown.Instance, g4);
            Assert.NotEmpty(source.Ops);
            Assert.All(source.Ops, op => Assert.Equal("b/O.3", op.Path));
        }

        // Step 6: lists with two spaces of indent per level past the first,
        // a quote, a heading after them, links with ( ) and \ in the address and bold inside, and
        // text that would read as a marker: a line-start - + or >, a line-start number and its
        // dot, [ and ]. The text reads back as the same document, which writes the same text.
        // The reader also takes lines the writer never writes: * and + bullets, any number, a
        // 6-space indent as level 4, a > with no space. Fails if Prefix drops or reorders a marker
        // or an indent; if Escaped stops escaping a line-start - + >, a number's dot, or [ ]; if
        // Url stops escaping ( ) or \; or if Markers reads a bullet, a number, a level or a quote
        // otherwise.
        [Fact]
        [Trait("Priority", "P1")]
        public void Lists_levels_quotes_and_links_write_their_markers_and_read_back_as_the_same_document()
        {
            var bullet = Props.Empty.With(SpecTable.List, "bullet");
            var number = Props.Empty.With(SpecTable.List, "number");
            var mail = Props.Empty.With(SpecTable.Link, "mailto:a@b.c");
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.List, "bullet").Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars("a", Props.Empty)).Apply(doc, Specs, null);
            Add(doc, bullet.With(SpecTable.Level, "2"), "b", Props.Empty);
            Add(doc, number.With(SpecTable.Level, "3"), "c", Props.Empty);
            Add(doc, bullet.With(SpecTable.Quote, SpecTable.On), "d", Props.Empty);
            Add(doc, number.With(SpecTable.Level, "2").With(SpecTable.Quote, SpecTable.On).With(SpecTable.Heading, "3"), "e", Props.Empty);
            Add(doc, Props.Empty, "g", Props.Empty.With(SpecTable.Link, "https://x.org/a_(b)\\c"));
            Add(doc, Props.Empty, "h", mail.With(SpecTable.Bold, SpecTable.On));
            Add(doc, null, "k", mail);
            Add(doc, Props.Empty, "- x", Props.Empty);
            Add(doc, Props.Empty, "+ y", Props.Empty);
            Add(doc, Props.Empty, "> z", Props.Empty);
            Add(doc, Props.Empty, "1. w", Props.Empty);
            Add(doc, Props.Empty, "  - v", Props.Empty);
            Add(doc, Props.Empty, "[q] a-b", Props.Empty);
            var text = "- a\n\n  - b\n\n    1. c\n\n> - d\n\n>   1. ### e\n\n[g](https://x.org/a_\\(b\\)\\\\c)\n\n[**h**k](mailto:a@b.c)\n\n"
                + "\\- x\n\n\\+ y\n\n\\> z\n\n1\\. w\n\n  \\- v\n\n\\[q\\] a-b";

            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Empty(written.Losses);
            var again = Goldens.Rebuild(Markdown.Read(text).Items, Specs);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(again));
            Assert.Equal(text, Markdown.Write(again.Open(Doc.Body), Specs).Text);

            // Lines the writer never writes but an AI may.
            Assert.Equal(
                "list=bullet:a|list=bullet:b|level=4,list=bullet:deep|list=number:ten|quote=1:q|:1.5 x|:-x",
                Shapes("* a\n\n+ b\n\n      - deep\n\n10. ten\n\n>q\n\n1.5 x\n\n-x"));
        }

        // List styles (PR #229): a numbered item's counter (1 a A i I) and suffix (. ) or none),
        // and levels to 9. Markdown writes "1)" for a ")" suffix and adds a comment for a style it
        // lacks; HTML writes an ol's type and, for a suffix but ".", its data-list. Both read back
        // as the same document, and a Word-style ol (a type, or a list-style-type) reads as its
        // counter with ".". A paragraph's own "2)" stays text.
        // Fails if a style or a level past 3 is dropped or misread by either format, if a comment
        // is written for a style Markdown has, or if a line-start "2)" is not escaped.
        [Fact]
        [Trait("Priority", "P0")]
        public void List_styles_and_nine_levels_write_and_read_back_in_Markdown_and_HTML()
        {
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.List, "a)").Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars("x", Props.Empty)).Apply(doc, Specs, null);
            Add(doc, Props.Empty.With(SpecTable.List, "a)"), "y", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.List, "I").With(SpecTable.Level, "2"), "z", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.List, "i."), "", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.List, "1)"), "w", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.List, "bullet").With(SpecTable.Level, "9"), "d", Props.Empty);
            Add(doc, Props.Empty, "2) text", Props.Empty);

            var text = "1) x <!-- list: a) -->\n\n1) y <!-- list: a) -->\n\n  1. z <!-- list: I -->\n\n1. <!-- list: i. -->\n\n1) w\n\n"
                + "                - d\n\n2\\) text";
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Empty(written.Losses);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(Markdown.Read(text).Items, Specs)));

            var html = new Html(AngleMarkup.Parse, Specs);
            var markup = html.Write(doc.Open(Doc.Body), Specs, doc).Text;
            Assert.Equal("<ol type=\"a\" data-list=\"a)\">\n<li>x</li>\n<li>y</li>\n<ol type=\"I\" data-list=\"I\">\n<li>z</li>\n</ol>\n</ol>\n<ol type=\"i\">\n<li></li>\n</ol>\n<ol data-list=\"1)\">\n<li>w</li>", markup.Substring(0, markup.IndexOf("\n<ul>")));
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(html.Read(markup).Items, Specs)));

            Assert.Equal("list=a.:p|list=I.:q|list=number:r", Shown(html.Read("<ol type=\"a\"><li>p</li></ol><ol style=\"list-style-type: upper-roman\"><li>q</li></ol><ol><li>r</li></ol>").Items));
        }

        // Legal numbering (the Multilevel List's 1. 1.1. 1.1.1.): Markdown writes each item "1." with a legal comment, HTML
        // an ol with data-list="legal"; both read back as the same document. Fails if either format drops legal, or HTML
        // writes it as a plain ol (it would read back as 1. a. i.).
        [Fact]
        [Trait("Priority", "P1")]
        public void Legal_numbering_writes_and_reads_back_in_Markdown_and_HTML()
        {
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.List, SpecTable.Legal).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars("Scope", Props.Empty)).Apply(doc, Specs, null);
            Add(doc, Props.Empty.With(SpecTable.List, SpecTable.Legal).With(SpecTable.Level, "2"), "Terms", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.List, SpecTable.Legal).With(SpecTable.Level, "3"), "Notice", Props.Empty);

            var text = "1. Scope <!-- list: legal -->\n\n  1. Terms <!-- list: legal -->\n\n    1. Notice <!-- list: legal -->";
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Empty(written.Losses);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(Markdown.Read(text).Items, Specs)));

            var html = new Html(AngleMarkup.Parse, Specs);
            var markup = html.Write(doc.Open(Doc.Body), Specs, doc).Text;
            Assert.StartsWith("<ol data-list=\"legal\">\n<li>Scope</li>\n<ol data-list=\"legal\">", markup);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(html.Read(markup).Items, Specs)));
        }

        // PR #284 review round 3 (thread at Commands.cs:653): a list that restarts right after one of its value writes a
        // comment line right above its first item (CommonMark ends a list at an HTML block, so any reader sees two lists)
        // and HTML two lists; both read the restart back. HTML marks none where the list above has another value.
        // Fails if either format drops the restart, so the two lists join on the next open.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_list_that_restarts_writes_a_comment_line_and_two_html_lists_and_reads_back()
        {
            var text = "1. A\n\n1. B\n\n<!-- list: restart -->\n1. C\n\n1. D";
            var doc = Goldens.Rebuild(Markdown.Read(text).Items, Specs);
            var flow = doc.Open(Doc.Body);
            Assert.Equal(SpecTable.On, flow.Items[ParaText.Head(flow, ParaText.Starts(flow, Specs)[2], Specs)].Props.Get(SpecTable.Restart));
            Assert.Equal(text, Markdown.Write(flow, Specs).Text);

            var html = new Html(AngleMarkup.Parse, Specs);
            var markup = html.Write(flow, Specs, doc).Text;
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(markup, "<ol>").Count);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(html.Read(markup).Items, Specs)));

            // PR #284 review round 5 (thread at Html.cs:779): an empty first item restarts its list as a full one does.
            var empty = Goldens.Rebuild(html.Read("<ol><li>A</li></ol><ol><li></li><li>C</li></ol>").Items, Specs);
            Assert.Equal("- on -", Restarts(empty));
            Assert.Equal("- on -", Restarts(Goldens.Rebuild(html.Read(html.Write(empty.Open(Doc.Body), Specs, empty).Text).Items, Specs)));
            // Round 6: so does one that holds only a br (Word's and Chrome's empty item).
            Assert.Equal("- on -", Restarts(Goldens.Rebuild(html.Read("<ol><li>A</li></ol><ol><li><br></li><li>C</li></ol>").Items, Specs)));

            var mixed = html.Read("<ul><li>A</li></ul><ol><li>C</li></ol>").Items;
            Assert.DoesNotContain(mixed, item => item.Props.Get(SpecTable.Restart) != null);
            Assert.Equal("- A\n\n1. C", Markdown.Write(Goldens.Rebuild(mixed, Specs).Open(Doc.Body), Specs).Text);
        }

        // Each paragraph's restart, "on" or "-", by spaces.
        private static string Restarts(Doc doc)
        {
            var flow = doc.Open(Doc.Body);
            var marks = new System.Collections.Generic.List<string>();
            foreach (var start in ParaText.Starts(flow, Specs)) marks.Add(flow.Items[ParaText.Head(flow, start, Specs)].Props.Get(SpecTable.Restart) != null ? "on" : "-");
            return string.Join(" ", marks);
        }

        // The styles gallery's Title and Subtitle: heading values Markdown writes as a # and a ## heading with a style
        // comment at the line's end (before a list's), and HTML as an h1 and a p of class title and subtitle; HTML reads
        // Word's MsoTitle and MsoSubtitle too. Heading 4 to 6 are #### to ######. A style comment on the other level, or
        // on a paragraph, stays text.
        // Fails if a title or subtitle is dropped or misread by either format, or if a comment that does not fit is read.
        [Fact]
        [Trait("Priority", "P0")]
        public void Title_and_subtitle_write_and_read_back_in_Markdown_and_HTML()
        {
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.Heading, SpecTable.Title).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars("Report", Props.Empty)).Apply(doc, Specs, null);
            Add(doc, Props.Empty.With(SpecTable.Heading, SpecTable.Subtitle), "Q3", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.Heading, SpecTable.Title).With(SpecTable.List, "square"), "item", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.Heading, "5"), "small", Props.Empty);

            var text = "# Report <!-- style: title -->\n\n## Q3 <!-- style: subtitle -->\n\n- # item <!-- style: title --> <!-- list: square -->\n\n##### small";
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(Markdown.Read(text).Items, Specs)));

            var html = new Html(AngleMarkup.Parse, Specs);
            var markup = html.Write(doc.Open(Doc.Body), Specs, doc).Text;
            Assert.StartsWith("<h1 class=\"title\">Report</h1>\n<p class=\"subtitle\">Q3</p>", markup);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(html.Read(markup).Items, Specs)));
            Assert.Equal("heading=title:a|heading=subtitle:b", Shown(html.Read("<p class=MsoTitle>a</p><p class=MsoSubtitle>b</p>").Items));

            Assert.Equal("heading=2:a <!-- style: title -->", Shown(Markdown.Read("## a <!-- style: title -->").Items));
            Assert.Equal(":b <!-- style: title -->", Shown(Markdown.Read("b <!-- style: title -->").Items));
        }

        // Word's Bullet Library: a bullet style but the default is a "- " item with its style in a comment, as a
        // numbered style Markdown lacks; HTML is a ul with its data-list (and list-style-type for circle and
        // square). A bullet style comment on a numbered item, or a numbered one on a bullet, stays text.
        // Fails if a bullet style is dropped or misread by either format, written as a numbered item, or if a
        // comment is written for the default bullet.
        [Fact]
        [Trait("Priority", "P0")]
        public void Bullet_styles_write_and_read_back_in_Markdown_and_HTML()
        {
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.List, "square").Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars("x", Props.Empty)).Apply(doc, Specs, null);
            Add(doc, Props.Empty.With(SpecTable.List, "check").With(SpecTable.Level, "2"), "y", Props.Empty);
            Add(doc, Props.Empty.With(SpecTable.List, "bullet"), "z", Props.Empty);

            var text = "- x <!-- list: square -->\n\n  - y <!-- list: check -->\n\n- z";
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(Markdown.Read(text).Items, Specs)));

            var html = new Html(AngleMarkup.Parse, Specs);
            var markup = html.Write(doc.Open(Doc.Body), Specs, doc).Text;
            Assert.StartsWith("<ul style=\"list-style-type:square\" data-list=\"square\">\n<li>x</li>\n<ul data-list=\"check\">", markup);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(html.Read(markup).Items, Specs)));
            Assert.Equal("list=circle:p|list=bullet:q", Shown(html.Read("<ul style=\"list-style-type: circle\"><li>p</li></ul><ul><li>q</li></ul>").Items));

            Assert.Equal("list=number:a <!-- list: square -->", Shown(Markdown.Read("1. a <!-- list: square -->").Items));
            Assert.Equal("list=bullet:b <!-- list: a) -->", Shown(Markdown.Read("- b <!-- list: a) -->").Items));
        }

        // PR #229 marks: italic, strikethrough, underline, superscript, subscript and highlight
        // beside bold. Markdown writes * ~~ and the tags <u> <sup> <sub> <mark>; marks that open
        // together nest longest run first, then tags outside emphasis, so a block a person wrote
        // that way writes back as itself; marks that overlap without nesting still read back; a ~ is escaped only beside another ~ or a ~~, and a <
        // only where it would start a mark's tag; a * that opens nothing is its text. HTML writes
        // i u s sup sub mark, and reads Word's styles (font-style, text-decoration,
        // vertical-align, mso-highlight) and em/strike as the same marks. Inline code is `` in
        // Markdown (inside bold) and code in HTML, which reads kbd and a fixed-width font as code.
        // Fails if a mark is dropped or misread by either format, or if a lone ~ or a < that starts
        // no tag is escaped.
        [Fact]
        [Trait("Priority", "P0")]
        public void Marks_write_and_read_back_in_Markdown_and_HTML()
        {
            Props On(params string[] keys)
            {
                var look = Props.Empty;
                foreach (var key in keys) look = look.With(key, SpecTable.On);
                return look;
            }

            var doc = Paragraph("a ");
            Add(doc, null, "it", On(SpecTable.Italic));
            Add(doc, null, " b ", Props.Empty);
            Add(doc, null, "bi", On(SpecTable.Bold, SpecTable.Italic));
            Add(doc, Props.Empty, "ab", On(SpecTable.Bold));
            Add(doc, null, "cd", On(SpecTable.Bold, SpecTable.Italic));
            Add(doc, null, "ef", On(SpecTable.Italic));
            Add(doc, Props.Empty, "a~", Props.Empty);
            Add(doc, null, "st", On(SpecTable.Strike));
            Add(doc, null, "~ ~/x", Props.Empty);
            Add(doc, Props.Empty, "u n", On(SpecTable.Underline));
            Add(doc, null, " x", Props.Empty);
            Add(doc, null, "2", On(SpecTable.Super));
            Add(doc, null, "3", On(SpecTable.Sub));
            Add(doc, Props.Empty, "hi", On(SpecTable.Highlight, SpecTable.Strike));
            Add(doc, null, " <u>lit <b>", Props.Empty);
            Add(doc, Props.Empty, "lo", On(SpecTable.Strike, SpecTable.Italic));
            Add(doc, null, "ng", On(SpecTable.Strike));
            Add(doc, Props.Empty, "f(x)", On(SpecTable.Code));
            Add(doc, null, " and ", Props.Empty);
            Add(doc, null, "a`b", On(SpecTable.Code, SpecTable.Bold));

            var text = "a *it* b ***bi***\n\n**ab*cd**ef*\n\na\\~~~st~~\\~ ~/x\n\n<u>u n</u> x<sup>2</sup><sub>3</sub>\n\n<mark>~~hi~~</mark> \\<u>lit <b>\n\n~~*lo*ng~~\n\n`f(x)` and **`` a`b ``**";
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Empty(written.Losses);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(Markdown.Read(text).Items, Specs)));
            Assert.Equal(":a *b|:x **|:1 * 2", Shown(Markdown.Read("a *b\n\nx **\n\n1 * 2").Items));

            var html = new Html(AngleMarkup.Parse, Specs);
            var markup = html.Write(doc.Open(Doc.Body), Specs, doc).Text;
            Assert.Contains("<u>u n</u> x<sup>2</sup><sub>3</sub>", markup);
            Assert.Contains("<s><mark>hi</mark></s>", markup);
            Assert.Contains("<code>f(x)</code> and <b><code>a`b</code></b>", markup);
            Assert.Equal(DocDump.Write(doc), DocDump.Write(Goldens.Rebuild(html.Read(markup).Items, Specs)));

            var word = html.Read("<p><span style=\"font-style:italic;text-decoration:underline line-through;vertical-align:super;mso-highlight:yellow\">w</span><em>e</em><strike>k</strike><span style=\"background:#FFFF00\">y</span></p>");
            Assert.Equal("highlight=1,italic=1,strike=1,sup=1,underline=1", Looks(word.Items[1].Props));
            Assert.Equal("italic=1|strike=1|highlight=1", Looks(word.Items[2].Props) + "|" + Looks(word.Items[3].Props) + "|" + Looks(word.Items[4].Props));
            Assert.Empty(word.Losses);

            // Word draws code in a fixed-width font; kbd, samp and tt are code too.
            var code = html.Read("<p><span style=\"font-family:'Courier New',monospace\">c</span><span style=\"font-family:Consolas\">o</span><kbd>k</kbd><span style=\"font-family:Calibri\">n</span></p>");
            Assert.Equal(".ccc.", Coded(code.Items));
            Assert.Empty(code.Losses);
        }

        private static string Looks(Props props)
        {
            var keys = new List<string>();
            for (var i = 0; i < props.Count; i++) keys.Add(props.KeyAt(i) + "=" + props.ValueAt(i));
            keys.Sort(string.CompareOrdinal);
            return string.Join(",", keys);
        }

        // An address that is not http, https or mailto (in any case) is no link.
        // The writer writes its text plain with one loss line per scheme; the reader reads it
        // plain with the same line, and a blank address plain with none; an Edit that would add
        // one is refused (not_kept) and changes nothing, and one that adds a safe link goes
        // through. Fails if Markdown.Write or Read skips SpecTable.SafeLink, if SafeLink stops
        // ignoring case, if a blank address gives a loss line, or if TextEdit.Plan lets a new
        // loss line through.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_unsafe_link_is_plain_text_with_a_loss_line_and_an_Edit_that_adds_one_is_refused()
        {
            var doc = Paragraph("bad");
            new SetOp(Doc.Body, 1, 4, SpecTable.Link, "javascript:alert(1)").Apply(doc, Specs, null);
            Add(doc, Props.Empty, "ok", Props.Empty.With(SpecTable.Link, "HTTPS://ok.io"));
            Add(doc, Props.Empty, "no", Props.Empty.With(SpecTable.Link, " JavaScript:x"));
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal("bad\n\n[ok](HTTPS://ok.io)\n\nno", written.Text);
            Assert.Equal(new List<string> { "link javascript:" }, written.Losses);

            var read = Markdown.Read("[x](javascript:alert(1)) [y]( ) [z](HTTPS://ok.io)");
            Assert.Equal("\nx y z", Reconcile.Content(read.Items));
            Assert.Null(read.Items[1].Props.Get(SpecTable.Link));
            Assert.Null(read.Items[3].Props.Get(SpecTable.Link));
            Assert.Equal("HTTPS://ok.io", read.Items[5].Props.Get(SpecTable.Link));
            Assert.Equal(new List<string> { "link javascript:" }, read.Losses);

            var seat = new Session("L", "user-L", Paragraph("Hello"), 0, Specs);
            var refused = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("Hello", "[Hello](javascript:alert(1))") });
            Assert.Equal(EditResult.NotKept, refused.Error);
            Assert.Equal("link javascript:", refused.Reason);
            Assert.Equal(0, seat.UndoDepth);
            Assert.Equal("Hello", seat.Read(Markdown.Format).Text);

            var linked = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("Hello", "[Hello](https://ok.io)") });
            Assert.Null(linked.Error);
            Assert.Equal("[Hello](https://ok.io)", seat.Read(Markdown.Format).Text);
        }

        // Inline code is a mark (lock cause 2, CommonMark): a code span's text is code, with no
        // bold, link or escape read inside it, less one space at each end when it has both. The
        // writer puts code innermost, with one backtick more than its longest run (and spaces
        // inside a fence of two or more); a look that changes inside code splits the span; a typed
        // ` a backtick follows is escaped, a lone one is not. Fails if markup is read inside
        // backticks, the span's text keeps its backticks, the writer escapes inside code, a look
        // inside code is lost, or a typed ` opens a span when read back.
        [Fact]
        [Trait("Priority", "P0")]
        public void Inline_code_is_a_mark_that_reads_and_writes_as_a_code_span()
        {
            var read = Markdown.Read("a `**b** [c](https://x) \\*` ``d`e`` ` g ` **f**");
            Assert.Equal("\na **b** [c](https://x) \\* d`e g f", Reconcile.Content(read.Items));
            Assert.Equal("..." + new string('c', 23) + ".ccc.c..", Coded(read.Items));
            for (var i = 1; i < read.Items.Count - 1; i++) Assert.Null(read.Items[i].Props.Get(SpecTable.Bold) ?? read.Items[i].Props.Get(SpecTable.Link));
            Assert.Equal(SpecTable.On, read.Items[read.Items.Count - 1].Props.Get(SpecTable.Bold));
            var back = new Flow(Doc.Body);
            back.Items.Clear();
            back.Items.AddRange(read.Items);
            Assert.Equal("a `**b** [c](https://x) \\*` `` d`e `` `g` **f**", Markdown.Write(back, Specs).Text);

            var doc = Paragraph("x*y a*[b]\\_ z it`s");
            new SetOp(Doc.Body, 5, 12, SpecTable.Code, SpecTable.On).Apply(doc, Specs, null);
            Assert.Equal("x\\*y `a*[b]\\_` z it`s", Markdown.Write(doc.Open(Doc.Body), Specs).Text);
            new SetOp(Doc.Body, 8, 9, SpecTable.Bold, SpecTable.On).Apply(doc, Specs, null);
            var looked = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal("x\\*y `a*[`**`b`**`]\\_` z it`s", looked.Text);
            Assert.Empty(looked.Losses);
            Assert.Equal(Reconcile.Content(doc.Open(Doc.Body).Items), Reconcile.Content(Markdown.Read(looked.Text).Items));

            var typed = Paragraph("a`b `c` d");
            Assert.Equal("a\\`b \\`c` d", Markdown.Write(typed.Open(Doc.Body), Specs).Text);
            Assert.Equal("\na`b `c` d", Reconcile.Content(Markdown.Read("a\\`b \\`c` d").Items));
        }

        // _ and __ read as italic and bold by CommonMark's flanking rules, so a _ inside a word
        // (snake_case, 2_000) stays text and __init__.py is a bold "init". The writer writes * and
        // **, and escapes a typed _ only where it could open or close emphasis. Fails if a _ pair
        // is read as text, an intraword _ as a mark, or a typed _ comes back as italic.
        [Fact]
        [Trait("Priority", "P0")]
        public void Underscores_read_as_emphasis_and_a_typed_underscore_stays_text()
        {
            var read = Markdown.Read("_a_ __b__ snake_case 2_000 __init__.py _x");
            Assert.Equal("\na b snake_case 2_000 init.py _x", Reconcile.Content(read.Items));
            Assert.Equal("i.b." + new string('.', 10) + "." + "....." + "." + "bbbb..." + "." + "..", Emphasised(read.Items));
            var back = new Flow(Doc.Body);
            back.Items.Clear();
            back.Items.AddRange(read.Items);
            Assert.Equal("*a* **b** snake_case 2_000 **init**.py \\_x", Markdown.Write(back, Specs).Text);

            var typed = Paragraph("a _b_ c_d_ e __f");
            var written = Markdown.Write(typed.Open(Doc.Body), Specs).Text;
            Assert.Equal("a \\_b\\_ c_d\\_ e \\_\\_f", written);
            var again = Markdown.Read(written).Items;
            Assert.Equal("\na _b_ c_d_ e __f", Reconcile.Content(again));
            Assert.Equal(new string('.', 16), Emphasised(again));
        }

        // Each text item as b when it is bold, i when italic, else a dot.
        private static string Emphasised(List<Item> items)
        {
            var marks = "";
            foreach (var item in items)
            {
                if (item.Kind == ItemKind.Break) continue;
                marks += item.Props.Get(SpecTable.Bold) != null ? "b" : item.Props.Get(SpecTable.Italic) != null ? "i" : ".";
            }

            return marks;
        }

        // A double-click selects a word and the space after it, and Bold makes the
        // space bold too. CommonMark reads no bold where a ** follows or precedes a space, so the
        // spaces at a bold run's edges go outside its markers, at the end of a line and before a
        // link's end too. Fails if any ** is written next to a space inside it.
        [Fact]
        [Trait("Priority", "P0")]
        public void Spaces_at_the_edges_of_a_bold_run_are_written_outside_its_markers()
        {
            var doc = Paragraph("a word para");
            new SetOp(Doc.Body, 2, 8, SpecTable.Bold, SpecTable.On).Apply(doc, Specs, null);
            Assert.Equal("a **word** para", Markdown.Write(doc.Open(Doc.Body), Specs).Text);

            var end = Paragraph("a word ");
            new SetOp(Doc.Body, 3, 8, SpecTable.Bold, SpecTable.On).Apply(end, Specs, null);
            Assert.StartsWith("a **word**", Markdown.Write(end.Open(Doc.Body), Specs).Text);

            var linked = Paragraph("see it now");
            new SetOp(Doc.Body, 5, 8, SpecTable.Bold, SpecTable.On).Apply(linked, Specs, null);
            new SetOp(Doc.Body, 5, 8, SpecTable.Link, "https://e.com").Apply(linked, Specs, null);
            Assert.Equal("see [**it** ](https://e.com)now", Markdown.Write(linked.Open(Doc.Body), Specs).Text);
        }

        // Shift+Enter's line break (U+2028): Markdown writes a \ that ends the line, and the next
        // line's markers are escaped; breaks that end the block write <br>. The reader joins a line
        // after an unescaped \ with a break, an escaped one (\\) with a space, and reads a <br>
        // (and <br/>, <br />) as a break; a typed <br> is escaped.
        // Fails if the writer escapes the break, the reader joins it with a space, or a break at
        // the end of a paragraph is lost.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("a\u2028b", "a\\\nb", "a\u2028b")]
        [InlineData("a\u2028- b", "a\\\n\\- b", "a\u2028- b")]
        [InlineData("a\u2028", "a<br>", "a\u2028")]
        [InlineData("a\u2028\u2028", "a<br><br>", "a\u2028\u2028")]
        [InlineData("a <br> b", "a \\<br> b", "a <br> b")]
        public void A_line_break_writes_as_a_backslash_at_the_end_of_the_line_and_reads_back(string text, string written, string read)
        {
            var doc = Paragraph(text);
            Assert.Equal(written, Markdown.Write(doc.Open(Doc.Body), Specs, doc).Text);
            Assert.Equal(read, ParaText.Text(FlowOf(written), 0, Specs));
            Assert.Equal("a\\ b", ParaText.Text(FlowOf("a\\\\\nb"), 0, Specs));
        }

        // PR #229 review: a mark that ends at a line break closed after the \ break, so its marker
        // started the next line ("* b" reads as a bullet), and a mark that goes on across the break
        // must stay open. Fails if italic or bold that ends at the break writes its closer at the
        // next line's start, or if one that goes on is closed and opened again. Italic and bold
        // alike: each expectation is written for italic (* and i), and bold swaps in ** and b.
        // Since round 4 the spaces that start the line after the \ are not written (a CommonMark
        // reader, and the file reader, drop them), so each line below starts at its text.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData(SpecTable.Italic, "*", "i")]
        [InlineData(SpecTable.Bold, "**", "b")]
        public void A_mark_that_ends_at_a_line_break_closes_before_it(string key, string marker, string letter)
        {
            var mark = Props.Empty.With(key, SpecTable.On);
            foreach (var look in new[] { mark, Props.Empty })
            {
                var doc = new Doc();
                Add(doc, null, "a", mark);
                Add(doc, null, ParaText.Line, look);
                Add(doc, null, " b", Props.Empty);
                var written = Markdown.Write(doc.Open(Doc.Body), Specs).Text;
                Assert.Equal("*a*\\\nb".Replace("*", marker), written);
                Assert.Equal(":a" + ParaText.Line + "b", Shapes(written));
                Assert.Equal("i..".Replace("i", letter), Emphasised(Markdown.Read(written).Items));
            }

            var on = new Doc();
            Add(on, null, "a" + ParaText.Line + "b", mark);
            Add(on, null, " c", Props.Empty);
            Assert.Equal("*a\\\nb* c".Replace("*", marker), Markdown.Write(on.Open(Doc.Body), Specs).Text);

            // A marked space after the break, then plain text: the mark does not go on (a space
            // carries no emphasis), so it closes before the break and the line is no bullet.
            var spaced = new Doc();
            Add(spaced, null, "a" + ParaText.Line + " ", mark);
            Add(spaced, null, "b", Props.Empty);
            var line = Markdown.Write(spaced.Open(Doc.Body), Specs).Text;
            Assert.Equal("*a*\\\nb".Replace("*", marker), line);
            Assert.Equal(":a" + ParaText.Line + "b", Shapes(line));

            // The mark going on past the space still stays open across the break.
            var going = new Doc();
            Add(going, null, "a" + ParaText.Line + " c", mark);
            Add(going, null, " d", Props.Empty);
            Assert.Equal("*a\\\nc* d".Replace("*", marker), Markdown.Write(going.Open(Doc.Body), Specs).Text);

            // PR #229 review: a plain space, then the mark, after the break. The mark does not go on
            // over the plain space, so it closes before the break; kept open, its closer went in
            // front of that space and the line read back as a bullet.
            var resumed = new Doc();
            Add(resumed, null, "a", mark);
            Add(resumed, null, ParaText.Line + " ", Props.Empty);
            Add(resumed, null, "c", mark);
            var bullet = Markdown.Write(resumed.Open(Doc.Body), Specs).Text;
            Assert.Equal("*a*\\\n*c*".Replace("*", marker), bullet);
            Assert.Equal(":a" + ParaText.Line + "c", Shapes(bullet));
            Assert.Equal("i.i".Replace("i", letter), Emphasised(Markdown.Read(bullet).Items));

            // PR #229 review: a marked space that starts the line, then a marked link. The link's
            // edge closes the mark, so it does not go on across the break; kept open, it closed in
            // front of that space ("* [") and the line read back as a bullet.
            var linked = new Doc();
            Add(linked, null, "a" + ParaText.Line + " ", mark);
            Add(linked, null, "c", mark.With(SpecTable.Link, "https://e.com"));
            var link = Markdown.Write(linked.Open(Doc.Body), Specs).Text;
            Assert.Equal("*a*\\\n[*c*](https://e.com)".Replace("*", marker), link);
            Assert.Equal(":a" + ParaText.Line + "c", Shapes(link));
            var back = Markdown.Read(link).Items;
            Assert.Equal("i.i".Replace("i", letter), Emphasised(back));
            Assert.Equal("https://e.com", back[back.Count - 1].Props.Get(SpecTable.Link));

            // The mark across a break with no space stays open: both lines and the break read back marked.
            var across = new Doc();
            Add(across, null, "a" + ParaText.Line + "c", mark);
            Add(across, null, " d", Props.Empty);
            var joined = Markdown.Write(across.Open(Doc.Body), Specs).Text;
            Assert.Equal("*a\\\nc* d".Replace("*", marker), joined);
            Assert.Equal("iii..".Replace("i", letter), Emphasised(Markdown.Read(joined).Items));
        }


        // PR #229 review round 3 (Markdown.cs:475): a paragraph that ends in a line break and a
        // space, typed in the editor, wrote "a<br> ", and the reader drops the spaces after a <br>,
        // so the view no longer read back and every later Edit in markdown was refused not_kept. A
        // heading's break is always <br>, so "a<br> b" there too. The writer leaves those spaces
        // out (they stay in the model, and show again once text follows them, as after the Edit at
        // the break here); a space in a code span after the break is still written. Fails if the
        // spaces are written, or an Edit after them, or one at the break, is refused.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData(null, "a| ", "a<br>", "a<br>c", "a\\\nc ")]
        [InlineData(null, "a| | ", "a<br><br>", "a<br><br>c", "a\\\n\\\nc ")]
        [InlineData("1", "a| b", "# a<br>b", "# a<br>c", "# a<br>c ")]
        public void Spaces_after_a_written_br_are_left_out_and_later_Edits_go_through(string heading, string typed, string written, string edited, string after)
        {
            var doc = new Doc();
            if (heading != null) new SetOp(Doc.Body, 0, 1, SpecTable.Heading, heading).Apply(doc, Specs, null);
            Add(doc, null, typed.Replace("|", ParaText.Line), Props.Empty);
            Add(doc, Props.Empty, "next", Props.Empty);
            var seat = new Session("A", "user-A", doc, 0, Specs);

            Assert.Equal(written + "\n\nnext", seat.Read(Markdown.Format).Text);
            var later = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("next", "nest") });
            Assert.Null(later.Error);
            var at = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace(written, edited) });
            Assert.Null(at.Error);
            Assert.Equal(after + "\n\nnest", seat.Read(Markdown.Format).Text);

            var coded = Paragraph("a" + ParaText.Line + " ");
            new SetOp(Doc.Body, 3, 4, SpecTable.Code, SpecTable.On).Apply(coded, Specs, null);
            Assert.Equal("a<br>` `", Markdown.Write(coded.Open(Doc.Body), Specs).Text);
        }

        // PR #229 review: an empty list-style comment made the reader take a negative length, and a
        // plain ` right after a code span's closing fence lengthened the fence. Fails if the line
        // throws or loses its text, or if the backtick reads as part of a fence.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_empty_list_style_comment_is_text_and_a_backtick_after_a_code_span_is_escaped()
        {
            Assert.Equal("list=number:x <!-- list: -->", Shapes("1. x <!-- list: -->"));

            var doc = Paragraph("a` b");
            new SetOp(Doc.Body, 1, 2, SpecTable.Code, SpecTable.On).Apply(doc, Specs, null);
            var written = Markdown.Write(doc.Open(Doc.Body), Specs).Text;
            Assert.Equal("`a`\\` b", written);
            var read = Markdown.Read(written).Items;
            Assert.Equal("\na` b", Reconcile.Content(read));
            Assert.Equal(".c...", Coded(read));
        }

        private static Flow FlowOf(string markdown)
        {
            var flow = new Flow(Doc.Body);
            flow.Items.Clear();
            flow.Items.AddRange(Markdown.Read(markdown).Items);
            return flow;
        }

        // A document whose body is one paragraph of this text.
        // Each item as c when it is code, else a dot.
        private static string Coded(List<Item> items)
        {
            var coded = "";
            foreach (var item in items) coded += item.Props.Get(SpecTable.Code) != null ? "c" : ".";
            return coded;
        }

        private static Doc Paragraph(string text)
        {
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars(text, Props.Empty)).Apply(doc, Specs, null);
            return doc;
        }

        private static void Writes(Doc doc, string text, string content, string map, string blocks)
        {
            var written = Markdown.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal(text, written.Text);
            Assert.Equal(content, written.Content);
            Assert.Equal(map, Joined(written.Map));
            Assert.Equal(blocks, Joined(written.Blocks));
            Assert.Equal(content, Reconcile.Content(Markdown.Read(text).Items));
        }

        // Adds a paragraph at the end of the body: a break with this heading level (none for
        // null), then the text.
        private static void Block(Doc doc, string level, string text)
        {
            var at = doc.Open(Doc.Body).Items.Count;
            var props = level == null ? Props.Empty : Props.Empty.With(SpecTable.Heading, level);
            new InsertOp(Doc.Body, at, new[] { Item.OfBreak(props) }).Apply(doc, Specs, null);
            if (text.Length > 0) new InsertOp(Doc.Body, at + 1, Item.Chars(text, Props.Empty)).Apply(doc, Specs, null);
        }

        // Each block the text reads as: its heading level ("p" for a paragraph), a colon, its
        // characters. Blocks are joined by "|".
        private static string Levels(string text)
        {
            var blocks = new List<string>();
            foreach (var item in Markdown.Read(text).Items)
            {
                if (item.Kind == ItemKind.Break) blocks.Add((item.Props.Get(SpecTable.Heading) ?? "p") + ":");
                else blocks[blocks.Count - 1] += item.Text;
            }

            return string.Join("|", blocks);
        }

        // Adds a paragraph at the end of the body: a break with this shape (none for null), then
        // the text, each character with look.
        private static void Add(Doc doc, Props shape, string text, Props look)
        {
            var at = doc.Open(Doc.Body).Items.Count;
            if (shape != null) new InsertOp(Doc.Body, at++, new[] { Item.OfBreak(shape) }).Apply(doc, Specs, null);
            if (text.Length > 0) new InsertOp(Doc.Body, at, Item.Chars(text, look)).Apply(doc, Specs, null);
        }

        // Each block the text reads as: its break's properties as key=value, joined by ",", a
        // colon, its characters. Blocks are joined by "|".
        private static string Shapes(string text)
        {
            return Shown(Markdown.Read(text).Items);
        }

        private static string Shown(List<Item> items)
        {
            var blocks = new List<string>();
            foreach (var item in items)
            {
                if (item.Kind != ItemKind.Break)
                {
                    blocks[blocks.Count - 1] += item.Text;
                    continue;
                }

                var shape = new List<string>();
                for (var i = 0; i < item.Props.Count; i++) shape.Add(item.Props.KeyAt(i) + "=" + item.Props.ValueAt(i));
                blocks.Add(string.Join(",", shape) + ":");
            }

            return string.Join("|", blocks);
        }

        private static string Joined(List<int> numbers)
        {
            return string.Join(" ", numbers);
        }

        // A bold character that is not struck: a space when text is " ", else any character but a space.
        private static bool BoldLetter(Item item, string text)
        {
            return item.Kind == ItemKind.Char && item.Props.Get(SpecTable.Bold) != null && !Specs.IsStruck(item.Props) && (text == null ? item.Text != " " : item.Text == text);
        }
    }
}
