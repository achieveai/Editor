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

        // Typed list markers as Word reads them: a first marker of any counter (1 a A i I, "." or ")") starts that list, and a
        // later one goes on from the paragraph above only when that is the same list. Fails if a counter or suffix is
        // dropped or swapped, if "2. " starts a list on its own, joins a list of another suffix or a bullet, or if "v. "
        // after a roman list is read as a letter.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_typed_first_marker_starts_its_list_and_a_later_one_goes_on_from_the_same_list_above()
        {
            foreach (var row in new[] { "1. |number", "1) |1)", "a. |a.", "a) |a)", "A. |A.", "i. |i.", "I) |I)" })
            {
                var cut = row.IndexOf("|");
                Assert.Equal(row.Substring(cut + 1), ListAfter(null, row.Substring(0, cut)));
            }

            Assert.Equal("number", ListAfter("number", "2. "));
            Assert.Equal("number", ListAfter("number", "12. "));
            Assert.Equal("a)", ListAfter("a)", "c) "));
            Assert.Equal("i.", ListAfter("i.", "iv. "));
            Assert.Equal("i.", ListAfter("i.", "v. "));
            Assert.Equal("a.", ListAfter("a.", "v. "));
            foreach (var row in new[] { "|2. ", "number|2) ", "bullet|2. ", "|v. ", "|ab. ", "|1 ", "a.|B. " })
            {
                var cut = row.IndexOf("|");
                var above = cut == 0 ? null : row.Substring(0, cut);
                Assert.True(ListAfter(above, row.Substring(cut + 1)) == null, "\"" + row + "\" makes no list");
            }
        }

        // Backspace at the start of a list item's text, as in Word: first the list goes (the level stays), then a level
        // out, then the paragraphs join. Fails if Backspace joins at once, drops the level with the list, or never joins.
        [Fact]
        [Trait("Priority", "P1")]
        public void Backspace_at_a_list_items_start_takes_the_list_off_then_a_level_out_then_joins()
        {
            var doc = TwoParagraphs("Item");
            new SetOp(Doc.Body, 6, 11, SpecTable.List, "bullet").Apply(doc, Specs, null);
            new SetOp(Doc.Body, 6, 11, SpecTable.Level, SpecTable.LevelValue(2)).Apply(doc, Specs, null);
            var seat = new Session("A", "user-A", doc, 0, Specs);
            seat.Select(Sel.Caret(Doc.Body, 7));
            var flow = seat.Doc.Open(Doc.Body);

            seat.Execute(Commands.Backspace);
            Assert.Null(flow.Items[6].Props.Get(SpecTable.List));
            Assert.Equal(SpecTable.LevelValue(2), flow.Items[6].Props.Get(SpecTable.Level));
            Assert.Equal("Item", ParaText.Text(flow, 6, Specs));

            seat.Execute(Commands.Backspace);
            Assert.Null(flow.Items[6].Props.Get(SpecTable.Level));
            Assert.Equal("Item", ParaText.Text(flow, 6, Specs));

            seat.Execute(Commands.Backspace);
            Assert.Equal("AboveItem", ParaText.Text(flow, 0, Specs));
        }

        // Gautam 2026-12-11, "it's not easy to change numbering style of nested list": the list menu on one item sets its
        // whole level in that list, as Word does; other levels keep theirs, and No list takes only the selection off.
        // Fails if the menu sets only the caret's item, crosses into other levels, or clears the whole list.
        [Fact]
        [Trait("Priority", "P1")]
        public void The_list_menu_sets_the_numbering_of_the_items_level_across_its_list()
        {
            var seat = Listed("number:1", "a.:2", "a.:2", "number:1", "a.:2", ":1", "a.:2");
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.ListStyle("i)"));
            Assert.Equal("number i) i) number i) - a.", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.ListStyle("bullet"));
            Assert.Equal("bullet i) i) bullet i) - a.", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.ListStyle(null));
            Assert.Equal("bullet i) - bullet i) - a.", Lists(seat));
        }

        // Tab on a numbered item takes its new level's numbering, as in Word: the item before it at that level, else the
        // level's default (1. a. i.) when it had its old level's default. Shift+Tab the same way back. A style the user
        // chose stays when no item above shows the level. Fails if Tab leaves "1." at level 2, ignores a sibling's style,
        // or overrides a chosen style with the default.
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_on_a_numbered_item_takes_the_numbering_of_its_new_level()
        {
            var seat = Listed("number:1", "number:1", "number:1", "A):1");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("number a. number A)", Lists(seat));

            seat.Execute(Commands.Indent(1));
            Assert.Equal("number i. number A)", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("number i. a. A)", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(-1));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("number number a. A)", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 7));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("number number a. a.", Lists(seat));
        }

        // A seat on one-letter paragraphs, each "list:level" (an empty list for none): paragraph k's break at 2k, its
        // letter at 2k + 1.
        private static Session Listed(params string[] shapes)
        {
            var doc = new Doc();
            for (var k = 0; k < shapes.Length; k++)
            {
                if (k > 0) new InsertOp(Doc.Body, 2 * k, new[] { Item.OfBreak(Props.Empty) }).Apply(doc, Specs, null);
                new InsertOp(Doc.Body, 2 * k + 1, Item.Chars(((char)('A' + k)).ToString(), Props.Empty)).Apply(doc, Specs, null);
            }

            for (var k = 0; k < shapes.Length; k++)
            {
                var cut = shapes[k].IndexOf(":");
                var list = shapes[k].Substring(0, cut);
                if (list.Length > 0) new SetOp(Doc.Body, 2 * k, 2 * k + 2, SpecTable.List, list).Apply(doc, Specs, null);
                var level = int.Parse(shapes[k].Substring(cut + 1));
                if (level > 1) new SetOp(Doc.Body, 2 * k, 2 * k + 2, SpecTable.Level, SpecTable.LevelValue(level)).Apply(doc, Specs, null);
            }

            return new Session("A", "user-A", doc, 0, Specs);
        }

        // Each paragraph's list, "-" for none, by spaces.
        private static string Lists(Session seat)
        {
            var flow = seat.Doc.Open(Doc.Body);
            var starts = ParaText.Starts(flow, Specs);
            var lists = new System.Collections.Generic.List<string>();
            foreach (var start in starts) lists.Add(flow.Items[ParaText.Head(flow, start, Specs)].Props.Get(SpecTable.List) ?? "-");
            return string.Join(" ", lists);
        }

        // A paragraph "Above" (items 1-5, break 0) and one of text (break 6, its text from 7).
        private static Doc TwoParagraphs(string text)
        {
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("Above", Props.Empty)).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 6, new[] { Item.OfBreak(Props.Empty) }).Apply(doc, Specs, null);
            new InsertOp(Doc.Body, 7, Item.Chars(text, Props.Empty)).Apply(doc, Specs, null);
            return doc;
        }

        // The second paragraph's list once typed + "X" there ran its rule, with "Above" a list of above (or none). Null when
        // no rule applies.
        private static string ListAfter(string above, string typed)
        {
            var doc = TwoParagraphs(typed + "X");
            if (above != null) new SetOp(Doc.Body, 0, 6, SpecTable.List, above).Apply(doc, Specs, null);
            var seat = new Session("A", "user-A", doc, 0, Specs);
            seat.Select(Sel.Caret(Doc.Body, 7 + typed.Length));
            var rule = Commands.InputRule(seat.Doc, seat.Selection, seat.Specs);
            if (rule == null) return null;
            seat.Execute(rule);
            var flow = seat.Doc.Open(Doc.Body);
            Assert.Equal("X", ParaText.Text(flow, 6, Specs));
            return flow.Items[6].Props.Get(SpecTable.List);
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
