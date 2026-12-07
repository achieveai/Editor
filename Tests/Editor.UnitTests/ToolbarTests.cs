namespace Editor.UnitTests
{
    using System.Web.Html;
    using Editor.Control;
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
            assert.Equal(seat.Selection.From.ToString() + ".." + seat.Selection.To.ToString(), "8..8", "the selection is a caret inside the link");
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
        private static string Linked(Session seat)
        {
            var items = seat.Doc.Open(Doc.Body).Items;
            var linked = "";
            for (var i = 0; i < items.Count; i++) if (items[i].Props.Get(SpecTable.Link) != null) linked += " " + i.ToString();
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
            assert.Equal(((SelectElement)bar.QuerySelector("[data-test=toolbar-list]")).SelectedIndex, 0, "the list menu shows No list");
            assert.Equal(Attribute(bar, "outdent", "aria-disabled"), "true", "no outdent at the first level");
            assert.Equal(Attribute(bar, "undo", "aria-disabled") + "|" + Attribute(bar, "redo", "aria-disabled"), "false|true", "undo has the bold; redo has nothing");
            assert.Equal(((SelectElement)bar.QuerySelector("[data-test=toolbar-style]")).SelectedIndex, 0, "the style menu shows Text");

            var list = (SelectElement)bar.QuerySelector("[data-test=toolbar-list]");
            list.SelectedIndex = 6;
            TestDom.Fire(list, "change", null, null);
            TestDom.Click(bar.QuerySelector("[data-test=toolbar-indent]"));
            var style = (SelectElement)bar.QuerySelector("[data-test=toolbar-style]");
            style.SelectedIndex = 2;
            TestDom.Fire(style, "change", null, null);
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.List) + "|" + Shape(seat, SpecTable.Level) + "|" + Shape(seat, SpecTable.Heading), "a)|2|2", "an a) item, one level in, heading 2");

            TestDom.Click(bar.QuerySelector("[data-test=toolbar-undo]"));
            relay.Drain();
            assert.Equal(Shape(seat, SpecTable.Heading), null, "undo takes the heading back");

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

        // An editor and its toolbar in the test page.
        private sealed class Mounted
        {
            public Element Surface;
            public Element Bar;
            private EditorControl editor;
            private EditorToolbar toolbar;

            public static Mounted On(Session seat)
            {
                var document = Window.Instance.Document;
                var mounted = new Mounted();
                mounted.Bar = document.CreateElement("div");
                mounted.Surface = document.CreateElement("div");
                document.Body.AppendChild(mounted.Bar);
                document.Body.AppendChild(mounted.Surface);
                mounted.editor = EditorControl.Mount(mounted.Surface, seat);
                mounted.toolbar = EditorToolbar.Mount(mounted.Bar, mounted.editor, false);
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
