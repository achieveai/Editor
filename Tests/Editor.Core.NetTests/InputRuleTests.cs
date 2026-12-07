namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "input rules": a space typed after a prefix at a paragraph's start makes its shape,
    // in one undo step that hides the prefix.
    public class InputRuleTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // On the -1 line (its first break hidden), text typed at the line's start
        // goes in ahead of that break, at item 0: "-" at 0, " " at 1, the hidden break at 2. The
        // rule must hide both: the line is a bullet "X", Read gives "- X", one undo brings back
        // the literal "- X", and a second the "X" alone. Fails if the rule's hide starts after
        // item 0 (the "-" stays: "-X"), or, with the prefix after the hidden break, hides that
        // break too (its own undo could then never bring it back).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_rule_on_the_line_ahead_of_a_hidden_first_break_hides_the_whole_prefix()
        {
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("X", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            var seat = new Session("A", "user-A", doc, 0, Specs);

            seat.ReadBack(Doc.Body, -1, "-X", 1);
            seat.ReadBack(Doc.Body, -1, "- X", 2);
            var flow = seat.Doc.Open(Doc.Body);
            Assert.Equal("-", flow.Items[0].Text);

            var rule = Commands.InputRule(seat.Doc, seat.Selection, seat.Specs);
            Assert.NotNull(rule);
            seat.Execute(rule);
            Assert.Equal("X", ParaText.Text(flow, -1, Specs));
            Assert.Equal("bullet", flow.Items[ParaText.Head(flow, -1, Specs)].Props.Get(SpecTable.List));
            Assert.Equal("- X", seat.Read(Markdown.Format).Text);

            seat.Undo();
            Assert.Equal("- X", ParaText.Text(flow, -1, Specs));
            Assert.Null(flow.Items[ParaText.Head(flow, -1, Specs)].Props.Get(SpecTable.List));
            Assert.True(Specs.IsHidden(flow.Items[ParaText.Head(flow, -1, Specs)].Props), "the line's first break stays hidden");

            seat.Undo();
            Assert.Equal("X", ParaText.Text(flow, -1, Specs));

            // The prefix after the hidden break: "-" was there, the space is typed after it. The
            // break keeps its own hide and gets the list, and no hide of the rule's.
            doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("-X", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            seat = new Session("A", "user-A", doc, 0, Specs);
            seat.ReadBack(Doc.Body, -1, "- X", 2);
            flow = seat.Doc.Open(Doc.Body);
            seat.Execute(Commands.InputRule(seat.Doc, seat.Selection, seat.Specs));
            Assert.Equal("X", ParaText.Text(flow, -1, Specs));
            Assert.Equal("- X", seat.Read(Markdown.Format).Text);
            Assert.Equal(2, flow.Items[0].Props.Count);
        }

        // Step 6, rows 6-3, 6-5 and 6-6: the six-row table. A space typed
        // after just "- " or "* ", "1. ", "> ", or 1 to 6 # at a paragraph's start sets its shape,
        // even one it has (a rule never toggles), in one undo step that brings the prefix back.
        // Nothing else is a rule: a prefix after other text, 7 #, # with no space, another number,
        // a selection, an object before the caret. Fails if a row is dropped or gives another
        // property, if the heading level is miscounted, if the rule toggles a shape off as Block
        // does, or if it matches anywhere but at the paragraph's start.
        [Fact]
        [Trait("Priority", "P1")]
        public void The_rule_table_sets_a_shape_for_its_six_prefixes_and_for_nothing_else()
        {
            Assert.Equal("- X", Ruled(Props.Empty, "- "));
            Assert.Equal("- X", Ruled(Props.Empty, "* "));
            Assert.Equal("1. X", Ruled(Props.Empty, "1. "));
            Assert.Equal("> X", Ruled(Props.Empty, "> "));
            Assert.Equal("# X", Ruled(Props.Empty, "# "));
            Assert.Equal("### X", Ruled(Props.Empty, "### "));
            Assert.Equal("###### X", Ruled(Props.Empty, "###### "));

            // A rule sets: "- " in a bullet leaves a bullet, "1. " makes it a number.
            var bullet = Props.Empty.With(SpecTable.List, "bullet");
            Assert.Equal("- X", Ruled(bullet, "- "));
            Assert.Equal("1. X", Ruled(bullet, "1. "));

            foreach (var typed in new[] { "a - ", "a * ", " - ", "-- ", "####### ", "#x ", "2. " })
            {
                Assert.True(Rule(typed + "X", typed.Length, typed.Length) == null, "\"" + typed + "\" is no rule");
            }

            Assert.Null(Rule("- X", 2, 3));
            var note = new Doc();
            new InsertOp(Doc.Body, 1, new[] { Item.OfObject("n1", "note", Props.Empty) }).Apply(note, Specs, null);
            new InsertOp(Doc.Body, 2, Item.Chars("- X", Props.Empty)).Apply(note, Specs, null);
            Assert.Null(Commands.InputRule(note, Sel.Caret(Doc.Body, 4), Specs));
        }

        // The body as Markdown once the rule of typed + "X", with the caret after typed, has run
        // in a first paragraph of this shape. The rule must be one undo step that gives back the
        // text as it was.
        private static string Ruled(Props shape, string typed)
        {
            var doc = new Doc();
            for (var i = 0; i < shape.Count; i++) new SetOp(Doc.Body, 0, 1, shape.KeyAt(i), shape.ValueAt(i)).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 1, Item.Chars(typed + "X", Props.Empty)).Apply(doc, Specs, null);
            var seat = new Session("A", "user-A", doc, 0, Specs);
            var before = seat.Read(Markdown.Format).Text;
            seat.Select(Sel.Caret(Doc.Body, 1 + typed.Length));
            var rule = Commands.InputRule(seat.Doc, seat.Selection, seat.Specs);
            Assert.True(rule != null, "\"" + typed + "\" is a rule");
            seat.Execute(rule);
            var after = seat.Read(Markdown.Format).Text;
            Assert.Equal(1, seat.UndoDepth);
            seat.Undo();
            Assert.Equal(before, seat.Read(Markdown.Format).Text);
            return after;
        }

        // The rule for one paragraph of text, with the selection from and to, counted in the text.
        private static Command Rule(string text, int from, int to)
        {
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars(text, Props.Empty)).Apply(doc, Specs, null);
            return Commands.InputRule(doc, new Sel(new Pos(Doc.Body, 1 + from, Bias.Before), new Pos(Doc.Body, 1 + to, Bias.Before)), Specs);
        }
    }
}
