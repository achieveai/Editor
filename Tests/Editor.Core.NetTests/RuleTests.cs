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

        // Review (#273, Markdown.cs:1579): plain text pasted right before or right after a line goes into a paragraph of
        // its own, as typed text does, so a save keeps the line. Fails if PasteText leaves the text in the line's
        // paragraph: Markdown writes a line only alone, so the line vanishes on save.
        [Fact]
        [Trait("Priority", "P0")]
        public void Text_pasted_at_either_edge_of_a_line_keeps_the_line_on_save()
        {
            foreach (var file in new[] { "a\n\n---\n\nb\n", "***\n\nb\n" })
            {
                foreach (var after in new[] { false, true })
                {
                    var seat = new Session("D", "user-D", new Doc(), 0, Specs);
                    Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", file) }).Error);
                    var at = seat.Doc.Open(Doc.Body).Items.FindIndex(i => i.Type == Markdown.Rule) + (after ? 1 : 0);
                    seat.Select(new Sel(new Pos(Doc.Body, at, Bias.Before), new Pos(Doc.Body, at, Bias.Before)));
                    seat.Execute(Commands.PasteText("note"));

                    var saved = Layout.Save(file, seat.Doc, Specs);
                    var back = new Session("L", "user-L", new Doc(), 0, Specs);
                    Assert.Null(back.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", saved) }).Error);
                    Assert.Equal(1, Rules(back.Doc.Open(Doc.Body).Items));
                    var text = back.Read(Markdown.Format).Text;
                    var note = text.IndexOf("note\n\n");
                    var rule = text.IndexOf(text.StartsWith("***") ? "***" : "---");
                    Assert.True(note >= 0 && rule >= 0 && (after ? note > rule : note < rule), file + (after ? " after: " : " before: ") + text);
                }
            }
        }

        // Review (#273, Markdown.cs:1039): deleting the text above two lines leaves "---" first in the file, which with the
        // next "---" a reader takes for front matter. The save writes that first line "***" instead of refusing; real
        // front matter keeps its bytes. Fails if Layout keeps "---" first (the save is refused, Edit goes read-only).
        [Fact]
        [Trait("Priority", "P0")]
        public void Deleting_the_text_above_two_lines_saves_them_as_lines_not_front_matter()
        {
            var file = "head\n\n---\n\n---\n\ntail\n";
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", file) }).Error);
            var items = seat.Doc.Open(Doc.Body).Items;
            var h = items.FindIndex(i => i.Text == "h");
            seat.Select(new Sel(new Pos(Doc.Body, h, Bias.Before), new Pos(Doc.Body, h + 4, Bias.Before)));
            seat.Execute(Commands.Delete);

            var saved = Layout.Save(file, seat.Doc, Specs);
            Assert.NotNull(saved);
            Assert.StartsWith("***", saved);
            var back = new Session("L", "user-L", new Doc(), 0, Specs);
            Assert.Null(back.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", saved) }).Error);
            Assert.Equal(2, Rules(back.Doc.Open(Doc.Body).Items));
            Assert.EndsWith("tail", back.Read(Markdown.Format).Text);

            // Real front matter stays as it was when the text after it changes.
            var yaml = "---\ntitle: x\n---\n\nbody\n";
            var front = new Session("Y", "user-Y", new Doc(), 0, Specs);
            Assert.Null(front.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", yaml) }).Error);
            Assert.Null(front.Edit(Markdown.File, new List<FindReplace> { new FindReplace("body", "body!") }).Error);
            Assert.Equal("---\ntitle: x\n---\n\nbody!\n", Layout.Save(yaml, front.Doc, Specs));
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
