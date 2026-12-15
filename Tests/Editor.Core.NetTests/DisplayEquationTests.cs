namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "Word's Display and inline equations": Insert › Equation and Alt+= make a Display equation on an empty
    // line and an inline one in text; Change to Display gives an equation in text a paragraph of its own in one undo
    // step; a Display equation alone in its paragraph is $$ on lines of its own in Markdown and math display="block" in
    // HTML, beside text it writes inline; a file keeps a $$ block's own lines and the equation stays editable.
    public class DisplayEquationTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // Fails if an equation on an empty line is inline, or one in text is Display (it would split the sentence).
        [Fact]
        [Trait("Priority", "P0")]
        public void An_equation_on_an_empty_line_is_display_and_one_in_text_is_inline()
        {
            var room = new Room("Energy ");
            var seat = room.At("A");
            room.Selects("A", 8, 8);
            seat.Execute(Commands.Equation("E"));
            seat.Execute(Commands.Enter);
            seat.Execute(Commands.Equation("x^2"));
            Assert.Equal("Energy $E$\n\n$$\nx^2\n$$", seat.Read(Markdown.Format).Text);
        }

        // Fails if Change to Display leaves the equation beside its text (it would write inline), takes more than one
        // undo step, or Change to Inline moves it.
        [Fact]
        [Trait("Priority", "P0")]
        public void Change_to_display_gives_the_equation_a_paragraph_of_its_own_in_one_undo_step()
        {
            var room = new Room("Energy ");
            var seat = room.At("A");
            room.Selects("A", 8, 8);
            seat.Execute(Commands.Equation("E"));
            seat.Execute(Commands.Type(" holds"));
            var id = EquationId(seat.Doc);

            seat.Execute(Commands.Display(Doc.Body, id, true));
            Assert.Equal("Energy \n\n$$\nE\n$$\n\n holds", seat.Read(Markdown.Format).Text);

            seat.Undo();
            Assert.Equal("Energy $E$ holds", seat.Read(Markdown.Format).Text);

            seat.Execute(Commands.Display(Doc.Body, id, true));
            seat.Execute(Commands.Display(Doc.Body, id, false));
            Assert.Equal("Energy \n\n$E$\n\n holds", seat.Read(Markdown.Format).Text);
        }

        // Fails if a file's $$ block on several lines is locked, read as text, or its bytes move on a save with no edit.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_file_keeps_a_display_blocks_own_lines_and_the_equation_stays_editable()
        {
            var file = "a\n\n$$\n\\int_0^1 x\\,dx\n= \\frac{1}{2}\n$$\n\nb\n";
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", file) }).Error);

            var shown = new List<Item>();
            foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Kind == ItemKind.Object && !Specs.IsHidden(item.Props)) shown.Add(item);
            Assert.Single(shown);
            Assert.Equal(Markdown.Equation, shown[0].Type);
            Assert.NotNull(shown[0].Props.Get(SpecTable.Display));
            Assert.Null(shown[0].Props.Get(SpecTable.Locked));
            Assert.Equal("\\int_0^1 x\\,dx = \\frac{1}{2}", ParaText.Source(seat.Doc, Doc.Body, shown[0], Specs));
            Assert.Equal(file, Layout.Save(file, seat.Doc, Specs));
        }

        // Fails if HTML drops Display both ways, or writes display="block" for an equation beside text.
        [Fact]
        [Trait("Priority", "P1")]
        public void Html_writes_and_reads_a_display_equation_as_math_display_block()
        {
            var html = new Html(AngleMarkup.Parse, Specs);
            var read = html.Read("<p>a <math><annotation encoding=\"application/x-tex\">y</annotation></math></p><p><math display=\"block\"><annotation encoding=\"application/x-tex\">x</annotation></math></p>");
            var doc = new Doc();
            var taken = new List<Editor.Core.Ops.Op>();
            var ids = new Ids("T");
            var items = new List<Item>();
            for (var i = 1; i < read.Items.Count; i++) items.Add(read.Items[i].Kind == ItemKind.Object ? Reconcile.Take(Doc.Body, read.Items[i], ids, taken) : read.Items[i]);
            new Editor.Core.Ops.InsertOp(Doc.Body, 1, items.ToArray()).Apply(doc, Specs, null);
            foreach (var op in taken) op.Apply(doc, Specs, null);

            var written = html.Write(doc.Open(Doc.Body), Specs, doc).Text;
            Assert.Contains("<p>a <math><semantics>", written);
            Assert.Contains("<p><math display=\"block\"><semantics>", written);
            Assert.Equal("a $y$\n\n$$\nx\n$$", Markdown.Write(doc.Open(Doc.Body), Specs, doc).Text);
        }

        // Review (#273, Markdown.cs:1577): an inline equation right before a digit ("Part $x^2$2") survives a save, its
        // digit written as its reference (a $ a digit follows closes no math); a typed "&#50;" stays text.
        // Fails if the writer drops the equation before a digit, or the reader takes a typed reference for a digit.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_equation_right_before_a_digit_survives_a_save_and_a_typed_reference_stays_text()
        {
            var room = new Room("Part 2 &#50;");
            var seat = room.At("A");
            room.Selects("A", 6, 6);
            seat.Execute(Commands.Equation("x^2"));
            var text = seat.Read(Markdown.Format).Text;
            Assert.Equal("Part $x^2$&#50; \\&#50;", text);

            var back = new Session("L", "user-L", new Doc(), 0, Specs);
            Assert.Null(back.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", text + "\n") }).Error);
            Assert.Equal(text, back.Read(Markdown.Format).Text);
            var items = back.Doc.Open(Doc.Body).Items;
            var eq = items.FindIndex(i => i.Type == Markdown.Equation);
            Assert.True(eq > 0);
            Assert.Equal("2", items[eq + 1].Text);
            Assert.Equal("Part ￼2 &#50;", ParaText.Text(back.Doc.Open(Doc.Body), 0, Specs));
        }

        private static string EquationId(Doc doc)
        {
            foreach (var item in doc.Open(Doc.Body).Items) if (item.Kind == ItemKind.Object && item.Type == Markdown.Equation) return item.Id;
            return null;
        }
    }
}
