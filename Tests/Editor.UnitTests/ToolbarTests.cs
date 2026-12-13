namespace Editor.UnitTests
{
    using System.Web.Html;
    using Editor.Control;
    using Editor.Control.Dom;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>The formatting toolbar (EditorToolbar) on a mounted editor.</summary>
    [TestFixture]
    public class ToolbarTests
    {
        // Break 0, "Hello" 1-5, " " 6, "big" 7-9, " " 10, "world" 11-15.
        private const string Seed = "Hello big world";

        // Regression (hand test of the playground): Ctrl+K right after a click opened the link box
        // on the selection from before the click, because the key came ahead of the click's
        // selectionchange. The box must read the browser's caret first. Fails if OpenLink does not
        // Sync: the box shows no address and the new one is refused ("Select the text to link").
        [Test]
        public static void The_link_box_reads_the_browser_caret_first_and_changes_the_whole_link_at_it(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Link("https://a.example"));
            Select(seat, 1, 1);
            relay.Drain();
            var mounted = Mounted.On(seat);

            // The browser's caret moves into "big", and no selectionchange has come yet.
            TestDom.Move(mounted.Surface.QuerySelector("[data-link]").FirstChild, 1);
            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-link]"));
            var input = (InputElement)mounted.Bar.QuerySelector("[data-test=toolbar-link-input]");
            assert.Equal(input.Value, "https://a.example", "the box shows the link at the caret");

            input.Value = "https://b.example";
            assert.IsTrue(TestDom.Key(input, "Enter", false), "Enter is the box's");
            relay.Drain();
            var items = seat.Doc.Open(Doc.Body).Items;
            assert.Equal(items[7].Props.Get(SpecTable.Link) + "|" + items[9].Props.Get(SpecTable.Link), "https://b.example|https://b.example", "the whole link has the new address");
            assert.IsTrue(items[6].Props.Get(SpecTable.Link) == null && items[10].Props.Get(SpecTable.Link) == null, "and nothing around it");
            assert.IsTrue(mounted.Bar.QuerySelector("[data-test=toolbar-link-box]").GetAttribute("hidden") != null, "the box closes");
            mounted.Clear();
        }

        // PR #229 review: Ctrl+K, Escape and the empty-address remove had no test. Ctrl+K opens the
        // box on the link at the caret, Escape closes it and changes nothing, and Enter on an empty
        // address takes the whole link off. Fails if a key is left to the browser, Escape keeps the
        // box open or changes the link, or an empty address leaves the link.
        [Test]
        public static void Ctrl_K_opens_the_link_box_Escape_closes_it_and_an_empty_address_removes_the_link(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Link("https://a.example"));
            relay.Drain();
            var mounted = Mounted.On(seat);
            var box = mounted.Bar.QuerySelector("[data-test=toolbar-link-box]");
            var input = (InputElement)mounted.Bar.QuerySelector("[data-test=toolbar-link-input]");

            TestDom.Move(mounted.Surface.QuerySelector("[data-link]").FirstChild, 1);
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "k", false), "Ctrl+K is the editor's");
            assert.IsTrue(box.GetAttribute("hidden") == null, "the box opens");
            assert.Equal(input.Value, "https://a.example", "on the link at the caret");
            input.Value = "https://ignored.example";
            assert.IsTrue(TestDom.Key(input, "Escape", false), "Escape is the box's");
            assert.IsTrue(box.GetAttribute("hidden") != null, "Escape closes the box");
            relay.Drain();
            assert.Equal(seat.Doc.Open(Doc.Body).Items[8].Props.Get(SpecTable.Link), "https://a.example", "and changes nothing");

            TestDom.Move(mounted.Surface.QuerySelector("[data-link]").FirstChild, 1);
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "k", false), "Ctrl+K opens it again");
            input.Value = "  ";
            assert.IsTrue(TestDom.Key(input, "Enter", false), "Enter is the box's");
            relay.Drain();
            var items = seat.Doc.Open(Doc.Body).Items;
            assert.IsTrue(items[7].Props.Get(SpecTable.Link) == null && items[9].Props.Get(SpecTable.Link) == null, "an empty address takes the whole link off");
            mounted.Clear();
        }

        // PR #229 review (thread at EditorToolbar.cs:267): the Remove button had no test. A caret
        // inside a link and no selection, the box opened on it, then a click on Remove takes the
        // whole link off, whatever the address box holds, and closes the box. Fails if Remove
        // acts on the caret alone (part of the link stays), applies the typed address, or
        // touches the text around the link.
        [Test]
        public static void Remove_in_the_link_box_takes_the_whole_link_at_the_caret_off(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Link("https://a.example"));
            Select(seat, 1, 1);
            relay.Drain();
            var mounted = Mounted.On(seat);
            var box = mounted.Bar.QuerySelector("[data-test=toolbar-link-box]");
            var input = (InputElement)mounted.Bar.QuerySelector("[data-test=toolbar-link-input]");
            assert.Equal(Linked(seat), " 7 8 9", "\"big\" is a link");

            TestDom.Move(mounted.Surface.QuerySelector("[data-link]").FirstChild, 1);
            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-link]"));
            assert.Equal(input.Value, "https://a.example", "the box opens on the link at the caret");
            assert.Equal(seat.Selection.From + ".." + seat.Selection.To, "8..8", "the selection is a caret inside the link");
            input.Value = "https://ignored.example";

            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-link-remove]"));
            relay.Drain();
            assert.Equal(Linked(seat), "", "the whole link is off, and no new one is set");
            assert.Equal(ParaText.Text(seat.Doc.Open(Doc.Body), 0, seat.Specs), Seed, "the text is as it was");
            assert.IsTrue(mounted.Surface.QuerySelector("[data-link]") == null, "and no link is drawn");
            assert.IsTrue(box.GetAttribute("hidden") != null, "the box closes");
            mounted.Clear();
        }

        // PR #229 review: Tab from the link address hid the box, Apply with it, because the
        // address's blur closed it. Now only focus leaving the box closes it. Tab is the browser's
        // focus move, so the test moves the focus as Tab does (focus() gives the same blur and
        // focusout, with Apply as the related target). Fails if the box closes on the way to
        // Apply, if Apply does not set the link, or if focus leaving the box keeps it open.
        [Test]
        public static void Tab_from_the_link_address_reaches_Apply_and_Apply_sets_the_link(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            var mounted = Mounted.On(seat);
            var box = mounted.Bar.QuerySelector("[data-test=toolbar-link-box]");
            var input = (InputElement)mounted.Bar.QuerySelector("[data-test=toolbar-link-input]");
            var apply = mounted.Bar.QuerySelector("[data-test=toolbar-link-apply]");
            var text = mounted.Surface.FirstChild.FirstChild.FirstChild;
            mounted.Surface.Focus();
            TestDom.Span(text, 6, text, 9);

            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "k", false), "Ctrl+K is the editor's");
            assert.IsTrue(Window.Instance.Document.ActiveElement == input, "the address has the focus");
            input.Value = "https://b.example";
            apply.Focus();
            assert.IsTrue(Window.Instance.Document.ActiveElement == apply, "Tab reaches Apply");
            assert.IsTrue(box.GetAttribute("hidden") == null, "and the box stays open");

            TestDom.Click(apply);
            relay.Drain();
            var items = seat.Doc.Open(Doc.Body).Items;
            assert.Equal(items[7].Props.Get(SpecTable.Link) + " " + items[9].Props.Get(SpecTable.Link), "https://b.example https://b.example", "Apply links the selection");
            assert.IsTrue(box.GetAttribute("hidden") != null, "and closes the box");

            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "k", false), "Ctrl+K opens it again");
            mounted.Surface.Focus();
            assert.IsTrue(box.GetAttribute("hidden") != null, "focus leaving the box closes it");
            mounted.Clear();
        }

        // PR #229 review (thread at EditorToolbar.cs:141): Escape on Apply or Remove went on to the
        // host, which closes its file tab on Escape, and left the box open. Escape is now the whole
        // box's; Enter stays the address's. During an IME composition Escape and Enter are the IME's:
        // the box stays open and applies nothing. Fails if Escape on Apply, Remove or the address
        // reaches the document, keeps the box open or links anything, or a composing key closes the
        // box or links any item (PR #229 review, thread at ToolbarTests.cs:157: not only Items[8]).
        [Test]
        public static void Escape_on_the_link_box_s_buttons_closes_it_and_keys_during_a_composition_are_the_IME_s(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            var mounted = Mounted.On(seat);
            var box = mounted.Bar.QuerySelector("[data-test=toolbar-link-box]");
            var input = (InputElement)mounted.Bar.QuerySelector("[data-test=toolbar-link-input]");
            var text = mounted.Surface.FirstChild.FirstChild.FirstChild;
            mounted.Surface.Focus();
            TestDom.Span(text, 6, text, 9);

            foreach (var name in new[] { "toolbar-link-apply", "toolbar-link-remove", "toolbar-link-input" })
            {
                assert.IsTrue(TestDom.Ctrl(mounted.Surface, "k", false), "Ctrl+K opens the box");
                input.Value = "https://b.example";
                var item = mounted.Bar.QuerySelector("[data-test=" + name + "]");
                item.Focus();
                assert.Equal(TestDom.KeyHeard(item, "Escape", false), "stopped|kept", "Escape on " + name + " is the box's and stays out of the host");
                relay.Drain();
                assert.IsTrue(box.GetAttribute("hidden") != null, "and closes the box");
                assert.IsTrue(Window.Instance.Document.ActiveElement == mounted.Surface, "the editor has the focus back");
                assert.Equal(Linked(seat), "", "Escape on " + name + " links nothing");
            }

            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "k", false), "Ctrl+K opens the box again");
            input.Value = "https://b.example";
            assert.Equal(TestDom.KeyHeard(input, "Escape", true), "native|kept", "Escape during a composition is the IME's, and stays out of the host");
            assert.IsTrue(box.GetAttribute("hidden") == null, "the box stays open");
            assert.Equal(TestDom.KeyHeard(input, "Enter", true), "native|bubbled", "Enter during a composition is the IME's");
            relay.Drain();
            assert.IsTrue(box.GetAttribute("hidden") == null, "the box stays open");
            assert.Equal(Linked(seat), "", "and no item of the body is linked");
            mounted.Clear();
        }

        // The indexes of the body's items that carry a link, by spaces; "" for none.
        // Word's table picker and the Line button. The Table button opens a 10 by 8 grid under it; pointing at a cell
        // names its size; the arrows walk the grid by cell and by row; a click inserts a table of that size and closes
        // the grid. Line puts a horizontal line in. Fails if Table inserts a fixed 2 x 2 table, the grid has another
        // size, Up and Down move one cell (a list) instead of one row, the inserted table is not the cell's size, the
        // grid stays open, or Line inserts nothing.
        [Test]
        public static void The_table_grid_inserts_the_size_pointed_at_and_Line_inserts_a_line(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 16, 16);
            var mounted = Mounted.On(seat, true);
            var document = Window.Instance.Document;

            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-table]"));
            var cells = document.QuerySelectorAll("[data-test=toolbar-table-menu] [data-test=toolbar-table-cell]");
            assert.Equal(cells.Length, 80, "the grid is 10 by 8");
            var three = document.QuerySelector("[data-test=toolbar-table-cell][data-rows='2'][data-cols='3']");
            TestDom.Mouse(three, "mouseover");
            assert.Equal(document.QuerySelector("[data-test=toolbar-table-size]").TextContent, "3 × 2 table", "pointing names the size");

            cells[0].As<Element>().Focus();
            var keys = new[] { "ArrowRight", "ArrowRight", "ArrowDown" };
            foreach (var key in keys) assert.IsTrue(TestDom.Key(document.ActiveElement, key, false), key + " is the grid's");
            assert.Equal(document.ActiveElement, three, "two right and one down is the 3 x 2 cell");

            TestDom.Click(three);
            relay.Drain();
            assert.Equal(document.QuerySelector("[data-test=toolbar-table-menu]"), null, "the grid closes");
            TableGrid grid = null;
            foreach (var item in seat.Doc.Open(Doc.Body).Items)
            {
                if (item.Type == TableGrid.Type && !seat.Specs.IsHidden(item.Props)) grid = TableGrid.Of(seat.Doc, Doc.Body + "/" + item.Id, seat.Specs);
            }
            assert.Equal(grid == null ? "none" : grid.Rows.Count + "x" + grid.Cols.Count, "2x3", "a table of 2 rows and 3 columns");

            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-rule]"));
            relay.Drain();
            assert.Equal(mounted.Surface.QuerySelectorAll("[data-test=object][data-type=rule]").Length, 1, "Line puts a line in");
            mounted.Clear();
        }

        // The Symbol grid types a symbol at the caret, as a key would. Fails if the grid does not open from the Symbol
        // button, Down does not move one row of ten, a click types nothing or another symbol, or the grid stays open.
        [Test]
        public static void The_symbol_grid_types_the_symbol_at_the_caret(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 16, 16);
            var mounted = Mounted.On(seat, true);
            var document = Window.Instance.Document;

            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-symbol]"));
            var cells = document.QuerySelectorAll("[data-test=toolbar-symbol-menu] [data-test=toolbar-symbol-cell]");
            assert.IsTrue(cells.Length >= 60, "the grid opens with its symbols");
            cells[0].As<Element>().Focus();
            assert.IsTrue(TestDom.Key(document.ActiveElement, "ArrowDown", false), "Down is the grid's");
            assert.Equal(document.ActiveElement, cells[10].As<Element>(), "Down moves one row of ten");

            var pi = document.QuerySelector("[data-test=toolbar-symbol-cell][title='π']");
            TestDom.Click(pi);
            relay.Drain();
            assert.Equal(seat.Doc.Open(Doc.Body).Items[16].Text, "π", "the symbol goes in at the caret");
            assert.Equal(document.QuerySelector("[data-test=toolbar-symbol-menu]"), null, "the grid closes");
            mounted.Clear();
        }

        // Word's Bullet Library: the ▾ beside Bullets opens None and a tile per bullet style; a tile sets that style on
        // the paragraph, and Bullets shows pressed for any bullet style. Fails if the ▾ toggles bullets instead of
        // opening the library, a tile sets another value, the library stays open, or Bullets is not pressed for a
        // chosen style.
        [Test]
        public static void The_bullet_library_sets_a_bullet_style(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 3, 3);
            var mounted = Mounted.On(seat);
            var document = Window.Instance.Document;

            TestDom.Click(mounted.Bar.QuerySelector("[data-test=toolbar-bullets-menu]"));
            assert.Equal(document.QuerySelectorAll("[data-test=toolbar-bullet-item]").Length, 7, "None and six bullet styles");
            assert.Equal(Shape(seat, SpecTable.List), null, "opening the library changes nothing");
            TestDom.Click(document.QuerySelector("[data-test=toolbar-bullet-item][data-value=square]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.List), "square", "the tile sets its style");
            assert.Equal(document.QuerySelector("[data-test=toolbar-bullets-menu-list]"), null, "the library closes");
            mounted.Clear();

            var again = Mounted.On(seat);
            assert.Equal(Attribute(again.Bar, "bullets", "aria-pressed"), "true", "Bullets shows pressed for any bullet style");
            again.Clear();
        }

        // The styles gallery's paragraph styles set as Word's do: Title is a heading value, Quote takes the heading
        // off and puts the quote on, Normal takes both off, and a second press keeps the style. The tile of the
        // paragraph's style shows pressed. Fails if a tile toggles its style off, Quote keeps the heading, Normal
        // keeps the quote, or the pressed tile is not the paragraph's style.
        [Test]
        public static void The_styles_gallery_sets_paragraph_styles_as_Word_does(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 3, 3);
            var mounted = Mounted.On(seat);
            var bar = mounted.Bar;

            TestDom.Click(bar.QuerySelector("[data-test=toolbar-style-4]"));
            relay.Drain();
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-style-4]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.Heading), SpecTable.Title, "Title, twice, is still a title");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-style-6]"));
            relay.Drain();
            assert.Equal((Shape(seat, SpecTable.Heading) ?? "") + "|" + (Shape(seat, SpecTable.Quote) ?? ""), "|" + SpecTable.On, "Quote takes the title off");
            mounted.Clear();

            var again = Mounted.On(seat);
            assert.Equal(Attribute(again.Bar, "style-6", "aria-pressed") + "|" + Attribute(again.Bar, "style-0", "aria-pressed"), "true|false", "the Quote tile shows pressed");
            TestDom.Click(again.Bar.QuerySelector("[data-test=toolbar-style-0]"));
            relay.Drain();
            assert.Equal((Shape(seat, SpecTable.Heading) ?? "") + "|" + (Shape(seat, SpecTable.Quote) ?? ""), "|", "Normal takes the quote off");
            again.Clear();
        }

        private static string Linked(Session seat)
        {
            var items = seat.Doc.Open(Doc.Body).Items;
            var linked = "";
            for (var i = 0; i < items.Count; i++) if (items[i].Props.Get(SpecTable.Link) != null) linked += " " + i;
            return linked;
        }

        // The toolbar's contract: each control shows the selection's look when mounted, and its
        // buttons run their command on the editor's selection; Unmount empties the bar. Fails if
        // Refresh reads the wrong look, or a button runs a different command.
        [Test]
        public static void Buttons_show_the_selection_look_and_run_their_command(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Toggle(SpecTable.Bold));
            relay.Drain();
            var mounted = Mounted.On(seat);
            var bar = mounted.Bar;

            assert.Equal(Attribute(bar, "bold", "aria-pressed"), "true", "bold shows pressed over bold text");
            assert.Equal(Attribute(bar, "list", "data-value") + "|" + Attribute(bar, "bullets", "aria-pressed"), "|false", "the numbering and bullets show no list");
            assert.Equal(Attribute(bar, "outdent", "aria-disabled"), "true", "no outdent at the first level");
            assert.Equal(Attribute(bar, "undo", "aria-disabled") + "|" + Attribute(bar, "redo", "aria-disabled"), "false|true", "undo has the bold; redo has nothing");
            assert.Equal(((SelectElement)bar.QuerySelector("[data-test=toolbar-style]")).SelectedIndex, 0, "the style menu shows Text");

            TestDom.Click(bar.QuerySelector("[data-test=toolbar-list]"));
            TestDom.Click(Window.Instance.Document.QuerySelector("[data-test=toolbar-list-menu] [data-value=\"a)\"]"));
            assert.Equal(Window.Instance.Document.QuerySelectorAll("[data-test=toolbar-list-menu]").Length, 0, "an item closes the numbering menu");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-indent]"));
            var style = (SelectElement)bar.QuerySelector("[data-test=toolbar-style]");
            style.SelectedIndex = 2;
            TestDom.Fire(style, "change", null, null);
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.List) + "|" + Shape(seat, SpecTable.Level) + "|" + Shape(seat, SpecTable.Heading), "a)|2|2", "an a) item, one level in, heading 2");

            TestDom.Click(bar.QuerySelector("[data-test=toolbar-bullets]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.List), "bullet", "Bullets makes it a bullet item");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-bullets]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.List), null, "Bullets again takes the list off");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-style-0]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.Heading), null, "the Normal tile makes it body text");

            TestDom.Click(bar.QuerySelector("[data-test=toolbar-undo]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.Heading), "2", "undo takes the Normal tile back");

            mounted.Clear();
            assert.Equal(bar.ChildNodes.Length, 0, "Unmount empties the bar");
        }

        // PR #229 marks: a mark button shows its mark pressed over text that has it, and each
        // button and key runs Toggle with its own mark: Ctrl+I, Ctrl+Shift+X, Ctrl+. and Ctrl+,
        // (subscript takes superscript off), Ctrl+E (code); Clear (its button, and Ctrl+\\) takes
        // them all off, code too.
        // Fails if a button or key runs another mark, a key is left to the browser, or Clear
        // misses one.
        [Test]
        public static void Mark_buttons_and_keys_toggle_their_mark_and_Clear_takes_them_off(Assert assert)
        {
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            Select(seat, 7, 10);
            seat.Execute(Commands.Toggle(SpecTable.Italic));
            relay.Drain();
            var mounted = Mounted.On(seat);
            var bar = mounted.Bar;
            assert.Equal(Attribute(bar, "italic", "aria-pressed") + "|" + Attribute(bar, "underline", "aria-pressed"), "true|false", "italic shows pressed over italic text, underline does not");

            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "i", false), "Ctrl+I is the editor's");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-underline]"));
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-highlight]"));
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "X", true), "Ctrl+Shift+X is the editor's");
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, ".", false), "Ctrl+. is the editor's");
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, ",", false), "Ctrl+, is the editor's");
            relay.Drain();
            assert.Equal(Looks(seat, 8), "highlight strike sub underline", "italic off; underline, highlight, strikethrough and subscript on");

            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "e", false), "Ctrl+E is the editor's");
            relay.Drain();
            assert.Equal(Looks(seat, 8), "code highlight strike sub underline", "Ctrl+E turns code on");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-code]"));
            relay.Drain();
            assert.Equal(Looks(seat, 8), "highlight strike sub underline", "the code button turns it off");
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-code]"));

            TestDom.Click(bar.QuerySelector("[data-test=toolbar-sup]"));
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-clear]"));
            relay.Drain();
            assert.Equal(Looks(seat, 8), "", "Clear takes every mark off");

            // Ctrl+\\ is Clear too: marks put back on go again.
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-highlight]"));
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "u", false), "Ctrl+U is the editor's");
            relay.Drain();
            assert.Equal(Looks(seat, 8), "highlight underline", "highlight and underline are on again");
            assert.IsTrue(TestDom.Ctrl(mounted.Surface, "\\", false), "Ctrl+\\ is the editor's");
            relay.Drain();
            assert.Equal(Looks(seat, 8), "", "Ctrl+\\ takes every mark off");
            mounted.Clear();
        }

        // The keys of an item's properties, sorted, joined by spaces.
        private static string Looks(Session seat, int at)
        {
            var props = seat.Doc.Open(Doc.Body).Items[at].Props;
            var keys = new System.Collections.Generic.List<string>();
            for (var i = 0; i < props.Count; i++) keys.Add(props.KeyAt(i));
            keys.Sort((a, b) => string.Compare(a, b));
            var joined = "";
            for (var i = 0; i < keys.Count; i++) joined += (i == 0 ? "" : " ") + keys[i];
            return joined;
        }

        private static string Attribute(Element bar, string name, string attribute)
        {
            return bar.QuerySelector("[data-test=toolbar-" + name + "]").GetAttribute(attribute);
        }

        // A paragraph property of the seed's one paragraph.
        private static string Shape(Session seat, string key)
        {
            var flow = seat.Doc.Open(Doc.Body);
            var head = ParaText.Head(flow, ParaText.Starts(flow, seat.Specs)[0], seat.Specs);
            return head < 0 ? null : flow.Items[head].Props.Get(key);
        }

        private static void Select(Session seat, int from, int to)
        {
            seat.Select(new Sel(new Pos(Doc.Body, from, Bias.Before), new Pos(Doc.Body, to, Bias.Before)));
        }

        // Ruling (Amendment 2): a picture is fitted at its longest side of 1600 px by a lower JPEG quality before a
        // smaller size, and one that fits as it is stays as it is (a screenshot stays sharp). Fails if a 2,000 px photo
        // comes out larger than 1,600 px, over the cap, not a JPEG, or smaller than 1,600 px (the size went down while a
        // lower quality would have fitted), or if a small picture that fits is re-encoded.
        [Test]
        public static void A_picture_is_fitted_to_1600_px_by_quality_before_size_and_a_small_one_stays_as_it_is(Assert assert)
        {
            var done = assert.Async(1);
            var photo = Noisy(2000, 1500, 96);
            var small = Noisy(40, 30, 48);
            var smallUrl = DomShims.DataUrl(small, "image/png", 1);
            Loaded(DomShims.DataUrl(photo, "image/png", 1), (image, url) =>
            {
                var fitted = ImageFile.Fit(image, url, SpecTable.PictureUnits);
                assert.IsTrue(SpecTable.SafeImage(fitted, SpecTable.PictureUnits) && fitted.IndexOf("data:image/jpeg;") == 0, "the photo fits the cap as a JPEG");
                Loaded(fitted, (shown, same) =>
                {
                    assert.Equal(shown.NaturalWidth + "x" + shown.NaturalHeight, "1600x1200", "its longest side is 1600 px: the quality went down first");
                    Loaded(smallUrl, (tiny, tinyUrl) =>
                    {
                        assert.Equal(ImageFile.Fit(tiny, tinyUrl, SpecTable.ImageUnits), smallUrl, "a picture that fits stays as it is");
                        done();
                    });
                });
            });
        }

        // Ruling (critic N1, Amendment 2): only the toolbar's inserts take a pasted picture file, and only when the
        // paste's html keeps nothing; the product's Edit mode (no inserts) has no Image button. Fails if the bar
        // without inserts has an Image button or takes the picture, if a picture with nothing else is not put in as
        // an image, or if a table copied with a picture of it (as Excel copies a range) goes in as the picture.
        [Test]
        public static void Only_the_inserts_take_a_pasted_picture_and_a_table_with_a_picture_stays_a_table(Assert assert)
        {
            var done = assert.Async(1);
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            seat.Html = new Editor.Core.Formats.Html(Editor.Control.Dom.DomMarkup.Parse, seat.Specs);
            var plain = Mounted.On(seat);
            assert.Equal(plain.Bar.QuerySelector("[data-test=toolbar-image]"), null, "no Image button without the inserts");
            TestDom.PngFile(Noisy(40, 30, 48), "shot.png", file =>
            {
                Select(seat, 6, 6);
                TestDom.PastePicture(plain.Surface, file, null);
                plain.Clear();
                var withInserts = Mounted.On(seat, true);
                assert.IsTrue(withInserts.Bar.QuerySelector("[data-test=toolbar-image]") != null, "the inserts have an Image button");
                Select(seat, 6, 6);
                TestDom.PastePicture(withInserts.Surface, file, "<table><tr><td>A1</td><td>B1</td></tr></table>");
                Select(seat, 1, 1);
                assert.IsTrue(TestDom.PastePicture(withInserts.Surface, file, null), "the paste is the editor's");
                System.Web.Globals.SetTimeout(() =>
                {
                    relay.Drain();
                    var kinds = "";
                    foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Kind == ItemKind.Object) kinds += item.Type + " ";
                    assert.Equal(kinds, "image table ", "the picture alone went in as an image, the table with a picture as a table");
                    withInserts.Clear();
                    done();
                }, 300);
            });
        }

        // Review F-011: a browser's or Office's "Copy image" puts the picture file on the clipboard with html whose <img>
        // points at another host. That html keeps nothing (the editor keeps no remote picture), so the picture file goes
        // in, as a data image. Fails if the router takes the picture only when the html is empty.
        [Test]
        public static void A_copied_image_whose_html_keeps_nothing_goes_in_as_the_picture(Assert assert)
        {
            var done = assert.Async(1);
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            seat.Html = new Editor.Core.Formats.Html(Editor.Control.Dom.DomMarkup.Parse, seat.Specs);
            var html = "<meta charset=\"utf-8\"><img src=\"https://example.com/shot.png\" alt=\"shot\">";
            var kept = 0;
            foreach (var item in seat.Html.Read(html).Items) if (item.Kind != ItemKind.Break) kept++;
            assert.Equal(kept, 0, "the copied html reads to nothing");
            TestDom.PngFile(Noisy(40, 30, 48), "shot.png", file =>
            {
                var mounted = Mounted.On(seat, true);
                Select(seat, 1, 1);
                assert.IsTrue(TestDom.PastePicture(mounted.Surface, file, html), "the paste is the editor's");
                System.Web.Globals.SetTimeout(() =>
                {
                    relay.Drain();
                    var srcs = "";
                    foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Type == "image") srcs += (item.Props.Get("src").IndexOf("data:image/") == 0 ? "data" : item.Props.Get("src")) + " ";
                    assert.Equal(srcs, "data ", "the picture file went in as a data image");
                    mounted.Clear();
                    done();
                }, 300);
            });
        }

        // Tester round 3, D-R3-1: a .png whose bytes are no picture went in as a broken image (the browser's 86x25
        // placeholder) with its bytes in the resources block. The insert refuses it with the note a .txt gets. Fails if
        // ImageFile gives a file the browser cannot draw to the insert as it was read.
        [Test]
        public static void A_png_that_is_no_picture_is_refused_with_a_note(Assert assert)
        {
            var done = assert.Async(1);
            var relay = new Relay(Seed, 1);
            var seat = relay.Seats[0];
            var mounted = Mounted.On(seat, true);
            Select(seat, 6, 6);
            assert.IsTrue(TestDom.PastePicture(mounted.Surface, TestDom.TextFile("broken.png", "image/png", "notapng"), null), "the paste is the editor's");
            System.Web.Globals.SetTimeout(() =>
            {
                relay.Drain();
                var kinds = "";
                foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Kind == ItemKind.Object) kinds += item.Type + " ";
                assert.Equal(kinds, "", "nothing goes in");
                assert.Equal(seat.Status, Commands.ImageSource, "and the note says why");
                mounted.Clear();
                done();
            }, 300);
        }

        // A w by h picture: grey with noise of this amplitude, the same every time.
        private static CanvasElement Noisy(int width, int height, int amplitude)
        {
            var canvas = (CanvasElement)Window.Instance.Document.CreateElement("canvas");
            canvas.Width = width;
            canvas.Height = height;
            var pixels = TestDom.Pixels(canvas);
            var bytes = TestDom.Bytes(pixels);
            var seed = 1.0;
            for (var i = 0; i < bytes.Length; i++)
            {
                seed = (seed * 1103515245 + 12345) % 2147483648;
                bytes[i] = i % 4 == 3 ? 255 : 128 + (int)(seed % amplitude) - amplitude / 2;
            }

            TestDom.Draw(canvas, pixels);
            return canvas;
        }

        // The picture at this data: URL once loaded, with the URL.
        private static void Loaded(string url, System.Action<ImageElement, string> then)
        {
            var image = (ImageElement)Window.Instance.Document.CreateElement("img");
            image.OnLoad += (element, evt) => then(image, url);
            image.Src = url;
        }

        // An editor and its toolbar in the test page.
        private sealed class Mounted
        {
            public Element Surface;
            public Element Bar;
            private EditorControl editor;
            private EditorToolbar toolbar;

            public static Mounted On(Session seat)
            {
                return On(seat, false);
            }

            public static Mounted On(Session seat, bool inserts)
            {
                var document = Window.Instance.Document;
                var mounted = new Mounted();
                mounted.Bar = document.CreateElement("div");
                mounted.Surface = document.CreateElement("div");
                document.Body.AppendChild(mounted.Bar);
                document.Body.AppendChild(mounted.Surface);
                mounted.editor = EditorControl.Mount(mounted.Surface, seat);
                mounted.toolbar = EditorToolbar.Mount(mounted.Bar, mounted.editor, inserts);
                return mounted;
            }

            public void Clear()
            {
                this.toolbar.Unmount();
                this.editor.Unmount();
                this.Surface.ParentNode.RemoveChild(this.Surface);
                this.Bar.ParentNode.RemoveChild(this.Bar);
            }
        }
    }
}
