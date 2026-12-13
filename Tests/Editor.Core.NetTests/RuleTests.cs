namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "a horizontal line is a block of its own": Markdown writes it as ---, or *** as the text's first block
    // (where a file reader takes --- for front matter), and reads every CommonMark spelling of one; HTML is <hr>; a file
    // keeps a line's own spelling; Enter after a typed ---, ***, or ___ turns that paragraph into a line in one undo
    // step; and text typed after a line goes into a paragraph of its own.
    public class RuleTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // Fails if a spelling of a line reads as text, a dash underline under text (a setext heading) reads as a line,
        // the writer writes another spelling, or a first-block line writes --- (front matter to a file reader).
        [Fact]
        [Trait("Priority", "P0")]
        public void Markdown_reads_each_spelling_of_a_line_and_writes_dashes_or_stars_first()
        {
            foreach (var spelling in new[] { "---", "***", "___", "- - -", " * * *", "-----" })
            {
                Assert.Equal(1, Rules(Markdown.Read("a\n\n" + spelling + "\n\nb").Items));
            }

            Assert.Equal(0, Rules(Markdown.Read("Text\n---").Items));
            Assert.Equal(0, Rules(Markdown.Read("--").Items));

            Assert.Equal("a\n\n---\n\nb", Written(Markdown.Read("a\n\n***\n\nb")));
            Assert.Equal("***\n\nb", Written(Markdown.Read("---\n\nb")));
        }

        // Fails if a file's *** or - - - is locked, written back as ---, or its bytes move on a save with no edit.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_file_keeps_its_own_spelling_of_a_line_and_the_line_stays_a_line()
        {
            var file = "a\n\n***\n\n- - -\n\nb\n";
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", file) }).Error);

            Assert.Equal(2, Rules(seat.Doc.Open(Doc.Body).Items));
            Assert.Equal(file, Layout.Save(file, seat.Doc, Specs));
        }

        // Fails if <hr> reads as nothing or text, or a line writes as anything but <hr>.
        [Fact]
        [Trait("Priority", "P1")]
        public void Html_reads_and_writes_a_line_as_hr()
        {
            var html = new Html(AngleMarkup.Parse, Specs);
            var read = html.Read("<p>a</p><hr><p>b</p>");
            Assert.Equal(1, Rules(read.Items));

            var doc = new Doc();
            new Editor.Core.Ops.InsertOp(Doc.Body, 1, read.Items.GetRange(1, read.Items.Count - 1).ToArray()).Apply(doc, Specs, null);
            Assert.Equal("<p>a</p>\n<hr>\n<p>b</p>", html.Write(doc.Open(Doc.Body), Specs).Text);
        }

        // Word's rule: Enter at the end of a paragraph that is only --- makes a line, and the caret goes on under it (the
        // line is the first block here, so it writes ***).
        // Fails if Enter after -- makes a line, if the line takes more than one undo step, or if the next typed text
        // joins the line's paragraph.
        [Fact]
        [Trait("Priority", "P0")]
        public void Enter_after_a_typed_dash_line_makes_a_line_in_one_undo_step()
        {
            var room = new Room("---");
            var seat = room.At("A");
            room.Selects("A", 4, 4);
            seat.Execute(Commands.Enter);
            seat.Execute(Commands.Type("after"));
            Assert.Equal("***\n\nafter", seat.Read(Markdown.Format).Text);
            Assert.Equal(1, Rules(seat.Doc.Open(Doc.Body).Items));

            seat.Undo();
            seat.Undo();
            Assert.Equal(0, Rules(seat.Doc.Open(Doc.Body).Items));
            Assert.Equal("\\---", seat.Read(Markdown.Format).Text);

            var dashes = new Room("--");
            dashes.Selects("A", 3, 3);
            dashes.At("A").Execute(Commands.Enter);
            Assert.Equal(0, Rules(dashes.At("A").Doc.Open(Doc.Body).Items));
        }

        // The toolbar's Line button. Fails if the line joins the text's paragraph or text typed after it does.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_line_inserted_after_text_and_text_typed_after_it_each_take_a_paragraph()
        {
            var room = new Room("one");
            var seat = room.At("A");
            room.Selects("A", 4, 4);
            seat.Execute(Commands.Object(Markdown.Rule, null, null, true));
            seat.Execute(Commands.Type("two"));
            Assert.Equal("one\n\n---\n\ntwo", seat.Read(Markdown.Format).Text);
        }

        // The lines a reader sees: an undone or deleted one stays in the items, hidden.
        private static int Rules(IList<Item> items)
        {
            var n = 0;
            foreach (var item in items) if (item.Kind == ItemKind.Object && item.Type == Markdown.Rule && !Specs.IsHidden(item.Props)) n++;
            return n;
        }

        private static string Written(Parsed read)
        {
            var doc = new Doc();
            new Editor.Core.Ops.InsertOp(Doc.Body, 1, read.Items.GetRange(1, read.Items.Count - 1).ToArray()).Apply(doc, Specs, null);
            return Markdown.Write(doc.Open(Doc.Body), Specs, doc).Text;
        }
    }
}
