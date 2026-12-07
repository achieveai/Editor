namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Tests.Shared;
    using Xunit;

    // Contract "HTML is the seat's text too": the writer writes what a
    // browser shows as the document, and the reader reads HTML as a browser shows it, so the
    // writer's text reads back as the same items. The page's parser is the browser's; here it is
    // AngleSharp (AngleMarkup), and Editor.UnitTests runs the same law through DOMParser.
    public class HtmlTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // The HTML round trip, 200 seeds (HtmlLaw). Fails if the writer writes a plain space at a block's
        // edge or after a space (the reader collapses it), stops escaping < or &, writes or maps a
        // hidden item, leaves out a struck one, or drops bold or a colour; or if the reader keeps
        // a space at a line's edge, keeps a run of whitespace, leaves a no-break space or a tab
        // uncleaned, or reads an empty p as no block.
        [Fact]
        [Trait("Priority", "P1")]
        public void Every_written_item_reads_back_with_its_look_and_the_read_document_writes_the_same_text()
        {
            for (var seed = 1; seed <= HtmlLaw.Seeds; seed++)
            {
                var fault = HtmlLaw.Check(AngleMarkup.Parse, seed);
                Assert.True(fault == null, fault);
            }
        }

        // The space rule: a space is &nbsp; at a block's edge and after a space,
        // else plain; & < > are entities; bold is b around a colour's span; an empty paragraph is
        // <p></p>. And foreign HTML reads as a browser shows it: leading, trailing and repeated
        // whitespace collapse. Fails if the writer writes every space as &nbsp; (the round-trip law still
        // holds then), nests the span outside the b, or writes an empty paragraph as nothing; or
        // if the reader keeps whitespace a browser does not show.
        [Fact]
        [Trait("Priority", "P1")]
        public void The_writer_writes_nbsp_only_where_a_browser_would_collapse_a_space_and_the_reader_collapses_whitespace_as_a_browser_does()
        {
            var doc = new Doc();
            var text = "a  b \n   \n\nx<&>y";
            var items = new Item[text.Length];
            for (var i = 0; i < text.Length; i++) items[i] = text[i] == '\n' ? Item.OfBreak(Props.Empty) : Item.OfChar(text.Substring(i, 1), Props.Empty);
            new InsertOp(Doc.Body, 1, items).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 4, 5, SpecTable.Bold, SpecTable.On).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 4, 5, SpecTable.Color, "red").Apply(doc, Specs, null);

            var html = new Html(AngleMarkup.Parse, Specs);
            var written = html.Write(doc.Open(Doc.Body), Specs);
            Assert.Equal("<p>a &nbsp;<b><span style=\"color:red\">b</span></b>&nbsp;</p>\n<p>&nbsp;&nbsp;&nbsp;</p>\n<p></p>\n<p>x&lt;&amp;&gt;y</p>", written.Text);
            Assert.Equal("\n" + text, Reconcile.Content(html.Read(written.Text).Items));

            Assert.Equal("\na b\nc", Reconcile.Content(html.Read("<p>  a \n\t b  </p>\n<p>c</p>").Items));
        }

        // The HTML goldens as text: each slice-3 row's exact HTML, the
        // whitespace and escape rules, the -1 line written with its hidden break's heading,
        // the javascript: link written plain as a loss line, and the exact document it reads back
        // as. Fails if any writer rule changes (list nesting, quote wrapper, style order, tag
        // order, an empty <p></p>), or the reader reads a shape, a link or a look otherwise.
        [Fact]
        [Trait("Priority", "P1")]
        public void G1_every_slice_3_row_writes_and_reads_back_exactly()
        {
            var fault = Goldens.CheckG1(AngleMarkup.Parse);
            Assert.True(fault == null, fault);
        }

        // Two real Chromium copies from docs.python.org (one a heading, text, a code block and a
        // list; the other a paragraph and a list of linked code) read as the Tester saw them pasted: the
        // same blocks, shapes, links and status. Fails if any reader rule a real copy meets
        // changes (whitespace, pre lines, the copy's last br, a kept link's underline, code and
        // colour losses), or AngleSharp parses the copy otherwise.
        [Fact]
        [Trait("Priority", "P1")]
        public void G4_real_web_copies_read_as_the_tester_saw_them_pasted()
        {
            var fault = Goldens.CheckG4(AngleMarkup.Parse);
            Assert.True(fault == null, fault);
        }

        // Struck text reads back plain, so text an Edit wraps in <del>
        // would land live. An Edit that adds del text is refused not_kept and names the first pair
        // that adds it; one that keeps the struck text already there is not. Fails if the reader
        // counts no del text, or Plan does not compare the counts, or compares to none instead
        // of the first text's.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_Edit_that_adds_struck_text_is_refused_not_kept_and_names_its_pair()
        {
            var view = StruckView();
            var html = new Html(AngleMarkup.Parse, Specs);

            Assert.Null(TextEdit.Plan(view, Specs, new Ids("L"), Pairs("Hello", "Hi"), html).Error);

            var struck = TextEdit.Plan(view, Specs, new Ids("L"), Pairs("Hello", "Hi", "Hi", "<del>Hi</del>"), html);
            Assert.Equal(EditResult.NotKept, struck.Error);
            Assert.Equal(2, struck.Pair);
            Assert.Equal(new List<string> { "struck text comes only from a delete" }, struck.Lost);
        }

        // Found by the Tester: an <img> in an Edit was dropped with no word (changed 2, the image
        // gone), while <u> is refused. Since slice 5 step 4 an img with a safe src is an image;
        // one whose src could load from another host is the loss "image src", so an Edit
        // that adds one is refused not_kept, naming its pair (row 4-11b). Fails if the reader keeps
        // such an img, or drops it with no loss.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_Edit_that_adds_an_image_is_refused_not_kept_and_names_its_pair()
        {
            var html = new Html(AngleMarkup.Parse, Specs);

            var image = TextEdit.Plan(StruckView(), Specs, new Ids("L"), Pairs("Hello", "Hello<img src=\"https://evil.example/?q=secret\">"), html);
            Assert.Equal(EditResult.NotKept, image.Error);
            Assert.Equal(1, image.Pair);
            Assert.Equal(new List<string> { "image src" }, image.Lost);
        }

        // Found by hand: a real Chrome copy ends with <br class="Apple-interchange-newline">
        // after its last block, and every paste got an empty paragraph at its end. A br reads as a
        // browser shows it: it ends its line, an empty one too, and a block's last br opens no line
        // after it. The content's last br outside every block is the copy's own newline: it ends no
        // line. Rows 1-2 fail if that br makes a line; row 6 if the rule reaches into a block (the
        // empty line goes); row 7 if a br with a block after it ends no line. Rows 3-5 guard the
        // in-block rule: <p><br></p> is Word's and Google Docs' empty line.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("<ul><li>x</li></ul><br class=\"Apple-interchange-newline\">", "\nx", "bullet")]
        [InlineData("<p>x</p><br>", "\nx", null)]
        [InlineData("<p>x<br></p>", "\nx", null)]
        [InlineData("<p><br></p>", "\n", null)]
        [InlineData("<p>a</p><p><br></p>", "\na\n", null)]
        [InlineData("<p>x<br><br></p>", "\nx\n", null)]
        [InlineData("<p>a</p><br><p>b</p>", "\na\n\nb", null)]
        public void A_br_ends_a_line_as_a_browser_shows_it_and_the_copys_own_last_br_ends_none(string text, string content, string list)
        {
            var read = new Html(AngleMarkup.Parse, Specs).Read(text);
            Assert.Equal(content, Reconcile.Content(read.Items));
            Assert.Equal(list, read.Items[0].Props.Get(SpecTable.List));
        }

        // PR #229 review (Html.cs:543): a br before a visible image or an attribute-only note was
        // taken for the copy's own last br, so the object joined the line above. An object
        // the reader keeps shows, so that br ends its line; an image it drops (an unsafe src) shows
        // nothing, and the br is still the copy's own. Fails if the image or the note joins "x",
        // or if a dropped image makes the br end a line.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("x<br><img src=\"a.png\">", "Break Char Break Object")]
        [InlineData("x<br><span data-note=\"n\"></span>", "Break Char Break Object")]
        [InlineData("<p>x</p><br><img src=\"a.png\">", "Break Char Break Break Object")]
        [InlineData("x<br><img src=\"https://other.example/a.png\">", "Break Char")]
        public void A_br_before_a_visible_image_or_note_ends_its_line(string text, string kinds)
        {
            var read = new Html(AngleMarkup.Parse, Specs).Read(text);
            Assert.Equal(kinds, string.Join(" ", read.Items.ConvertAll(item => item.Kind.ToString())));
        }

        // PR #229 review (HtmlTests.cs:100): an HTML Read, then an Edit that only colours a word.
        // It commits one batch of Sets: the colour lands on the word, the text is unchanged.
        // Fails if the Edit retypes the word (an Insert), drops the colour, or changes the text.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_HTML_Edit_that_only_colours_a_word_commits_the_colour_and_keeps_the_text()
        {
            var room = new Room("Hello big world");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, Specs);
            Assert.Equal("<p>Hello big world</p>", seat.Read(Html.Format).Text);

            Assert.Null(seat.Edit(Html.Format, Pairs("big", "<span style=\"color:red\">big</span>")).Error);

            Assert.Single(room.Committed);
            Assert.DoesNotContain("Insert", room.Committed[0]);
            room.AllRead("Hello big world", 2);
            Assert.Equal("1..7 -; 7..10 red; 10..16 -", room.Runs(SpecTable.Color));
        }

        // PR #229 review (HtmlTests.cs:119): an image with a safe src goes in through an HTML Edit,
        // and one undo takes it out; its src changed by an Edit keeps its id, and one undo puts
        // the old src back. Fails if the image needs more than one undo, gets a new id for a new
        // src, or an undo leaves the other src.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_image_an_HTML_Edit_adds_or_changes_is_taken_back_in_one_undo()
        {
            var room = new Room("Hello");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, Specs);

            Assert.Null(seat.Edit(Html.Format, Pairs("Hello</p>", "Hello<img src=\"images/a.png\"></p>")).Error);
            Assert.Equal("<p>Hello<img src=\"images/a.png\"></p>", seat.Read(Html.Format).Text);
            var id = seat.Doc.Open(Doc.Body).Items.Find(item => item.Kind == ItemKind.Object).Id;
            seat.UndoEdit();
            Assert.Equal("<p>Hello</p>", seat.Read(Html.Format).Text);
            room.AllRead("Hello", 3);

            seat.Redo();
            Assert.Null(seat.Edit(Html.Format, Pairs("images/a.png", "images/b.png")).Error);
            Assert.Equal("<p>Hello<img src=\"images/b.png\"></p>", seat.Read(Html.Format).Text);
            Assert.Equal(id, seat.Doc.Open(Doc.Body).Items.Find(item => item.Kind == ItemKind.Object && !Specs.IsHidden(item.Props)).Id);
            seat.UndoEdit();
            Assert.Equal("<p>Hello<img src=\"images/a.png\"></p>", seat.Read(Html.Format).Text);
            room.AllRead("Hello", 6);
        }

        // Tester, row 4-4: a real copy puts text-decoration: underline on each <a>, and the status
        // said "underline not kept" though every link was kept. A link is drawn underlined, so an
        // <a> that keeps its link drops its own underline with no loss line. Row 1 fails if it
        // does not, or if it reads as underlined; row 2 if any other element's underline is not
        // the underline mark (PR #229); row 3 pins a refused link: underlined plain text, and its
        // link is a loss line.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("<p><a href=\"https://example.com/k\" style=\"text-decoration: underline 1px;\">k</a></p>", "https://example.com/k", null, "")]
        [InlineData("<p><span style=\"text-decoration: underline\">u</span></p>", null, "1", "")]
        [InlineData("<p><a href=\"javascript:go()\" style=\"text-decoration: underline\">j</a></p>", null, "1", "link javascript:")]
        public void A_kept_links_own_underline_is_no_loss(string text, string link, string underline, string losses)
        {
            var read = new Html(AngleMarkup.Parse, Specs).Read(text);
            Assert.Equal(link, read.Items[1].Props.Get(SpecTable.Link));
            Assert.Equal(underline, read.Items[1].Props.Get(SpecTable.Underline));
            Assert.Equal(losses, string.Join("; ", read.Losses));
        }

        // Lead ruling after s7k (ADR links locked whole paragraphs): a link may be a relative path
        // by SafeImage's rule, so a file's own links stay editable. Nothing that could leave the
        // file is: a scheme, "//", a backslash, a control character or a space. The paste
        // sanitizer keeps the relative href and drops the rest with a loss line. Fails if SafeLink
        // refuses a relative path, or lets one of the others through, or if a paste does.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_relative_link_is_kept_and_one_that_could_leave_the_file_is_not()
        {
            foreach (var kept in new[] { "docs/a.md", "../ADR-0001-x.md", "a%20b.md", "~/x_y.md", "https://x", "MAILTO:a@b.c" })
            {
                Assert.True(SpecTable.SafeLink(kept), kept);
            }

            foreach (var refused in new[] { "//evil.example/x", "docs\\a.md", "\\\\host\\x", "a b.md", "a\u0001b.md", "a\tb.md", "\u0001docs/a.md", "javascript:x", "C:/x.md", "data:text/html,x", "x.md#top", "x?y", "" })
            {
                Assert.False(SpecTable.SafeLink(refused), refused);
            }

            var read = new Html(AngleMarkup.Parse, Specs).Read("<p><a href=\"docs/a.md\">a</a><a href=\"//evil.example/x\">b</a><a href=\"docs\\a.md\">c</a><a href=\"java&#9;script:x\">d</a></p>");
            Assert.Equal("\nabcd", Reconcile.Content(read.Items));
            Assert.Equal("docs/a.md", read.Items[1].Props.Get(SpecTable.Link));
            for (var i = 2; i < read.Items.Count; i++) Assert.Null(read.Items[i].Props.Get(SpecTable.Link));
            Assert.Equal("link //evil.example/x; link docs\\a.md; link java\tscript:", string.Join("; ", read.Losses));
        }

        // The reader's rules for foreign HTML, through AngleSharp: a br between text in a p
        // is a line break, inside bold too (PR #229: Shift+Enter in bold writes it there), elsewhere it ends its line; pre and white-space pre, pre-wrap and
        // pre-line keep spaces and end a line at each line feed, the parser's first and the last adding none; a weight of 400 or normal unbolds b, 600
        // bolds; #rgb, rgb() in any case and spacing, and !important read as the palette colour,
        // a default black is silent, another colour is named. Fails if any of these changes.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("<p>a<br>b</p>", "¶a\u2028b", "")]
        [InlineData("<div>a<br>b</div>", "¶a¶b", "")]
        [InlineData("<p><b>a<br>b</b></p>", "¶<a\u2028b|bold=1>", "")]
        [InlineData("<div><b>a<br>b</b></div>", "¶<a|bold=1>¶<b|bold=1>", "")]
        [InlineData("<pre>\n  if (x)\n    y();\n</pre>", "¶<  if (x)|code=1>¶<    y();|code=1>", "")]
        [InlineData("<div style=\"white-space: pre-wrap\">a  b\nc</div>", "¶a  b¶c", "")]
        [InlineData("<p style=\"WHITE-SPACE:Pre-Line !important\">x\ny</p>", "¶x¶y", "")]
        [InlineData("<p><b style=\"font-weight:400\">n</b><span style=\"font-weight:600\">s</span><b style=\"font-weight: normal\">p</b></p>", "¶n<s|bold=1>p", "")]
        [InlineData("<p><span style=\"color:#F00\">r</span><span style=\"color: RGB( 0 ,0, 255 ) !important\">b</span><span style=\"color:#123456\">g</span><span style=\"color: rgb(0, 0, 0)\">k</span></p>", "¶<r|color=red><b|color=blue>gk", "color #123456 (palette: red, blue)")]
        [InlineData("<p style=\"TEXT-ALIGN: Center !important\"><span style=\"font-weight: bold !important\">x</span></p>", "¶{align=center}<x|bold=1>", "")]
        [InlineData("<p><sub>a<sup>b</sup></sub><sup>c<sub>d</sub></sup><sup>e<span style=\"vertical-align: sub\">f</span></sup></p>", "¶<a|sub=1><bc|sup=1><d|sub=1><e|sup=1><f|sub=1>", "")]
        public void Foreign_html_reads_its_lines_weights_and_colours_as_a_browser_shows_them(string text, string shown, string losses)
        {
            var read = new Html(AngleMarkup.Parse, Specs).Read(text);
            Assert.Equal(shown, Shown(read.Items));
            Assert.Equal(losses, string.Join("; ", read.Losses));
        }

        // Word-style cells (PR #229): a table pasted from Word or a web page reads as a table, a
        // block of its own. Each cell keeps its paragraphs, lists and looks (its code); a merge is
        // laid out cell by cell with the loss line "table span"; rows are padded to the widest. An
        // Edit still adds no table (table_shape).
        // Fails if a table reads as paragraphs, a cell flattens to one paragraph or drops bold or a
        // list, a merge shifts the cells after it, or an Edit adds a table.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_table_reads_as_a_table_whose_cells_keep_their_paragraphs_lists_and_looks()
        {
            var html = new Html(AngleMarkup.Parse, Specs);
            var read = html.Read("<table><tbody><tr><td colspan=\"2\"><p class=\"MsoNormal\"><b>A</b></p><ul><li>y</li></ul></td><td>z</td></tr><tr><td>1</td></tr></tbody></table><p>after</p>");
            Assert.Equal(TableGrid.Type, read.Items[1].Type);
            Assert.Equal("¶after", Shown(read.Items.GetRange(2, read.Items.Count - 2)));
            var rows = read.Items[1].Text.Split('\n');
            Assert.Equal(2, rows.Length);
            var top = rows[0].Split('\t');
            var bottom = rows[1].Split('\t');
            Assert.Equal("¶<A|bold=1>¶{list=bullet}y | " + TableGrid.Empty + " | ¶z", Shown(TableGrid.Items(top[0])) + " | " + top[1] + " | " + Shown(TableGrid.Items(top[2])));
            Assert.Equal("¶1 | " + TableGrid.Empty + " | " + TableGrid.Empty, Shown(TableGrid.Items(bottom[0])) + " | " + bottom[1] + " | " + bottom[2]);
            Assert.Equal("table span not kept", Html.NotKept(read));

            // A rowspan is laid out cell by cell too: the cell under it is empty, the row's own cell after it.
            var spanned = html.Read("<table><tr><td rowspan=\"2\">a</td><td>b</td></tr><tr><td>c</td></tr></table>");
            var lines = spanned.Items[1].Text.Split('\n');
            Assert.Equal(2, lines.Length);
            var first = lines[0].Split('\t');
            var second = lines[1].Split('\t');
            Assert.Equal("¶a | ¶b", Shown(TableGrid.Items(first[0])) + " | " + Shown(TableGrid.Items(first[1])));
            Assert.Equal(TableGrid.Empty + " | ¶c", second[0] + " | " + Shown(TableGrid.Items(second[1])));
            Assert.Equal("table span not kept", Html.NotKept(spanned));

            var table = TextEdit.Plan(StruckView(), Specs, new Ids("L"), Pairs("Hello", "Hello<table><tr><td>t</td></tr></table>"), html);
            Assert.Equal(EditResult.TableShape, table.Error);
        }

        // Read items as "¶" per break, with its rows as {k=v}, and runs of text, a run with a look as <text|k=v>.
        private static string Shown(List<Item> items)
        {
            var shown = "";
            for (var i = 0; i < items.Count; i++)
            {
                var props = items[i].Props;
                var keys = new List<string>();
                for (var k = 0; k < props.Count; k++) keys.Add(props.KeyAt(k) + "=" + props.ValueAt(k));
                if (items[i].Kind == ItemKind.Break)
                {
                    shown += "¶" + (keys.Count == 0 ? "" : "{" + string.Join(",", keys) + "}");
                    continue;
                }

                var run = items[i].Text;
                while (i + 1 < items.Count && items[i + 1].Kind != ItemKind.Break && items[i + 1].Props.SameAs(props)) run += items[++i].Text;
                shown += keys.Count == 0 ? run : "<" + run + "|" + string.Join(",", keys) + ">";
            }

            return shown;
        }

        // "Hello z", the z struck: it is written in del.
        private static Flow StruckView()
        {
            var doc = new Doc();
            var hide = Specs.HideKey("t.z");
            var text = "Hello z";
            var items = new Item[text.Length];
            for (var i = 0; i < text.Length; i++) items[i] = Item.OfChar(text.Substring(i, 1), Props.Empty);
            new InsertOp(Doc.Body, 1, items).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 7, 8, hide, SpecTable.On).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 7, 8, Specs.PartnerOf(hide), SpecTable.On).Apply(doc, Specs, null);
            return doc.Open(Doc.Body);
        }

        private static List<FindReplace> Pairs(params string[] quotes)
        {
            var pairs = new List<FindReplace>();
            for (var i = 0; i + 1 < quotes.Length; i += 2) pairs.Add(new FindReplace(quotes[i], quotes[i + 1]));
            return pairs;
        }
    }
}
