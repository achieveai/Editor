namespace Editor.Control
{
    using System;
    using System.Collections.Generic;
    using System.Web;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// A formatting toolbar on a bar element: undo, redo, paragraph style, the marks (bold, italic,
    /// underline, strikethrough, superscript, subscript, highlight) and clear formatting, link, the list menu
    /// (bullets, or numbers by 1 a A i I with . ) or no suffix), quote and indent, and with inserts a
    /// table, an equation and a SMILES structure. A button shows the selection's look in aria-pressed,
    /// a menu in its choice. Buttons keep the editor's selection; the menus and the link box take focus
    /// and give it back. A command's note reaches the editor's <see cref="EditorControl.Notes"/>.
    /// </summary>
    public sealed class EditorToolbar
    {
        private readonly EditorControl editor;
        private readonly Session session;
        private readonly Element bar;
        private readonly List<Element> buttons = new List<Element>();
        private readonly List<Action> actions = new List<Action>();
        private readonly Element undo;
        private readonly Element redo;
        private readonly Element style;
        private readonly List<Element> marks = new List<Element>();
        private readonly Element link;
        private readonly Element list;
        private readonly Element quote;
        private readonly Element outdent;
        private readonly Element linkBox;
        private readonly Element linkInput;
        private readonly Action<Element, ElementEvent> press;
        private readonly Action<Element, ElementEvent> click;
        private readonly Action<Element, ElementEvent> styleChange;
        private readonly Action<Element, ElementEvent> listChange;
        private readonly Action<Element, ElementEvent> linkKey;
        private readonly Action<Element, ElementEvent> linkBoxKey;
        private readonly Action<Element, ElementEvent> linkBlur;
        private readonly Action<Element, ElementEvent> hostKey;
        private readonly Action<ElementEvent> selectionChange;
        private readonly Action<Touched> changed;
        private bool mounted = true;
        private bool refreshing;

        // The mark buttons' labels and titles, by SpecTable.Marks.
        private static readonly string[] MarkLabels = { "B", "I", "U", "S", "x²", "x₂", "H", "</>" };
        private static readonly string[] MarkTitles = { "Bold (Ctrl+B)", "Italic (Ctrl+I)", "Underline (Ctrl+U)", "Strikethrough (Ctrl+Shift+X)", "Superscript (Ctrl+.)", "Subscript (Ctrl+,)", "Highlight (Ctrl+Shift+H)", "Code (Ctrl+E)" };

        // The list menu's values, as SpecTable.List takes them, and their labels.
        private static readonly string[] ListValues = { "", "bullet", "number", "1)", "1", "a.", "a)", "a", "A.", "A)", "A", "i.", "i)", "i", "I.", "I)", "I" };
        private static readonly string[] ListLabels = { "No list", "• Bullets", "1. 2. 3.", "1) 2) 3)", "1 2 3", "a. b. c.", "a) b) c)", "a b c", "A. B. C.", "A) B) C)", "A B C", "i. ii. iii.", "i) ii) iii)", "i ii iii", "I. II. III.", "I) II) III)", "I II III" };

        private EditorToolbar(Element bar, EditorControl editor, bool inserts)
        {
            this.bar = bar;
            this.editor = editor;
            this.session = editor.Session;
            this.press = (element, evt) => evt.PreventDefault();
            this.click = this.OnClick;
            this.styleChange = this.OnStyle;
            this.listChange = this.OnList;
            this.linkKey = this.OnLinkKey;
            this.linkBoxKey = this.OnLinkBoxKey;
            this.linkBlur = (element, evt) =>
            {
                // Focus that moves inside the box, as Tab from the address to Apply, keeps it open.
                var next = DomShims.RelatedTarget(evt);
                if (next == null || !this.linkBox.Contains(next)) this.CloseLink(false);
            };
            this.hostKey = this.OnHostKey;
            this.selectionChange = evt => this.RefreshSoon();
            this.changed = touched => this.RefreshSoon();

            bar.SetAttribute("role", "toolbar");
            bar.SetAttribute("aria-label", "Formatting");
            bar.ClassList.Add("ed-toolbar");

            this.undo = this.Button("undo", "↶", "Undo (Ctrl+Z)", () => this.editor.Undo());
            this.redo = this.Button("redo", "↷", "Redo (Ctrl+Y)", () => this.editor.Redo());
            this.Gap();

            this.style = Add(bar, "select", "toolbar-style", null);
            this.style.SetAttribute("aria-label", "Paragraph style");
            this.style.ClassList.Add("ed-tool-style");
            this.style.SetAttribute("title", "Paragraph style");
            Option(this.style, "", "Text");
            for (var n = 1; n <= 3; n++) Option(this.style, n.ToString(), "Heading " + n.ToString());
            this.style.Bind("change", this.styleChange);
            this.Gap();

            for (var m = 0; m < SpecTable.Marks.Length; m++) this.marks.Add(this.MarkButton(m));

            this.Button("clear", "Tₓ", "Clear formatting (Ctrl+\\)", () => this.Run(Commands.Clear));
            this.link = this.Button("link", "Link", "Link (Ctrl+K)", this.OpenLink);
            this.Gap();

            // The list menu: an option's value is the list value it sets, "" none.
            this.list = Add(bar, "select", "toolbar-list", null);
            this.list.SetAttribute("aria-label", "List");
            this.list.SetAttribute("title", "List");
            this.list.ClassList.Add("ed-tool-style");
            for (var i = 0; i < ListValues.Length; i++) Option(this.list, ListValues[i], ListLabels[i]);
            this.list.Bind("change", this.listChange);
            this.quote = this.Button("quote", "❝", "Quote", () => this.Run(Commands.Block(SpecTable.Quote, SpecTable.On)));
            this.outdent = this.Button("outdent", "⇤", "Outdent", () => this.Run(Commands.Indent(-1)));
            this.Button("indent", "⇥", "Indent", () => this.Run(Commands.Indent(1)));

            if (inserts)
            {
                this.Gap();
                this.Button("table", "▦ Table", "Insert a 2 × 2 table", () => this.Run(Commands.Table(2, 2)));
                this.Button("equation", "∑ Equation", "Insert an equation", () =>
                {
                    this.editor.Insert(Commands.Object(Markdown.Equation, "x^2"));
                    this.RefreshSoon();
                });

                // A SMILES structure takes a paragraph of its own, as Markdown writes it (a fence).
                this.Button("chemistry", "⌬ Chemistry", "Insert a chemical structure (SMILES)", () =>
                {
                    this.editor.Insert(Commands.Object(Markdown.Smiles, "c1ccccc1O", null, true));
                    this.RefreshSoon();
                });
            }

            // The link box: an address and Enter applies it to the selection or the link at the caret;
            // an empty one takes the link off. Escape anywhere in it, or leaving it, closes it.
            this.linkBox = Add(bar, "span", "toolbar-link-box", null);
            this.linkBox.ClassList.Add("ed-link-box");
            this.linkBox.SetAttribute("hidden", "hidden");
            this.linkInput = Add(this.linkBox, "input", "toolbar-link-input", null);
            this.linkInput.SetAttribute("type", "text");
            this.linkInput.SetAttribute("aria-label", "Link address");
            this.linkInput.SetAttribute("placeholder", "https://…  (empty removes)");
            this.linkInput.Bind("keydown", this.linkKey);
            this.linkBox.Bind("keydown", this.linkBoxKey);
            this.linkBox.Bind("focusout", this.linkBlur);
            this.Button(this.linkBox, "link-apply", "Apply", "Apply the link (Enter)", () => this.ApplyLink(((InputElement)this.linkInput).Value));
            this.Button(this.linkBox, "link-remove", "Remove", "Remove the link", () => this.ApplyLink(""));

            editor.Host.Bind("keydown", this.hostKey);
            Window.Instance.Document.AddEventListener("selectionchange", this.selectionChange);
            this.session.Changed += this.changed;
            this.Refresh();
        }

        /// <summary>
        /// Builds the toolbar into <paramref name="bar"/> for <paramref name="editor"/>. With
        /// <paramref name="inserts"/> it also adds a table, an equation and a SMILES structure; leave them out where
        /// the host draws no equation.
        /// </summary>
        public static EditorToolbar Mount(Element bar, EditorControl editor, bool inserts)
        {
            return new EditorToolbar(bar, editor, inserts);
        }

        /// <summary>Stops listening and empties the bar.</summary>
        public void Unmount()
        {
            this.mounted = false;
            for (var i = 0; i < this.buttons.Count; i++)
            {
                this.buttons[i].UnBind("mousedown", this.press);
                this.buttons[i].UnBind("click", this.click);
            }

            this.style.UnBind("change", this.styleChange);
            this.list.UnBind("change", this.listChange);
            this.linkInput.UnBind("keydown", this.linkKey);
            this.linkBox.UnBind("keydown", this.linkBoxKey);
            this.linkBox.UnBind("focusout", this.linkBlur);
            this.editor.Host.UnBind("keydown", this.hostKey);
            Window.Instance.Document.RemoveEventListener("selectionchange", this.selectionChange);
            this.session.Changed -= this.changed;
            this.bar.InnerHTML = "";
        }

        private Element Button(string name, string label, string title, Action action)
        {
            return this.Button(this.bar, name, label, title, action);
        }

        // A press would take the selection out of the editor, so it is kept from the button.
        private Element Button(Element parent, string name, string label, string title, Action action)
        {
            var button = Add(parent, "button", "toolbar-" + name, label);
            button.SetAttribute("type", "button");
            button.SetAttribute("title", title);
            button.SetAttribute("aria-label", title);
            button.ClassList.Add("ed-tool");
            button.Bind("mousedown", this.press);
            button.Bind("click", this.click);
            this.buttons.Add(button);
            this.actions.Add(action);
            return button;
        }

        // Mark m's button. Its own method: Cs2Jsc shares a loop body's local among the closures
        // made in the loop, so each button would toggle the last mark (achieveai/NScript#176).
        private Element MarkButton(int m)
        {
            var key = SpecTable.Marks[m];
            var button = this.Button(key, MarkLabels[m], MarkTitles[m], () => this.Run(Commands.Toggle(key)));
            button.ClassList.Add("ed-tool-" + key);
            return button;
        }

        private void Gap()
        {
            Add(this.bar, "span", null, null).ClassList.Add("ed-tool-gap");
        }

        private static Element Add(Element parent, string tag, string test, string text)
        {
            var element = Window.Instance.Document.CreateElement(tag);
            if (test != null) element.SetAttribute("data-test", test);
            if (text != null) element.TextContent = text;
            parent.AppendChild(element);
            return element;
        }

        private static void Option(Element select, string value, string text)
        {
            Add(select, "option", null, text).SetAttribute("value", value);
        }

        private void OnClick(Element element, ElementEvent evt)
        {
            var at = this.buttons.IndexOf(element);
            if (at < 0 || element.GetAttribute("aria-disabled") == "true") return;
            this.actions[at]();
            this.RefreshSoon();
        }

        private void Run(Command command)
        {
            this.editor.Run(command);
            this.RefreshSoon();
        }

        private void OnStyle(Element element, ElementEvent evt)
        {
            // The options are Text, then Heading 1 to 3: an option's index is its level.
            var index = ((SelectElement)this.style).SelectedIndex;
            this.editor.Run(Commands.Block(SpecTable.Heading, index <= 0 ? null : index.ToString()));
            this.editor.Focus();
            this.RefreshSoon();
        }

        private void OnList(Element element, ElementEvent evt)
        {
            // An option's index is its value's in ListValues; the first is none.
            var index = ((SelectElement)this.list).SelectedIndex;
            this.editor.Run(Commands.Block(SpecTable.List, index <= 0 ? null : ListValues[index]));
            this.editor.Focus();
            this.RefreshSoon();
        }

        private void OnHostKey(Element element, ElementEvent evt)
        {
            if (!(evt.CtrlKey || evt.MetaKey) || evt.Key.ToLowerCase() != "k") return;
            evt.PreventDefault();
            this.OpenLink();
        }

        private void OpenLink()
        {
            this.editor.Sync();
            ((InputElement)this.linkInput).Value = this.LinkAt(this.LinkRun()) ?? "";
            this.linkBox.RemoveAttribute("hidden");
            this.link.SetAttribute("aria-expanded", "true");
            this.linkInput.Focus();
            ((InputElement)this.linkInput).Select();
        }

        // Enter in the address applies it; on Apply or Remove it is that button's click. Not
        // during an IME composition: there Enter commits the composition.
        private void OnLinkKey(Element element, ElementEvent evt)
        {
            if (evt.Key != "Enter" || DomShims.Composing(evt)) return;
            evt.PreventDefault();
            this.ApplyLink(((InputElement)this.linkInput).Value);
        }

        // Escape anywhere in the box, the address or a button, is the box's: a host that closes on
        // Escape keeps its file open. During an IME composition it gives up the composition, and
        // the box stays open.
        private void OnLinkBoxKey(Element element, ElementEvent evt)
        {
            if (evt.Key != "Escape") return;
            evt.StopPropagation();
            if (DomShims.Composing(evt)) return;
            evt.PreventDefault();
            this.CloseLink(true);
        }

        // A caret inside a link changes or removes that whole link; else the selection takes it.
        private void ApplyLink(string address)
        {
            var run = this.LinkRun();
            if (!run.SameAs(this.session.Selection)) this.session.Select(run);
            this.CloseLink(false);
            if (address.Trim().Length == 0) this.editor.Run(Commands.Mark(SpecTable.Link, null));
            else this.editor.Run(Commands.Link(address));
            this.editor.Focus();
            this.RefreshSoon();
        }

        private void CloseLink(bool focus)
        {
            if (this.linkBox.GetAttribute("hidden") != null) return;
            this.linkBox.SetAttribute("hidden", "hidden");
            this.link.SetAttribute("aria-expanded", "false");
            if (focus) this.editor.Focus();
        }

        // The selection, or with a caret beside a link, the whole run of that link.
        private Sel LinkRun()
        {
            var sel = this.session.Selection;
            if (sel.From < sel.To) return sel;

            var items = this.session.Doc.Open(sel.Path).Items;
            var at = sel.Head.Offset;
            var address = this.LinkAt(sel);
            if (address == null) return sel;

            var from = at;
            var to = at;
            while (from > 0 && items[from - 1].Props.Get(SpecTable.Link) == address) from--;
            while (to < items.Count && items[to].Props.Get(SpecTable.Link) == address) to++;
            return new Sel(new Pos(sel.Path, from, Bias.Before), new Pos(sel.Path, to, Bias.Before));
        }

        // The link of the selection's first text, or at a caret, of the text on either side of it.
        private string LinkAt(Sel sel)
        {
            var items = this.session.Doc.Open(sel.Path).Items;
            var specs = this.session.Specs;
            if (sel.From == sel.To)
            {
                var at = sel.From;
                var before = at > 0 ? items[at - 1].Props.Get(SpecTable.Link) : null;
                return before ?? (at < items.Count ? items[at].Props.Get(SpecTable.Link) : null);
            }

            for (var i = sel.From; i < sel.To; i++)
            {
                if (ParaText.IsText(items[i], specs)) return items[i].Props.Get(SpecTable.Link);
            }

            return null;
        }

        private void RefreshSoon()
        {
            if (this.refreshing) return;
            this.refreshing = true;

            // After the editor's own selectionchange: it reads the caret into the session first.
            Globals.SetTimeout(() =>
            {
                this.refreshing = false;
                if (this.mounted) this.Refresh();
            }, 0);
        }

        // Each control shows the selection's look: a mark over all its text (or the pending marks at
        // a caret), and a paragraph shape when every paragraph it touches has it.
        private void Refresh()
        {
            var sel = this.session.Selection;
            var specs = this.session.Specs;
            var flow = this.session.Doc.Open(sel.Path);

            Flag(this.undo, "aria-disabled", this.session.UndoDepth == 0);
            Flag(this.redo, "aria-disabled", this.session.RedoDepth == 0);
            for (var m = 0; m < this.marks.Count; m++) Flag(this.marks[m], "aria-pressed", this.Has(flow, sel, SpecTable.Marks[m]));
            Flag(this.link, "aria-pressed", this.LinkAt(sel) != null);

            var starts = ParaText.Starts(flow, specs);
            var first = ParaText.IndexAt(starts, sel.From);
            var last = ParaText.IndexAt(starts, sel.To);
            Flag(this.quote, "aria-pressed", Every(flow, starts, first, last, SpecTable.Quote, SpecTable.On, specs));
            Flag(this.outdent, "aria-disabled", Every(flow, starts, first, last, SpecTable.Level, null, specs));

            // A heading the menu does not list (4 to 6, from a file) shows as no choice.
            var heading = Shape(flow, starts[first], SpecTable.Heading, specs) ?? "";
            var index = heading == "" ? 0 : heading == "1" ? 1 : heading == "2" ? 2 : heading == "3" ? 3 : -1;
            if (Window.Instance.Document.ActiveElement != this.style) ((SelectElement)this.style).SelectedIndex = index;
            this.style.SetAttribute("data-value", heading);

            // Paragraphs of more than one list value, or a value the menu does not list, show no choice.
            var list = Shape(flow, starts[first], SpecTable.List, specs);
            var choice = -1;
            var uniform = Every(flow, starts, first, last, SpecTable.List, list, specs);
            for (var i = 0; i < ListValues.Length && uniform; i++) if (ListValues[i] == (list ?? "")) choice = i;
            if (Window.Instance.Document.ActiveElement != this.list) ((SelectElement)this.list).SelectedIndex = choice;
            this.list.SetAttribute("data-value", list ?? "");
        }

        private bool Has(Flow flow, Sel sel, string key)
        {
            var specs = this.session.Specs;
            if (sel.From == sel.To)
            {
                var look = this.session.Marks ?? ParaText.Look(flow, sel.From, sel.To, specs);
                return look.Get(key) != null;
            }

            var any = false;
            for (var i = sel.From; i < sel.To; i++)
            {
                if (!ParaText.IsText(flow.Items[i], specs)) continue;
                if (flow.Items[i].Props.Get(key) == null) return false;
                any = true;
            }

            return any;
        }

        private static bool Every(Flow flow, List<int> starts, int first, int last, string key, string value, SpecTable specs)
        {
            for (var p = first; p <= last; p++)
            {
                if (Shape(flow, starts[p], key, specs) != value) return false;
            }

            return true;
        }

        private static string Shape(Flow flow, int start, string key, SpecTable specs)
        {
            var head = ParaText.Head(flow, start, specs);
            return head < 0 ? null : flow.Items[head].Props.Get(key);
        }

        private static void Flag(Element element, string attribute, bool on)
        {
            element.SetAttribute(attribute, on ? "true" : "false");
        }
    }
}
