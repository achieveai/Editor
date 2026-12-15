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
        // level's default (1. a. i.) when it had its old level's default. Shift+Tab the same way back, and takes the items
        // below out with it (PR #284 round 3: no skipped level), so the last item then takes the sibling's "a.". Fails if
        // Tab leaves "1." at level 2, ignores a sibling's style, or overrides a chosen style with the default.
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_on_a_numbered_item_takes_the_numbering_of_its_new_level()
        {
            var seat = Listed("number:1", "number:1", "number:1", "A):1");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("number a. number A)", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("number a. a. A)", Lists(seat));

            seat.Execute(Commands.Indent(1));
            Assert.Equal("number a. i. A)", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(-1));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("number number a. A)", Lists(seat));
            Assert.Equal("1 1 2 1", Levels(seat));

            seat.Select(Sel.Caret(Doc.Body, 7));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("number number a. a.", Lists(seat));
            Assert.Equal("1 1 2 2", Levels(seat));
        }

        // PR #284 review (thread at awb.css:899): Tab takes a list item at most one level below the list item right above
        // it, as Markdown nests a list, so Legal never paints a parent no item holds (1.0.1.). A selection goes in
        // together, each item under the one above it as it will be. Fails if two Tabs take the second item to level 3
        // under a first-level item, or if the cap stops a real three-level chain.
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_takes_a_list_item_at_most_one_level_below_the_item_above_it()
        {
            var seat = Listed("legal:1", "legal:1", "legal:1");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1 2 1", Levels(seat));

            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            seat.Execute(Commands.Indent(1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1 2 3", Levels(seat));
            Assert.Equal("legal legal legal", Lists(seat));

            seat = Listed("number:1", "number:1", "number:1");
            seat.Select(new Sel(new Pos(Doc.Body, 3, Bias.Before), new Pos(Doc.Body, 5, Bias.Before)));
            seat.Execute(Commands.Indent(1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1 2 3", Levels(seat));
        }

        // PR #284 review (thread at Commands.cs:574): every Multilevel tile reads back from the list it numbered, so the
        // menu checks the tile picked and Tab follows it. A list keeps no outline of its own, so no two outlines may
        // number the first level alike. Fails if one does (1. ○ ■ beside 1. a. i. left two decimal items checked as
        // 1. a. i., and Tab gave "a." where the tile shows ○).
        [Fact]
        [Trait("Priority", "P1")]
        public void Every_multilevel_tile_reads_back_from_the_list_it_numbered()
        {
            for (var t = 0; t < SpecTable.Outlines.Length; t++)
            {
                var seat = Listed("number:1", "number:1");
                seat.Select(Sel.Caret(Doc.Body, 1));
                seat.Execute(Commands.Outline(t));
                var flow = seat.Doc.Open(Doc.Body);
                Assert.Equal(t, Commands.OutlineOf(flow, ParaText.Starts(flow, Specs), 1, Specs));

                seat.Select(Sel.Caret(Doc.Body, 3));
                seat.Execute(Commands.Indent(1));
                Assert.Equal(SpecTable.OutlineAt(t, 1) + " " + SpecTable.OutlineAt(t, 2), Lists(seat));
            }
        }

        // PR #284 review (thread at Commands.cs:597): a list's outline is read from its first-level items; a deeper item
        // alone names none, so Tab keeps the style the user chose for it. Fails if a value only an outline's deeper level
        // holds gives a lone deeper item that outline's next level: a level-2 "1." (A. 1. a)'s second) Tabbed to "a)", or
        // a Circle to another glyph.
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_keeps_a_deeper_items_own_style_when_no_first_level_item_names_an_outline()
        {
            var seat = Listed(":1", "number:2", "number:2");
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- number number", Lists(seat));

            seat = Listed(":1", "circle:2", "circle:2");
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- circle circle", Lists(seat));
            Assert.Equal("1 2 3", Levels(seat));

            seat = Listed("I.:1", "A.:2", "A.:2");
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("I. A. number", Lists(seat));
        }

        // PR #284 review rounds 3 and 4 (thread at Commands.cs:601): an outline picked on a deeper item alone is the
        // list's outline (SpecTable.ListOutline), so the menu checks that tile and Tab gives the outline's next level
        // (Roman on a level-2 item: A., then 1.; A. 1. a): 1., then a)). Fails if a list with no first-level item loses
        // the pick, so Tab keeps the value.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_outline_picked_on_a_deeper_item_alone_is_the_lists_and_Tab_follows_it()
        {
            for (var t = 0; t < SpecTable.Outlines.Length; t++)
            {
                var seat = Listed(":1", "number:2");
                seat.Select(Sel.Caret(Doc.Body, 3));
                seat.Execute(Commands.Outline(t));
                var flow = seat.Doc.Open(Doc.Body);
                Assert.Equal(t, Commands.OutlineOf(flow, ParaText.Starts(flow, Specs), 1, Specs));

                seat.Execute(Commands.Indent(1));
                Assert.Equal("- " + SpecTable.OutlineAt(t, 3), Lists(seat));
                Assert.Equal("1 3", Levels(seat));
            }
        }

        // PR #284 review round 4 (threads at Commands.cs:623, 635 and 634): Roman picked on a level-2 item alone stays the
        // list's outline through each Tab (A., then 1., then a)), as the gallery shows it; "A." or "1." chosen by hand is
        // no outline, so Tab keeps it; and a deeper "A." that two outlines fit names neither. Fails if the pick is lost
        // after the first Tab, or Roman is guessed from a hand-picked "A.".
        [Fact]
        [Trait("Priority", "P1")]
        public void A_picked_outline_holds_through_tab_and_a_hand_picked_value_names_none()
        {
            var seat = Listed(":1", "number:2");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Outline(3));
            Assert.Equal("- A.", Lists(seat));
            Assert.Equal(3, OutlineAt(seat, 1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- number", Lists(seat));
            Assert.Equal(3, OutlineAt(seat, 1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- a)", Lists(seat));
            Assert.Equal("1 4", Levels(seat));

            seat = Listed(":1", "number:2");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- number", Lists(seat));

            seat = Listed(":1", "number:2");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Outline(3));
            seat.Execute(Commands.ListStyle("A."));
            Assert.Equal(-1, OutlineAt(seat, 1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- A.", Lists(seat));

            seat = Listed(":1", "A.:7");
            seat.Select(Sel.Caret(Doc.Body, 3));
            Assert.Equal(-1, OutlineAt(seat, 1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("- A.", Lists(seat));
            Assert.Equal("1 8", Levels(seat));
        }

        // PR #284 review round 4 (threads at Commands.cs:553 and InputRuleTests.cs:315): Shift+Tab on Roman's second item
        // takes the items below out with it in Roman's numbering for their new levels, two of them here. Fails if a
        // moved item keeps its old level's value (1. under I.) or only the first one moves.
        [Fact]
        [Trait("Priority", "P1")]
        public void Shift_tab_gives_the_items_it_takes_out_the_lists_outline()
        {
            var seat = Listed("I.:1", "A.:2", "number:3");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("1 1 2", Levels(seat));
            Assert.Equal("I. I. A.", Lists(seat));

            seat = Listed("I.:1", "A.:2", "number:3", "a):4");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("1 1 2 3", Levels(seat));
            Assert.Equal("I. I. A. number", Lists(seat));
        }

        // The outline of the list around paragraph p.
        private static int OutlineAt(Session seat, int p)
        {
            var flow = seat.Doc.Open(Doc.Body);
            return Commands.OutlineOf(flow, ParaText.Starts(flow, Specs), p, Specs);
        }

        // PR #284 review round 3 (thread at Commands.cs:529): Shift+Tab takes the items after the selection out as far
        // as they must, so none sits more than one level below the list item above it and Legal paints no parent no item
        // holds (1. 1. 1.0.1.), and no further (a level-3 item under one now at level 2 stays). Each moved item takes its
        // new level's numbering. Fails if the third item stays at level 3.
        [Fact]
        [Trait("Priority", "P1")]
        public void Shift_tab_takes_the_items_below_out_so_no_level_is_skipped()
        {
            var seat = Listed("legal:1", "legal:2", "legal:3", "legal:3", "legal:2");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("1 1 2 3 2", Levels(seat));
            Assert.Equal("legal legal legal legal legal", Lists(seat));

            seat = Listed("number:1", "a.:2", "i.:3");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("1 1 2", Levels(seat));
            Assert.Equal("number number a.", Lists(seat));
        }

        // PR #284 review round 3 (thread at Commands.cs:653): bullets touching a numbered list, made numbered, stay a list
        // of their own: the next list's first item restarts (SpecTable.Restart), so it counts from 1 and a later
        // Multilevel or Numbering change of the first list leaves it alone. Enter after the restarting item makes an
        // item of the same list, and a change to a value the neighbour does not have marks nothing. Fails if the two
        // lists join (the second's restart lost, Legal on both).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_list_restyled_to_its_neighbours_value_stays_a_list_of_its_own()
        {
            var seat = Listed("bullet:1", "bullet:2", "number:1", "number:1");
            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.ListStyle("number"));
            Assert.Equal("number bullet number number", Lists(seat));
            Assert.Equal("- - on -", Restarts(seat));

            seat.Execute(Commands.Outline(2));
            Assert.Equal("legal legal number number", Lists(seat));
            seat.Execute(Commands.ListStyle("I."));
            Assert.Equal("I. legal number number", Lists(seat));
            var flow = seat.Doc.Open(Doc.Body);
            Assert.Equal(0, Commands.OutlineOf(flow, ParaText.Starts(flow, Specs), 2, Specs));

            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Enter);
            Assert.Equal("I. legal number number number", Lists(seat));
            Assert.Equal("- - on - -", Restarts(seat));

            seat = Listed("bullet:1", "number:1");
            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.ListStyle("a."));
            Assert.Equal("- -", Restarts(seat));
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.ListStyle("a."));
            Assert.Equal("a. a.", Lists(seat));
            Assert.Equal("- on", Restarts(seat));
        }

        // PR #284 review round 5 (thread at Commands.cs:719): Tab on a first-level item that starts a list of its own hands
        // its restart to the next first-level item of that list, so that item still never joins the list above, and Legal
        // on it leaves the list above alone. Fails if the restart stays on the item that went in (D joins A's list).
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_on_a_restarting_item_keeps_the_next_items_apart()
        {
            var seat = Listed("number:1", "I.:2", "number:1", "number:1");
            new SetOp(Doc.Body, 4, 6, SpecTable.Restart, SpecTable.On).Apply(seat.Doc, Specs, null);
            Assert.Equal("- - on -", Restarts(seat));
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1 2 2 1", Levels(seat));
            Assert.Equal("- - - on", Restarts(seat));

            seat.Select(Sel.Caret(Doc.Body, 7));
            seat.Execute(Commands.Outline(2));
            Assert.Equal("number I. I. legal", Lists(seat));
        }

        // PR #284 round 6: Tab hands a restart only to a first-level item of the restarting item's own list. A bulleted
        // D after a numbered C is a list of its own already, so it gets no restart, and the file says nothing of one.
        // Fails if the handoff marks the next first-level item whatever its list.
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_hands_a_restart_to_no_item_of_another_list()
        {
            var seat = Listed("number:1", "I.:2", "number:1", "bullet:1");
            new SetOp(Doc.Body, 4, 6, SpecTable.Restart, SpecTable.On).Apply(seat.Doc, Specs, null);
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1 2 2 1", Levels(seat));
            Assert.Equal("-", Restarts(seat).Split(' ')[3]);
            Assert.DoesNotContain("restart", Markdown.Write(seat.Doc.Open(Doc.Body), Specs).Text);
        }

        // PR #284 round 6: a restarting C with no first-level item of its list after it (plain text or the end of the
        // document next) keeps its restart while Tab puts it deeper, so Shift+Tab brings it back still starting at 1, and
        // Legal on it leaves A and B alone. Fails if Tab drops the restart with no item to take it.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData(false)]
        [InlineData(true)]
        public void Tab_then_shift_tab_keeps_a_restart_no_item_can_take(bool text)
        {
            var seat = text ? Listed("number:1", "I.:2", "number:1", ":1") : Listed("number:1", "I.:2", "number:1");
            new SetOp(Doc.Body, 4, 6, SpecTable.Restart, SpecTable.On).Apply(seat.Doc, Specs, null);
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.StartsWith("1 2 2", Levels(seat));
            seat.Execute(Commands.Indent(-1));
            Assert.StartsWith("1 2 1", Levels(seat));
            Assert.StartsWith("- - on", Restarts(seat));
            Assert.Contains("<!-- list: restart -->", Markdown.Write(seat.Doc.Open(Doc.Body), Specs).Text);

            seat.Execute(Commands.ListStyle("legal"));
            Assert.StartsWith("number I. legal", Lists(seat));
        }

        // PR #284 round 9: Tab on C in A (1.), B (I., deeper), C (Legal, first level), D puts C under A. A decimal D, which
        // started a list of its own after C, keeps starting one (it reads 1, and a list pick on it leaves A alone); a bullet
        // D joins nothing and stays unmarked; a Legal D, in C's own list, takes C's restart. Fails if Tab lets D join A.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData(true, "number", "- - on on")]
        [InlineData(false, "number", "- - - on")]
        [InlineData(true, "bullet", "- - on -")]
        [InlineData(true, "legal", "- - - on")]
        public void Tab_keeps_the_next_list_apart_from_the_list_above(bool restart, string d, string restarts)
        {
            var seat = Listed("number:1", "I.:2", "legal:1", d + ":1");
            if (restart) new SetOp(Doc.Body, 4, 6, SpecTable.Restart, SpecTable.On).Apply(seat.Doc, Specs, null);
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1 2 2 1", Levels(seat));
            Assert.Equal(restarts, Restarts(seat));
            if (d != "number") return;

            Assert.Contains("<!-- list: restart -->", Markdown.Write(seat.Doc.Open(Doc.Body), Specs).Text);
            seat.Select(Sel.Caret(Doc.Body, 7));
            seat.Execute(Commands.ListStyle("I."));
            Assert.Equal("number", Lists(seat).Split(' ')[0]);
            Assert.Equal("I.", Lists(seat).Split(' ')[3]);
        }

        // PR #284 round 9: Numbering None on an item that keeps a restart unread while deeper drops it, so numbering put
        // back later joins the list above as asked. Fails if None leaves the restart to come back.
        [Fact]
        [Trait("Priority", "P1")]
        public void Numbering_none_drops_a_kept_restart()
        {
            var seat = Listed("number:1", "I.:2", "number:1");
            new SetOp(Doc.Body, 4, 6, SpecTable.Restart, SpecTable.On).Apply(seat.Doc, Specs, null);
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            seat.Execute(Commands.ListStyle(null));
            seat.Execute(Commands.Indent(-1));
            seat.Execute(Commands.ListStyle("number"));
            Assert.Equal("1 2 1", Levels(seat));
            Assert.Equal("- - -", Restarts(seat));
            Assert.DoesNotContain("restart", Markdown.Write(seat.Doc.Open(Doc.Body), Specs).Text);
        }

        // PR #284 round 10: seat A tabs C (the round 9 case, so Tab restarts D) while seat B takes D's list off, by
        // Numbering None or Backspace. B's clear wins over A's automatic restart in either delivery order, so numbering put
        // back on D joins A. Fails if the restart survives on D.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("A", false)]
        [InlineData("B", false)]
        [InlineData("A", true)]
        [InlineData("B", true)]
        public void A_list_taken_off_by_another_seat_keeps_no_restart_from_a_tab(string firstIn, bool backspace)
        {
            var room = new Room(
                "A\nB\nC\nD",
                new SetOp(Doc.Body, 0, 2, SpecTable.List, "number"),
                new SetOp(Doc.Body, 2, 4, SpecTable.List, "I."),
                new SetOp(Doc.Body, 2, 4, SpecTable.Level, SpecTable.LevelValue(2)),
                new SetOp(Doc.Body, 4, 6, SpecTable.List, "legal"),
                new SetOp(Doc.Body, 6, 8, SpecTable.List, "number"));
            room.Stall("A");
            room.Stall("B");
            room.Selects("A", 5, 5);
            room.At("A").Execute(Commands.Indent(1));
            room.Selects("B", 7, 7);
            room.At("B").Execute(backspace ? Commands.Backspace : Commands.ListStyle(null));
            room.Unstall(firstIn);
            room.Unstall(firstIn == "A" ? "B" : "A");

            room.AllRead("A¶B¶C¶D", 3);
            Assert.Equal("-; -; -; -", room.Shapes(SpecTable.Restart));
            Assert.Equal("number; I.; I.; -", room.Shapes(SpecTable.List));

            room.At("B").Execute(Commands.ListStyle("number"));
            room.AllRead("A¶B¶C¶D", 4);
            Assert.Equal("-; -; -; -", room.Shapes(SpecTable.Restart));
        }

        // PR #284 round 11: None (Numbering or Multilevel List) on plain text changes nothing, so it records no step: Redo
        // still brings back an undone edit. Fails if None sends a restart clear where no list is taken off.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData(false)]
        [InlineData(true)]
        public void None_on_plain_text_keeps_undo_and_redo(bool multilevel)
        {
            var seat = Listed(":1");
            seat.Select(Sel.Caret(Doc.Body, 2));
            seat.Execute(Commands.Type("x"));
            seat.Undo();
            var undo = seat.UndoDepth;
            seat.Execute(multilevel ? Commands.Outline(-1) : Commands.ListStyle(null));
            Assert.Equal(undo, seat.UndoDepth);
            Assert.Equal(1, seat.RedoDepth);
            seat.Redo();
            Assert.Equal("Ax", ParaText.Text(seat.Doc.Open(Doc.Body), ParaText.Starts(seat.Doc.Open(Doc.Body), Specs)[0], Specs));
        }

        // Each paragraph's restart, "on" or "-", by spaces.
        private static string Restarts(Session seat)
        {
            var flow = seat.Doc.Open(Doc.Body);
            var marks = new System.Collections.Generic.List<string>();
            foreach (var start in ParaText.Starts(flow, Specs)) marks.Add(flow.Items[ParaText.Head(flow, start, Specs)].Props.Get(SpecTable.Restart) != null ? "on" : "-");
            return string.Join(" ", marks);
        }

        // Gautam 2026-12-13, "showcasing templated multi level lists": the Multilevel List menu puts an outline on the
        // whole list around the caret, each item its level's value; on paragraphs that are no list items it makes them
        // items of that outline at their levels; None takes only the selection off. Fails if the menu sets one level only,
        // ignores an item's level, or reaches past the list.
        [Fact]
        [Trait("Priority", "P1")]
        public void The_multilevel_menu_numbers_each_level_of_the_list_by_its_outline()
        {
            var seat = Listed("number:1", "number:2", "number:3", "number:1", ":1", ":2");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Outline(3));
            Assert.Equal("I. A. number I. - -", Lists(seat));

            seat.Select(new Sel(new Pos(Doc.Body, 9, Bias.Before), new Pos(Doc.Body, 11, Bias.Before)));
            seat.Execute(Commands.Outline(2));
            Assert.Equal("I. A. number I. legal legal", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.Outline(-1));
            Assert.Equal("- A. number I. legal legal", Lists(seat));
        }

        // Seen in the playground 2026-12-13: its bullet list touches a numbered one, and the Multilevel menu showed None
        // and would have numbered both. A first-level item of another value starts another list, for the outline, its
        // menu and the list menu alike. Fails if either menu reaches into the neighbouring list.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_bulleted_list_and_a_numbered_one_that_touch_are_two_lists()
        {
            var seat = Listed("bullet:1", "bullet:2", "bullet:3", "number:1", "number:1");
            var flow = seat.Doc.Open(Doc.Body);
            Assert.Equal(SpecTable.Outlines.Length - 1, Commands.OutlineOf(flow, ParaText.Starts(flow, Specs), 1, Specs));
            Assert.Equal(0, Commands.OutlineOf(flow, ParaText.Starts(flow, Specs), 4, Specs));

            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Outline(3));
            Assert.Equal("I. A. number number number", Lists(seat));

            seat.Select(Sel.Caret(Doc.Body, 9));
            seat.Execute(Commands.ListStyle("a)"));
            Assert.Equal("I. A. number a) a)", Lists(seat));
        }

        // Tab follows the list's outline: the first Multilevel outline every item fits. A lone "1)" list goes on as 1) a)
        // i), "I. A." as I. A. 1., legal stays legal; a Bullet Library glyph (arrow) begins no outline, so it stays.
        // Fails if Tab gives a templated list the default 1. a. i. or turns the arrow into another glyph.
        [Fact]
        [Trait("Priority", "P1")]
        public void Tab_follows_the_lists_multilevel_outline()
        {
            var seat = Listed("1):1", "1):1", "1):1");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("1) a) i)", Lists(seat));

            seat = Listed("I.:1", "A.:2", "A.:2");
            seat.Select(Sel.Caret(Doc.Body, 5));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("I. A. number", Lists(seat));
            seat.Execute(Commands.Indent(-1));
            seat.Execute(Commands.Indent(-1));
            Assert.Equal("I. A. I.", Lists(seat));

            seat = Listed("legal:1", "legal:1");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("legal legal", Lists(seat));

            seat = Listed("arrow:1", "arrow:1");
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Commands.Indent(1));
            Assert.Equal("arrow arrow", Lists(seat));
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

        // Each paragraph's level, 1 to 9, by spaces.
        private static string Levels(Session seat)
        {
            var flow = seat.Doc.Open(Doc.Body);
            var levels = new System.Collections.Generic.List<string>();
            foreach (var start in ParaText.Starts(flow, Specs)) levels.Add(SpecTable.LevelOf(flow.Items[ParaText.Head(flow, start, Specs)].Props.Get(SpecTable.Level)).ToString());
            return string.Join(" ", levels);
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
