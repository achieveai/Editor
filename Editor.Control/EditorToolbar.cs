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
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// A formatting toolbar on a bar element, in labelled groups as Word's ribbon has them: Undo (undo, redo),
    /// Clipboard (paste, cut, copy), Font (the marks and clear formatting), Paragraph (bullets, the numbering menu,
    /// outdent, indent, quote), Styles (a gallery of the paragraph styles) and Insert (link, and with inserts a table,
    /// a picture, an equation and a SMILES structure). Where the bar is too narrow, groups give up labels and then
    /// buttons to their own ⋯ menu, in a fixed order, and below that the bar is one row (the mini toolbar); spare width
    /// shows more styles. A button shows the selection's look in aria-pressed. Buttons and menu items keep the
    /// editor's selection; the link box takes focus and gives it back. A command's note reaches the editor's
    /// <see cref="EditorControl.Notes"/>.
    /// </summary>
    public sealed partial class EditorToolbar
    {
        // A refused clipboard read (no permission, or no clipboard API): the key still works.
        internal const string PasteRefused = "The browser did not let the toolbar read the clipboard: press Ctrl+V to paste";
        internal const string ClipRefused = "The browser refused: press Ctrl+X or Ctrl+C";

        private readonly EditorControl editor;
        private readonly Session session;
        private readonly Element bar;
        private readonly bool inserts;

        // The equation is Insert's only command (the product's Edit mode).
        private readonly bool equationOnly;
        private readonly ToolbarMenu menu;
        private readonly List<Element> buttons = new List<Element>();
        private readonly List<Action> actions = new List<Action>();
        private readonly List<Element> groups = new List<Element>();
        private readonly List<Element> tiles = new List<Element>();
        private readonly Element undo;
        private readonly Element redo;
        private readonly Element style;
        private readonly List<Element> marks = new List<Element>();
        private readonly Element clear;
        private readonly Element paste;
        private readonly Element cut;
        private readonly Element copy;
        private readonly Element link;
        private readonly Element bullets;
        private readonly Element list;
        private readonly Element quote;
        private readonly Element outdent;
        private readonly Element styleUp;
        private readonly Element styleDown;
        private readonly Element mode;
        private readonly Element table;
        private readonly Element image;
        private readonly Element equation;
        private readonly Element chemistry;
        private readonly Element line;
        private readonly Element bulletMenu;
        private readonly Element multilevel;
        private readonly Element symbol;
        private readonly Element linkBox;
        private readonly Element linkInput;
        private readonly Element picker;
        private readonly Action<Element, ElementEvent> press;
        private readonly Action<Element, ElementEvent> click;
        private readonly Action<Element, ElementEvent> styleChange;
        private readonly Action<Element, ElementEvent> linkKey;
        private readonly Action<Element, ElementEvent> linkBoxKey;
        private readonly Action<Element, ElementEvent> linkBlur;
        private readonly Action<Element, ElementEvent> hostKey;
        private readonly Action<Element, ElementEvent> barKey;
        private readonly Action<Element, ElementEvent> picked;
        private readonly Action<ElementEvent> selectionChange;
        private readonly Action<Touched> changed;
        private bool mounted = true;
        private bool refreshing;

        // The marks, by SpecTable.Marks: names and keys for titles and menus, a text label or an icon.
        private static readonly string[] MarkNames = { "Bold", "Italic", "Underline", "Strikethrough", "Superscript", "Subscript", "Highlight", "Code" };
        private static readonly string[] MarkKeys = { "Ctrl+B", "Ctrl+I", "Ctrl+U", "Ctrl+Shift+X", "Ctrl+.", "Ctrl+,", "Ctrl+Shift+H", "Ctrl+E" };
        private static readonly string[] MarkLabels = { "B", "I", "U", "S", null, null, null, null };
        private static readonly string[] MarkIcons = { null, null, null, null, ToolbarIcons.Sup, ToolbarIcons.Sub, ToolbarIcons.Highlight, ToolbarIcons.Code };

        // The list values the numbering menu sets (SpecTable.List), from index 2; 0 is none and 1 the Bullets button's.
        private static readonly string[] ListValues = { "", "bullet", "number", "1)", "1", "a.", "a)", "a", "A.", "A)", "A", "i.", "i)", "i", "I.", "I)", "I" };
        private static readonly string[] ListLabels = { "None", "• Bullets", "1. 2. 3.", "1) 2) 3)", "1 2 3", "a. b. c.", "a) b) c)", "a b c", "A. B. C.", "A) B) C)", "A B C", "i. ii. iii.", "i) ii) iii)", "i ii iii", "I. II. III.", "I) II) III)", "I II III" };

        // The paragraph styles: a heading level ("" is body text) and its name; the gallery and the mini menu list them.
        // Paragraph styles are a heading value ("" Normal, "1" to "6", title, subtitle) or quote; Strong and Code are
        // character styles, the bold and code marks. In Word's gallery order.
        private static readonly string[] StyleValues = { "", "1", "2", "3", SpecTable.Title, SpecTable.Subtitle, "quote", "strong", "4", "5", "6", "code" };
        private static readonly string[] StyleNames = { "Normal", "Heading 1", "Heading 2", "Heading 3", "Title", "Subtitle", "Quote", "Strong", "Heading 4", "Heading 5", "Heading 6", "Code" };

        private EditorToolbar(Element bar, EditorControl editor, bool inserts, bool mini, bool equation)
        {
            this.bar = bar;
            this.editor = editor;
            this.inserts = inserts;
            this.equationOnly = equation && !inserts;
            this.preferMini = mini;
            this.session = editor.Session;
            this.menu = new ToolbarMenu(editor);
            this.press = (element, evt) => evt.PreventDefault();
            this.click = this.OnClick;
            this.styleChange = this.OnStyle;
            this.linkKey = this.OnLinkKey;
            this.linkBoxKey = this.OnLinkBoxKey;
            this.linkBlur = (element, evt) =>
            {
                // Focus that moves inside the box, as Tab from the address to Apply, keeps it open.
                var next = DomShims.RelatedTarget(evt);
                if (next == null || !this.linkBox.Contains(next)) this.CloseLink(false);
            };
            this.hostKey = this.OnHostKey;
            this.barKey = this.OnBarKey;
            this.picked = this.OnPicked;
            this.selectionChange = evt => this.RefreshSoon();
            this.changed = touched => this.RefreshSoon();
            this.resized = () => this.LayoutSoon();

            bar.SetAttribute("role", "toolbar");
            bar.SetAttribute("aria-label", "Formatting (Alt+F10)");
            bar.ClassList.Add("ed-toolbar");

            var body = this.Group("undo", "Undo");
            var col = Box(body, "ed-col");
            this.undo = Mini(this.Tool(col, "undo", "Undo", "Ctrl+Z", ToolbarIcons.Undo, null, () => this.editor.Undo()), 1, false);
            this.redo = Mini(this.Tool(col, "redo", "Redo", "Ctrl+Y", ToolbarIcons.Redo, null, () => this.editor.Redo()), 2, false);

            body = this.Group("clipboard", "Clipboard");
            this.paste = this.Big(body, "paste", "Paste", "Ctrl+V", ToolbarIcons.BigPaste, this.OnPaste);
            Caret(this.paste);
            col = Box(body, "ed-col");
            this.cut = this.Wide(col, "cut", "Cut", "Ctrl+X", ToolbarIcons.Cut, () => this.Clip("cut"));
            this.copy = this.Wide(col, "copy", "Copy", "Ctrl+C", ToolbarIcons.Copy, () => this.Clip("copy"));

            body = this.Group("font", "Font");
            var rows = Box(body, "ed-rows");
            var row = Box(rows, "ed-row");
            for (var m = 0; m < SpecTable.Marks.Length; m++)
            {
                if (m == 4) row = Box(rows, "ed-row");
                this.marks.Add(this.MarkButton(row, m));
            }

            this.clear = this.Tool(row, "clear", "Clear formatting", "Ctrl+\\", ToolbarIcons.Clear, null, () => this.Run(Commands.Clear));
            this.Dots(row, "font");
            Mini(this.marks[0], 4, true);
            Mini(this.marks[1], 5, false);
            Mini(this.marks[2], 6, false);
            Mini(this.marks[6], 7, false);

            body = this.Group("paragraph", "Paragraph");
            rows = Box(body, "ed-rows");
            row = Box(rows, "ed-row");
            // Bullets is Word's split button: the icon turns bullets on and off, its ▾ opens the Bullet Library.
            // Numbering's whole button opens the Numbering Library, and Multilevel List's the outlines (1. a. i., 1. 1.1.).
            var split = Box(row, "ed-split");
            this.bullets = Mini(this.Tool(split, "bullets", "Bullets", null, ToolbarIcons.Bullets, null, this.ToggleBullets), 8, true);
            this.bulletMenu = this.Tool(split, "bullets-menu", "Bullet Library", null, null, null, () => this.OpenBullets(this.bulletMenu));
            this.bulletMenu.ClassList.Add("ed-split-caret");
            this.bulletMenu.SetAttribute("aria-haspopup", "menu");
            Caret(this.bulletMenu);
            this.list = Mini(this.Tool(row, "list", "Numbering", null, ToolbarIcons.Numbering, null, () => this.OpenNumbering(this.list)), 9, false);
            Caret(this.list);
            this.list.SetAttribute("aria-haspopup", "menu");
            this.multilevel = this.Tool(row, "multilevel", "Multilevel List", null, ToolbarIcons.Multilevel, null, () => this.OpenMultilevel(this.multilevel));
            Caret(this.multilevel);
            this.multilevel.SetAttribute("aria-haspopup", "menu");
            row = Box(rows, "ed-row");
            this.outdent = this.Tool(row, "outdent", "Outdent", "Shift+Tab", ToolbarIcons.Outdent, null, () => this.Run(Commands.Indent(-1)));
            this.Tool(row, "indent", "Indent", "Tab", ToolbarIcons.Indent, null, () => this.Run(Commands.Indent(1)));
            this.quote = this.Tool(row, "quote", "Quote", null, ToolbarIcons.Quote, null, () => this.Run(Commands.Block(SpecTable.Quote, SpecTable.On)));

            // Styles: tiles, a row at a time (the arrows step through the rows), and every style in the ⋯ card.
            // The mini toolbar has the select instead.
            body = this.Group("styles", "Styles");
            var gallery = Box(body, "ed-tiles");
            for (var i = 0; i < StyleNames.Length; i++) this.tiles.Add(this.StyleTile(gallery, i));
            var arrows = Box(body, "ed-arrows");
            this.styleUp = this.Button(arrows, "styles-up", null, "Previous styles", () => this.StepStyles(-1));
            ToolbarIcons.Put(this.styleUp, ToolbarIcons.Up, 16);
            this.styleDown = this.Button(arrows, "styles-down", null, "Next styles", () => this.StepStyles(1));
            ToolbarIcons.Put(this.styleDown, ToolbarIcons.Down, 16);
            var all = this.Button(arrows, "styles-all", null, "All styles", null);
            this.actions[this.actions.Count - 1] = () => this.OpenStyles(all);
            ToolbarIcons.Put(all, ToolbarIcons.More, 16);
            this.style = Add(body, "select", "toolbar-style", null);
            this.style.SetAttribute("aria-label", "Paragraph style");
            this.style.SetAttribute("title", "Paragraph style");
            this.style.ClassName = "ed-tool-style ed-mini-only";
            Mini(this.style, 3, true);
            for (var i = 0; i < StyleNames.Length; i++) Option(this.style, StyleValues[i], StyleNames[i]);
            this.style.Bind("change", this.styleChange);

            body = this.Group("insert", "Insert");
            if (inserts)
            {
                this.table = this.Big(body, "table", "Table", null, ToolbarIcons.BigTable, () => this.OpenTableGrid(this.table));
                this.table.SetAttribute("title", "Insert a table");
                this.table.SetAttribute("aria-haspopup", "true");
                Caret(this.table);
                this.image = this.Big(body, "image", "Image", null, ToolbarIcons.BigImage, () =>
                {
                    this.editor.Sync();
                    this.picker.Click();
                });
                this.image.SetAttribute("title", "Insert a picture from a file");
            }

            col = Box(body, "ed-col ed-col3");
            if (inserts || equation)
            {
                editor.AllowEquations();
                this.equation = this.Wide(col, "equation", "Equation", "Alt+=", ToolbarIcons.Equation, () =>
                {
                    this.editor.Insert(Commands.Equation(""));
                    this.RefreshSoon();
                });
            }

            this.link = Mini(this.Wide(col, "link", "Link", "Ctrl+K", ToolbarIcons.Link, this.OpenLink), 10, true);
            if (inserts)
            {
                // A SMILES structure takes a paragraph of its own, as Markdown writes it (a fence).
                this.chemistry = this.Wide(col, "chemistry", "Chemistry", null, ToolbarIcons.Chemistry, () =>
                {
                    this.editor.Insert(Commands.Object(Markdown.Smiles, "Cc1ccccc1", null, true));
                    this.RefreshSoon();
                });
                this.table.ClassList.Add("ed-ins");
                this.image.ClassList.Add("ed-ins");
                this.chemistry.ClassList.Add("ed-ins");
            }

            if (this.equation != null) this.equation.ClassList.Add("ed-ins");

            // A horizontal line takes a paragraph of its own, as Markdown writes it (---). The small inserts are one
            // block of two rows, filled column by column: Equation over Link, Chemistry over Line, Symbol over the ⋯.
            this.line = this.Wide(col, "rule", "Line", null, ToolbarIcons.Rule, () =>
            {
                this.editor.Insert(Commands.Object(Markdown.Rule, null, null, true));
                this.RefreshSoon();
            });
            this.line.SetAttribute("title", "Insert a horizontal line (or type --- and Enter)");
            this.line.SetAttribute("aria-label", "Horizontal line");
            if (inserts || equation) this.line.ClassList.Add("ed-ins");
            if (inserts)
            {
                this.symbol = this.Wide(col, "symbol", "Symbol", null, ToolbarIcons.Symbol, () => this.OpenSymbols(this.symbol));
                this.symbol.SetAttribute("title", "Insert a symbol");
                this.symbol.SetAttribute("aria-haspopup", "true");
                this.symbol.ClassList.Add("ed-ins");
            }

            this.Dots(col, "insert");

            // The mini toolbar's own: the insert menu, every other command, and the switch between the two toolbars.
            if (inserts || equation)
            {
                var insert = this.Button(this.bar, "insert", null, "Insert", null);
                this.actions[this.actions.Count - 1] = () => this.OpenInserts(insert);
                ToolbarIcons.Put(insert, ToolbarIcons.Plus, 16);
                Caret(insert);
                insert.ClassList.Add("ed-mini-only");
                Mini(insert, 11, true);
            }

            var more = this.Button(this.bar, "more", null, "More commands", null);
            this.actions[this.actions.Count - 1] = () => this.OpenMore(more);
            ToolbarIcons.Put(more, ToolbarIcons.More, 16);
            more.ClassList.Add("ed-mini-only");
            Mini(more, 12, false);
            this.mode = this.Button(this.bar, "mode", null, "", this.ToggleMode);
            this.mode.ClassList.Add("ed-mode");
            Mini(this.mode, 13, false);

            if (inserts)
            {
                // A picture from a file, through a hidden file box; it goes in with the popover on it. A pasted one goes in too.
                this.picker = Add(bar, "input", "toolbar-image-file", null);
                this.picker.SetAttribute("type", "file");
                this.picker.SetAttribute("accept", "image/png,image/jpeg,image/gif,image/webp");
                this.picker.SetAttribute("hidden", "hidden");
                this.picker.Bind("change", this.picked);
                editor.AllowImages();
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

            this.BuildSteps();
            editor.Host.Bind("keydown", this.hostKey);
            editor.Host.SetAttribute("aria-keyshortcuts", "Alt+F10");
            bar.Bind("keydown", this.barKey);
            Window.Instance.Document.AddEventListener("selectionchange", this.selectionChange);
            this.session.Changed += this.changed;
            this.observer = DomShims.ObserveSize(bar, this.resized);
            this.Refresh();
            this.Layout();
        }

        /// <summary>
        /// Builds the full toolbar into <paramref name="bar"/> for <paramref name="editor"/>. With
        /// <paramref name="inserts"/> it also adds a table, an equation, a SMILES structure and a picture, and takes a
        /// pasted picture; leave them out where the host draws no equation or keeps no picture in its files.
        /// </summary>
        public static EditorToolbar Mount(Element bar, EditorControl editor, bool inserts)
        {
            return new EditorToolbar(bar, editor, inserts, false, false);
        }

        /// <summary>As <see cref="Mount(Element, EditorControl, bool)"/>, starting as the one-row mini toolbar when <paramref name="mini"/>.</summary>
        public static EditorToolbar Mount(Element bar, EditorControl editor, bool inserts, bool mini)
        {
            return new EditorToolbar(bar, editor, inserts, mini, false);
        }

        /// <summary>
        /// As <see cref="Mount(Element, EditorControl, bool, bool)"/>; with <paramref name="equation"/> and no other inserts,
        /// Insert has the equation alone: for a host that draws equations but keeps no picture in its files.
        /// </summary>
        public static EditorToolbar Mount(Element bar, EditorControl editor, bool inserts, bool mini, bool equation)
        {
            return new EditorToolbar(bar, editor, inserts, mini, equation);
        }

        /// <summary>Stops listening and empties the bar.</summary>
        public void Unmount()
        {
            this.mounted = false;
            this.menu.Close(false);
            for (var i = 0; i < this.buttons.Count; i++)
            {
                this.buttons[i].UnBind("mousedown", this.press);
                this.buttons[i].UnBind("click", this.click);
            }

            this.style.UnBind("change", this.styleChange);
            this.linkInput.UnBind("keydown", this.linkKey);
            this.linkBox.UnBind("keydown", this.linkBoxKey);
            this.linkBox.UnBind("focusout", this.linkBlur);
            if (this.picker != null) this.picker.UnBind("change", this.picked);
            this.editor.Host.UnBind("keydown", this.hostKey);
            this.editor.Host.RemoveAttribute("aria-keyshortcuts");
            this.bar.UnBind("keydown", this.barKey);
            Window.Instance.Document.RemoveEventListener("selectionchange", this.selectionChange);
            this.session.Changed -= this.changed;
            DomShims.Unobserve(this.observer);
            this.bar.ClassList.Remove("ed-full");
            this.bar.ClassList.Remove("ed-mini");
            this.bar.InnerHTML = "";
        }

        // A labelled group; its body is returned.
        private Element Group(string key, string label)
        {
            var group = Add(this.bar, "div", "toolbar-group-" + key, null);
            group.ClassName = "ed-grp ed-grp-" + key;
            var body = Box(group, "ed-grp-body");
            Add(group, "div", null, label).ClassName = "ed-grp-label";
            this.groups.Add(group);
            return body;
        }

        private static Element Box(Element parent, string kind)
        {
            var box = Add(parent, "div", null, null);
            box.ClassName = kind;
            return box;
        }

        // A command: its name and key make its title and its line in a menu; an icon, else a text label.
        private Element Tool(Element parent, string test, string name, string key, string icon, string text, Action action)
        {
            var button = this.Button(parent, test, text, key == null ? name : name + " (" + key + ")", action);
            button.ClassList.Add("ed-cmd");
            button.SetAttribute("data-label", name);
            if (key != null) button.SetAttribute("data-key", key);
            if (icon != null) ToolbarIcons.Put(button, icon, 16);
            return button;
        }

        // A command with its name beside its icon; a step can take the name off (ed-bare on its group).
        private Element Wide(Element parent, string test, string name, string key, string icon, Action action)
        {
            var button = this.Tool(parent, test, name, key, icon, null, action);
            button.ClassList.Add("ed-wide");
            Add(button, "span", null, name).ClassName = "ed-lbl";
            return button;
        }

        // A big command: a 24 px icon over its name.
        private Element Big(Element parent, string test, string name, string key, string icon, Action action)
        {
            var button = this.Tool(parent, test, name, key, null, null, action);
            button.ClassList.Add("ed-big");
            ToolbarIcons.Put(button, icon, 24);
            Add(button, "span", null, name).ClassName = "ed-big-lbl";
            return button;
        }

        // A group's ⋯: shown only while a step has moved some of its commands into it.
        private void Dots(Element parent, string key)
        {
            var dots = this.Button(parent, "more-" + key, null, "More", null);
            this.actions[this.actions.Count - 1] = () => this.OpenGroup(dots);
            ToolbarIcons.Put(dots, ToolbarIcons.More, 16);
            dots.ClassList.Add("ed-dots");
            dots.SetAttribute("hidden", "hidden");
        }

        // Shown in the mini toolbar, at this place in its row; sep starts a cluster.
        private static Element Mini(Element element, int order, bool sep)
        {
            element.ClassList.Add("ed-m");
            if (sep) element.ClassList.Add("ed-msep");
            element.Style.SetProperty("--ed-o", order.ToString());
            return element;
        }

        private static void Caret(Element button)
        {
            var caret = Window.Instance.Document.CreateElement("span");
            caret.ClassName = "ed-caret";
            button.AppendChild(caret);
            ToolbarIcons.Put(caret, ToolbarIcons.Down, 16);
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
        private Element MarkButton(Element row, int m)
        {
            var key = SpecTable.Marks[m];
            var button = this.Tool(row, key, MarkNames[m], MarkKeys[m], MarkIcons[m], MarkLabels[m], () => this.Run(Commands.Toggle(key)));
            button.ClassList.Add("ed-tool-" + key);
            button.SetAttribute("data-look", "ed-tool-" + key);
            return button;
        }

        // Style i's tile, drawn in its own look. Its own method for the closure, as MarkButton.
        private Element StyleTile(Element gallery, int i)
        {
            var value = StyleValues[i];
            var tile = this.Button(gallery, "style-" + i, StyleNames[i], StyleNames[i], () => this.SetStyle(value));
            tile.ClassName = "ed-tile ed-tile-" + (value.Length == 0 ? "normal" : value);
            return tile;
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
            this.Activate(element);
        }

        // Runs a toolbar button's action, from the button or a menu's line for it.
        private void Activate(Element element)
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

        // A note in the editor's Notes, as a command that changes nothing.
        private void Note(string note)
        {
            this.editor.Run((doc, sel, marks, specs, ids) => new Edit(new List<Op>(), sel, marks, note));
        }

        // A style from the gallery or the select: Strong and Code toggle their mark, as Word's character styles; a
        // paragraph style replaces the paragraph's (Normal takes the heading and the quote off, Quote the heading).
        private void SetStyle(string value)
        {
            if (value == "strong" || value == "code")
            {
                this.Run(Commands.Toggle(value == "strong" ? SpecTable.Bold : SpecTable.Code));
                return;
            }

            var quote = value == "quote";
            this.editor.Run(Commands.ParagraphStyle(quote || value.Length == 0 ? null : value, quote ? 1 : value.Length == 0 ? -1 : 0));
            this.RefreshSoon();
        }

        private void ToggleBullets()
        {
            var sel = this.session.Selection;
            var flow = this.session.Doc.Open(sel.Path);
            var starts = ParaText.Starts(flow, this.session.Specs);
            var on = SpecTable.IsBullet(Shape(flow, starts[ParaText.IndexAt(starts, sel.From)], SpecTable.List, this.session.Specs));
            this.Run(Commands.ListStyle(on ? null : "bullet"));
        }

        // Paste, or once a step has moved Cut and Copy into it, its menu of all three.
        private void OnPaste()
        {
            if (!this.cut.ClassList.Contains("ed-gone") || this.bar.ClassList.Contains("ed-mini")) this.PasteClipboard();
            else this.OpenPaste();
        }

        // Paste from the button: the browser asks the person once; refused, the note says to use the key.
        private void PasteClipboard()
        {
            this.editor.Sync();
            DomShims.ReadClipboard((html, text) =>
            {
                if (!this.mounted) return;
                if (html == null && text == null)
                {
                    this.Note(PasteRefused);
                    return;
                }

                this.editor.Paste(html, text);
                this.editor.Focus();
                this.RefreshSoon();
            });
        }

        // Cut or copy from the button: the browser's own, so the editor's handler writes the clipboard.
        private void Clip(string name)
        {
            this.editor.Focus();
            if (!DomShims.Exec(name)) this.Note(ClipRefused);
        }

        private void OnPicked(Element element, ElementEvent evt)
        {
            var files = ((FileInputElement)this.picker).GetFileList();
            if (files.Count > 0) this.editor.InsertImage(files[0], true);
            ((InputElement)this.picker).Value = "";
        }

        private void OnStyle(Element element, ElementEvent evt)
        {
            // The options are the styles, in order.
            var index = ((SelectElement)this.style).SelectedIndex;
            this.SetStyle(StyleValues[Math.Max(index, 0)]);
            this.editor.Focus();
        }

        private void OnHostKey(Element element, ElementEvent evt)
        {
            if (evt.Key == "Escape" && this.menu.Opener != null)
            {
                this.menu.Close(false);
                return;
            }

            // Alt+F10 goes to the toolbar, as F10 goes to Word's ribbon: its first command that shows. In a cell, or on
            // a picked table, the table's tools take the key first (TableTools) and this one leaves it.
            if (evt.Key == "F10" && evt.AltKey && !evt.CtrlKey && !evt.MetaKey && !evt.ShiftKey && !evt.DefaultPrevented)
            {
                var first = this.FirstShown();
                if (first == null) return;
                evt.PreventDefault();
                this.menu.Close(false);
                first.Focus();
                return;
            }

            if (!(evt.CtrlKey || evt.MetaKey) || evt.Key.ToLowerCase() != "k") return;
            evt.PreventDefault();
            this.OpenLink();
        }

        // Escape on a command of the bar puts the focus back in the editor, at its selection. An open menu (on <body>) or
        // the link box takes its own Escape first.
        private void OnBarKey(Element element, ElementEvent evt)
        {
            if (evt.Key != "Escape" || evt.DefaultPrevented || this.menu.Opener != null || DomShims.Composing(evt)) return;
            evt.PreventDefault();
            this.editor.Focus();
        }

        // The bar's first enabled command that shows (one a step folded away takes no room).
        private Element FirstShown()
        {
            for (var i = 0; i < this.buttons.Count; i++)
            {
                var button = this.buttons[i];
                if (button.HasAttribute("disabled") || button.GetAttribute("aria-disabled") == "true" || DomShims.Width(button) <= 0) continue;
                return button;
            }

            return null;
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

            // The paragraph's style: its heading, else Quote for a quote, else Normal. A heading the styles do not
            // list shows as no choice. Strong and Code show pressed over bold and code text, as the mark buttons.
            var heading = Shape(flow, starts[first], SpecTable.Heading, specs) ?? "";
            var value = heading.Length == 0 && Shape(flow, starts[first], SpecTable.Quote, specs) == SpecTable.On ? "quote" : heading;
            var index = -1;
            for (var i = 0; i < StyleValues.Length; i++) if (StyleValues[i] == value) index = i;
            if (Window.Instance.Document.ActiveElement != this.style) ((SelectElement)this.style).SelectedIndex = index;
            this.style.SetAttribute("data-value", heading);
            var strong = this.Has(flow, sel, SpecTable.Bold);
            var code = this.Has(flow, sel, SpecTable.Code);
            for (var i = 0; i < this.tiles.Count; i++)
                Flag(this.tiles[i], "aria-pressed", i == index || (StyleValues[i] == "strong" && strong) || (StyleValues[i] == "code" && code));

            // Paragraphs of more than one list value show neither bullets nor a numbering.
            var list = Shape(flow, starts[first], SpecTable.List, specs);
            var uniform = Every(flow, starts, first, last, SpecTable.List, list, specs);
            Flag(this.bullets, "aria-pressed", uniform && SpecTable.IsBullet(list));
            Flag(this.list, "aria-pressed", uniform && SpecTable.Ordered(list));
            this.list.SetAttribute("data-value", uniform ? list ?? "" : "");
            this.multilevel.SetAttribute("data-value", list == null ? "" : OutlineValue(Commands.OutlineOf(flow, starts, first, specs)));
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
