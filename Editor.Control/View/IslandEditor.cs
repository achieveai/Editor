namespace Editor.Control.View
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// The popover that edits one island: a box with its source when the object owns a flow, one
    /// box per prop key its type lists, and a preview its renderer draws. A click on an island
    /// opens it and leaves the focus in the editor, so keys still act on the picked island; Enter
    /// with one island picked opens it with the focus in the box. It keeps the object's id, never
    /// its element: a redraw swaps the island, so each change finds it again. Each source
    /// input is one typed Retext, so one popover session is one undo step; each prop change is one
    /// Prop, its own step. Esc or the close button puts the caret after the island; a press
    /// elsewhere in the editor closes it and leaves the caret to the press.
    /// A table has no popover: its cells are edited in place (<see cref="Input.CellInput"/>) and
    /// its rows and columns from <see cref="TableTools"/>. Enter on a picked table, and
    /// <see cref="OpenBefore"/> on one, put the caret in its first cell; the toolbar's Table
    /// button runs Commands.Table, which leaves the caret after the table.
    /// While an IME composes in the source box, other seats' ops are held (the session's Hold), so
    /// nothing rewrites the box under its provisional text; they come in once it ends.
    /// An equation's box has two modes (Equation and LaTeX). Equation shows Word's linear form (<c>a/b</c>, <c>x^2</c>),
    /// and each input that reads goes in as the LaTeX it gives, so storage stays LaTeX; one that does not read yet writes
    /// nothing. It opens in Equation when its LaTeX has a linear form that gives back exactly that LaTeX, else (or until
    /// awb-math.js has loaded) in LaTeX, so opening never rewrites LaTeX. When another seat changes the LaTeX, the box
    /// takes its linear form, or turns to LaTeX with a note when it has none.
    /// An equation's bar also opens Symbols and Templates, and a SMILES's Templates (<see cref="IslandGallery"/>): a
    /// click puts its entry in the box at the caret, as typing would, so it is one more input of the session.
    /// </summary>
    public sealed class IslandEditor
    {
        /// <summary>The seat's status when another seat hides the open object: deleted, or its insert undone.</summary>
        public const string Deleted = "That object was deleted";

        private readonly Element surface;
        private readonly EditorView view;
        private readonly Session session;
        private readonly IslandRenderers renderers;
        private readonly Action<Element, ElementEvent> click;
        private readonly Action<Element, ElementEvent> key;
        private readonly Action<Element, ElementEvent> press;
        private readonly Action<Touched> changed;

        // The open popover, its source box and the path of the flow it edits (both null when the
        // object owns no flow), its prop boxes and their keys, and the object's id, and the path of
        // the flow the object stands in (the body or a cell). Null when closed.
        private Element box;
        private TextAreaElement source;
        private string flow;
        private string holder;
        private List<InputElement> inputs;
        private string[] keys;
        private string id;

        // An IME composes in the source box; and whether this popover set the session's hold for it.
        private bool composing;
        private bool holding;

        // An equation's mode bar and note; whether its box holds Word's linear form, the LaTeX that form stands for (what
        // this popover last wrote or showed), and a ticket that a wait for awb-math.js must still hold when it ends: an
        // open, a close, typing and the LaTeX button each take a new one, so a late load never switches the box.
        private Element modes;
        private Element note;
        private bool linear;
        private string shownTex;
        private int ticket;

        // The open Symbols or Templates panel and which (null when none is open).
        private Element gallery;
        private string galleryKind;

        public IslandEditor(Element surface, EditorView view, Session session, IslandRenderers renderers)
        {
            this.surface = surface;
            this.view = view;
            this.session = session;
            this.renderers = renderers;
            this.click = (element, evt) =>
            {
                var island = evt.Target.Closest("[data-test=object]");
                if (island == null || !surface.Contains(island)) return;
                if (island.GetAttribute("data-type") != TableGrid.Type) this.Open(view.HolderPath(island), island.GetAttribute("data-id"), false);
            };
            this.key = this.OnKey;
            this.press = this.OnPress;
            this.changed = this.OnChanged;

            surface.Bind("click", this.click);
            surface.Bind("keydown", this.key);
            surface.Bind("mousedown", this.press);
            session.Changed += this.changed;
        }

        public void Detach()
        {
            this.surface.UnBind("click", this.click);
            this.surface.UnBind("keydown", this.key);
            this.surface.UnBind("mousedown", this.press);
            this.session.Changed -= this.changed;
            this.Close();
        }

        /// <summary>
        /// Opens the popover on the shown object just before the caret, with the focus in it, as
        /// after a toolbar insert; for a table, puts the caret in its first cell.
        /// </summary>
        public void OpenBefore()
        {
            var sel = this.session.Selection;
            var items = this.session.Doc.Open(sel.Path).Items;
            if (sel.From > 0 && items[sel.From - 1].Kind == ItemKind.Object) this.Open(sel.Path, items[sel.From - 1].Id, true);
        }

        // Opens the popover on the island with this id in the flow at path (the body or a cell),
        // and gives its box the focus when asked. On the one already open, only the focus. A
        // locked island (a raw block of a file) has none, nor has a horizontal line (nothing to edit); a table gets the
        // caret in its first cell instead.
        private void Open(string path, string id, bool focus)
        {
            var item = this.Find(path, id);
            if (this.Island(id) == null || item == null || item.Props.Get(Editor.Core.Specs.SpecTable.Locked) != null || item.Type == Editor.Core.Formats.Markdown.Rule) return;
            var table = path + "/" + id;
            if (item.Type == TableGrid.Type)
            {
                // The caret goes into a cell: a popover open on another island closes first.
                this.Close();
                var grid = TableGrid.Of(this.session.Doc, table, this.session.Specs);
                if (grid.Rows.Count > 0 && grid.Cols.Count > 0) this.view.ShowCell(table, grid.Rows[0], grid.Cols[0], 0);
                return;
            }

            if (this.id == id)
            {
                if (focus) this.Focus();
                return;
            }

            this.Close();
            this.ticket++;
            this.id = id;
            this.holder = path;
            var document = Window.Instance.Document;
            this.box = document.CreateElement("div");
            this.box.SetAttribute("data-test", "island-editor");
            this.box.SetAttribute("class", "ed-popover");
            this.box.Style.Position = "absolute";
            this.box.Bind("keydown", (element, evt) => this.OnKeys(evt));
            var flows = this.session.Doc.Flows;
            for (var f = 0; f < flows.Count; f++) if (flows[f].Path == table) this.flow = flows[f].Path;

            // An equation inserted empty (Alt+=) has no flow yet: its first text makes it (Retext).
            if (item.Type == Editor.Core.Formats.Markdown.Equation) this.flow = table;
            if (this.flow != null)
            {
                this.source = (TextAreaElement)document.CreateElement("textarea");
                this.source.SetAttribute("data-test", "island-source");
                this.source.SetAttribute("class", "ed-source");
                this.source.Value = this.Text();
                // An IME's text is provisional until its composition ends: other seats get it once, then.
                this.source.Bind("input", (element, evt) =>
                {
                    if (!DomShims.Input(evt).IsComposing) this.OnInput();
                });
                this.source.Bind("compositionstart", (element, evt) => this.StartComposing());
                this.source.Bind("compositionend", (element, evt) => this.EndComposing());
                if (item.Type == Editor.Core.Formats.Markdown.Equation) this.Modes();
                if (item.Type == Editor.Core.Formats.Markdown.Smiles) this.SmilesBar();
                this.box.AppendChild(this.source);
                if (this.note != null) this.box.AppendChild(this.note);
            }

            this.keys = this.renderers.Keys(item.Type);
            this.inputs = new List<InputElement>();
            for (var k = 0; k < this.keys.Length; k++) this.inputs.Add(this.Input(this.keys[k]));

            var preview = document.CreateElement("div");
            preview.SetAttribute("data-test", "island-preview");
            preview.SetAttribute("class", "ed-preview");
            this.box.AppendChild(preview);
            var close = document.CreateElement("button");
            close.SetAttribute("data-test", "island-close");
            close.TextContent = "Close";
            close.Bind("click", (element, evt) => this.Leave());
            this.box.AppendChild(close);

            // Beside the surface, not in it: the browser must not edit the popover as text.
            this.surface.ParentNode.As<Element>().AppendChild(this.box);
            this.Show();
            if (focus) this.Focus();
            if (this.modes == null) return;

            // Word's linear form once awb-math.js is in, unless the box was typed in, closed or set to LaTeX meanwhile.
            var opened = this.ticket;
            EquationMath.Load(() =>
            {
                if (this.ticket == opened && EquationMath.Ready) this.ToLinear(false);
            });
        }

        // An equation's mode bar (Equation | LaTeX) and its note line; LaTeX until the linear form is known.
        private void Modes()
        {
            var document = Window.Instance.Document;
            this.modes = document.CreateElement("div");
            this.modes.SetAttribute("data-test", "island-math-modes");
            this.modes.SetAttribute("class", "ed-math-modes");
            this.modes.SetAttribute("role", "group");
            this.modes.SetAttribute("aria-label", "Equation input");
            this.Mode("linear", "Equation", "Type like Word: a/b, x^2, \\alpha, √(x), ■(a&b@c&d)", () => this.ToLinear(true));
            this.Mode("latex", "LaTeX", "Edit the LaTeX source", this.ToLatex);

            // Word's Display / Inline: a Display equation stands on a line of its own, centred.
            var display = Window.Instance.Document.CreateElement("button");
            display.SetAttribute("type", "button");
            display.SetAttribute("data-test", "island-math-display");
            display.SetAttribute("class", "ed-math-display");
            display.SetAttribute("title", "Display: on a line of its own, centred (off: inline, in the text)");
            display.TextContent = "Display";
            display.Bind("click", (element, evt) =>
            {
                var at = this.Index();
                if (at < 0) return;
                var on = this.session.Doc.Open(this.holder).Items[at].Props.Get(Editor.Core.Specs.SpecTable.Display) == null;
                this.session.Execute(Commands.Display(this.holder, this.id, on));
                this.Marks();
                if (this.source != null) this.source.Focus();
            });
            this.modes.AppendChild(display);
            this.GalleryButton(this.modes, "symbols", "Symbols", "Insert a symbol");
            this.GalleryButton(this.modes, "templates", "Templates", "Insert a structure to fill in, or a whole equation");
            this.box.AppendChild(this.modes);
            this.note = document.CreateElement("div");
            this.note.SetAttribute("data-test", "island-math-note");
            this.note.SetAttribute("class", "ed-math-note");
            this.note.SetAttribute("aria-live", "polite");
            this.Marks();
        }

        // A SMILES's bar: its Templates (molecules and groups).
        private void SmilesBar()
        {
            var bar = Window.Instance.Document.CreateElement("div");
            bar.SetAttribute("class", "ed-math-modes");
            this.GalleryButton(bar, "templates", "Templates", "Start from a molecule, or insert a group at the caret");
            this.box.AppendChild(bar);
        }

        // A button that opens or closes a gallery panel of this kind under the source box.
        private void GalleryButton(Element parent, string kind, string label, string title)
        {
            var button = Window.Instance.Document.CreateElement("button");
            button.SetAttribute("type", "button");
            button.SetAttribute("data-test", "island-" + kind);
            button.SetAttribute("class", "ed-gallery-open");
            button.SetAttribute("title", title);
            button.SetAttribute("aria-expanded", "false");
            button.TextContent = label + " ▾";
            button.Bind("mousedown", (element, evt) => evt.PreventDefault());
            button.Bind("click", (element, evt) => this.Gallery(kind));
            parent.AppendChild(button);
        }

        // Opens the gallery of this kind (closing another), or closes it when it is the one open.
        private void Gallery(string kind)
        {
            var same = this.galleryKind == kind;
            this.CloseGallery();
            if (same || this.source == null) return;

            var equation = this.modes != null;
            var groups = !equation ? Editor.Core.Formats.Galleries.SmilesTemplates() : kind == "symbols" ? Editor.Core.Formats.Galleries.EquationSymbols() : Editor.Core.Formats.Galleries.EquationTemplates();
            this.galleryKind = kind;
            this.gallery = IslandGallery.Build(kind, groups, this.renderers, (entry, group, keyed) => this.Put(entry, group.Whole, keyed));
            this.box.InsertBefore(this.gallery, this.source.NextSibling);
            this.box.QuerySelector("[data-test=island-" + kind + "]").SetAttribute("aria-expanded", "true");
            this.source.Focus();
            this.Show();
        }

        private void CloseGallery()
        {
            if (this.gallery == null) return;
            this.box.QuerySelector("[data-test=island-" + this.galleryKind + "]").SetAttribute("aria-expanded", "false");
            this.gallery.ParentNode.RemoveChild(this.gallery);
            this.gallery = null;
            this.galleryKind = null;
        }

        // Puts a gallery entry in the source box as typing would: over its selection, or over all of it for a whole one
        // (a molecule), then one input. An equation's goes in Word's linear form in Equation mode, else as LaTeX; a
        // template in linear form keeps a space on each side that touches text, so its operands stay its own ("2 a/b" is
        // 2 times a/b, "2a/b" is 2a over b); a command meeting a letter gets a space after it. Its pick is selected,
        // so typing replaces it. A template closes the panel; symbols stay, to put several. A symbol a key put keeps the
        // focus on its button, so the same key puts it again, at the caret the box keeps; Esc goes back to the box.
        private void Put(Editor.Core.Formats.GalleryEntry entry, bool whole, bool keyed)
        {
            if (this.source == null) return;
            var value = this.source.Value;
            var area = DomShims.TextArea(this.source);
            var from = whole ? 0 : area.SelectionStart;
            var to = whole ? value.Length : area.SelectionEnd;
            var template = this.galleryKind == "templates";
            var text = entry.Tex != null && !this.linear ? entry.Tex : entry.Text;
            if (template && this.linear && from > 0 && !Blank(value[from - 1])) text = " " + text;
            if (template && this.linear && to < value.Length && !Blank(value[to])) text += " ";
            if (!this.linear && entry.Tex != null && from > 0 && Command(value.Substring(0, from)) && Letter(Editor.Core.Formats.GalleryEntry.Plain(text)[0])) text = " " + text;
            if (!this.linear && entry.Tex != null && to < value.Length && Letter(value[to]) && Command(Editor.Core.Formats.GalleryEntry.Plain(text))) text += " ";

            var pick = Editor.Core.Formats.GalleryEntry.Put(text);
            var plain = Editor.Core.Formats.GalleryEntry.Plain(text);
            this.source.Value = value.Substring(0, from) + plain + value.Substring(to);
            if (!keyed || template) this.source.Focus();
            area.SetSelectionRange(from + pick[0], from + pick[1]);
            if (template) this.CloseGallery();
            this.OnInput();
            if (this.id != null) this.Show();
        }

        private static bool Blank(char c)
        {
            return c == ' ' || c == '\t' || c == '\n';
        }

        private static bool Letter(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        // True when LaTeX ends in a command word (\alpha), which a letter after it would lengthen.
        private static bool Command(string tex)
        {
            var i = tex.Length;
            while (i > 0 && Letter(tex[i - 1])) i--;
            return i < tex.Length && i > 0 && tex[i - 1] == '\\';
        }

        private void Mode(string key, string label, string title, Action run)
        {
            var button = Window.Instance.Document.CreateElement("button");
            button.SetAttribute("type", "button");
            button.SetAttribute("data-test", "island-math-mode-" + key);
            button.SetAttribute("title", title);
            button.TextContent = label;
            button.Bind("click", (element, evt) =>
            {
                run();
                if (this.source != null) this.source.Focus();
            });
            this.modes.AppendChild(button);
        }

        // The box in Word's linear form. Opening (asked false) takes only an exact form; the Equation button (asked)
        // takes the closest one, and says typing rewrites the LaTeX when it is not exact.
        private void ToLinear(bool asked)
        {
            if (this.source == null || this.linear) return;
            if (!EquationMath.Ready)
            {
                if (!asked) return;
                this.Note("Loading the equation editor…");
                var asking = ++this.ticket;
                EquationMath.Load(() =>
                {
                    if (this.ticket != asking) return;
                    if (EquationMath.Ready) this.ToLinear(true);
                    else this.Note("The equation editor did not load: edit the LaTeX");
                });
                return;
            }

            var tex = this.Text();
            var exact = EquationMath.Linear(tex, true);
            var form = exact ?? (asked ? EquationMath.Linear(tex, false) : null);
            if (form == null)
            {
                this.Note(asked ? "This LaTeX has no Word form: edit it as LaTeX" : "");
                return;
            }

            this.linear = true;
            this.shownTex = tex;
            this.source.Value = form;
            this.Note(exact == null ? "Typing here rewrites this LaTeX" : "");
            this.Marks();
        }

        // The box as the LaTeX source.
        private void ToLatex()
        {
            this.ticket++;
            if (this.source == null || !this.linear)
            {
                this.Note("");
                return;
            }

            this.linear = false;
            this.source.Value = this.Text();
            this.Note("");
            this.Marks();
        }

        private void Marks()
        {
            if (this.modes == null) return;
            this.modes.QuerySelector("[data-test=island-math-mode-linear]").SetAttribute("aria-pressed", this.linear ? "true" : "false");
            this.modes.QuerySelector("[data-test=island-math-mode-latex]").SetAttribute("aria-pressed", this.linear ? "false" : "true");
            this.source.SetAttribute("aria-label", this.linear ? "Equation, typed like Word" : "Equation LaTeX");
            var at = this.id == null ? -1 : this.Index();
            var shown = at >= 0 && this.session.Doc.Open(this.holder).Items[at].Props.Get(Editor.Core.Specs.SpecTable.Display) != null;
            this.modes.QuerySelector("[data-test=island-math-display]").SetAttribute("aria-pressed", shown ? "true" : "false");
        }

        private void Note(string text)
        {
            if (this.note != null) this.note.TextContent = text;
        }

        // A box for one prop: its text goes in as one Prop when it changes (Enter, or leaving the box).
        // Then the box shows what was stored (an alt goes in cleaned), as Show skips the focused box;
        // a refused src or width stays as typed beside its status. No island, no write back.
        private InputElement Input(string key)
        {
            var input = (InputElement)Window.Instance.Document.CreateElement("input");
            input.SetAttribute("data-test", "island-prop-" + key);
            input.SetAttribute("placeholder", key);
            input.Bind("change", (element, evt) =>
            {
                this.session.Execute(Commands.Prop(this.holder, this.id, key, ((InputElement)element).Value));
                var at = this.id == null ? -1 : this.Index();
                if (at >= 0 && this.session.Status == "") ((InputElement)element).Value = this.session.Doc.Open(this.holder).Items[at].Props.Get(key) ?? "";
            });
            this.box.AppendChild(input);
            return input;
        }

        // In the editor: Esc closes an open popover. Enter with one island picked opens it, and
        // inserts no break. Neither during a composition. Esc in a table cell is the cell's (it
        // picks the table, CellInput): a popover still open only closes, and the caret stays.
        private void OnKey(Element element, ElementEvent evt)
        {
            if (evt.KeyCode == 229) return;
            if (evt.Key == "Escape" && this.id != null && this.view.CellOf(evt.Target) != null)
            {
                this.Close();
                return;
            }

            if (evt.Key == "Escape" && this.id != null)
            {
                evt.PreventDefault();
                this.Leave();
                return;
            }

            if (evt.Key != "Enter" || evt.ShiftKey || evt.CtrlKey || evt.MetaKey || evt.AltKey) return;

            // The selectionchange of the key before can come after this one.
            if (this.view.OwnsSelection()) this.view.ReadSelection();
            var sel = this.session.Selection;
            if (sel.To - sel.From != 1) return;

            var item = this.session.Doc.Open(sel.Path).Items[sel.From];
            if (item.Kind != ItemKind.Object || this.session.Specs.IsHidden(item.Props)) return;

            evt.PreventDefault();
            this.Open(sel.Path, item.Id, true);
        }

        // A press in the editor off the open island closes the popover; the press keeps its caret.
        private void OnPress(Element element, ElementEvent evt)
        {
            if (this.id == null) return;

            var island = evt.Target.Closest("[data-test=object]");
            if (island != null && island.GetAttribute("data-id") == this.id) return;
            this.DropEmpty();
            this.Close();
        }

        // An equation left with no source (Alt+= and nothing typed) is deleted as its popover is left: nothing would
        // write it, and Markdown would drop it with a loss line. Its own step, after the insert's.
        private void DropEmpty()
        {
            var at = this.id == null ? -1 : this.Index();
            if (at < 0 || this.Text().Length > 0 || this.session.Doc.Open(this.holder).Items[at].Type != Editor.Core.Formats.Markdown.Equation) return;
            var path = this.holder;
            var picked = new Sel(new Pos(path, at, Bias.After), new Pos(path, at + 1, Bias.Before));
            this.session.Execute((doc, sel, marks, specs, ids) => Commands.Delete(doc, picked, marks, specs, ids));
        }

        // Keys in the popover stay there. Esc closes it; Enter adds no line, as a source is one
        // paragraph. During an IME composition both are the IME's: Esc gives up the composition
        // and the popover stays open. Esc never leaves the box: it sits beside the editor's host,
        // so a page's own Esc (the file preview closes its tab) would hear it.
        private void OnKeys(ElementEvent evt)
        {
            var escape = evt.Key == "Escape";
            if (escape) evt.StopPropagation();
            if (DomShims.Composing(evt)) return;

            // Esc with a gallery open closes the gallery only.
            if (escape && this.gallery != null)
            {
                evt.PreventDefault();
                this.CloseGallery();
                if (this.source != null) this.source.Focus();
                return;
            }

            if (escape || (evt.Key == "Enter" && evt.Target == this.source)) evt.PreventDefault();
            if (escape) this.Leave();
        }

        // A composition in the source box: the session holds other seats' ops until it ends,
        // unless something else holds it already.
        private void StartComposing()
        {
            this.composing = true;
            if (this.session.Hold) return;
            this.holding = true;
            this.session.Hold = true;
        }

        // Its text goes in as one Retext, then the held ops come in over it, and the box rereads.
        private void EndComposing()
        {
            this.composing = false;
            try
            {
                this.OnInput();
            }
            finally
            {
                this.Release();
            }
        }

        // Lets the ops this popover held come in.
        private void Release()
        {
            if (!this.holding) return;
            this.holding = false;
            this.session.Hold = false;
        }

        // The box's text as one Retext. The same text is no op, and so no undo step.
        private void OnInput()
        {
            // A composition ended by the popover's close (its box leaves the page) has no box to read.
            if (this.source == null) return;
            var value = this.source.Value;
            this.ticket++;
            if (this.linear)
            {
                // Word's linear form: the LaTeX it reads as, or nothing while it does not read yet.
                var tex = Ordinal.Trim(value).Length == 0 ? "" : EquationMath.Tex(value);
                this.Note(tex == null ? "Keep typing: this does not read as an equation yet" : "");
                if (tex == null) return;
                value = tex;
                this.shownTex = ParaText.Clean(tex);
            }

            if (ParaText.Clean(value) == this.Text()) return;

            this.session.Execute(Commands.Retext(this.flow, value), Origins.Typed);
        }

        // Finds the island again after every change. A hidden one closes the popover, and the
        // focus it held goes back to the editor; the
        // status says so unless a hide key of this seat's is on it (its own delete, type-over or
        // undo). Otherwise the box takes other seats' text, its caret kept by the diff, and the
        // preview is drawn again.
        private void OnChanged(Touched touched)
        {
            if (this.id == null) return;

            var gone = this.Hidden();
            if (gone != null)
            {
                var focused = this.box.Contains(Window.Instance.Document.ActiveElement);
                var mine = false;
                var prefix = this.session.Specs.HideKey(this.session.Seat + ".");
                for (var p = 0; p < gone.Props.Count; p++) mine = mine || Ordinal.IndexOf(gone.Props.KeyAt(p), prefix, 0) == 0;
                var path = this.holder;
                this.Close();
                if (!mine) this.session.Status = Deleted;
                if (!focused) return;

                this.surface.Focus();
                this.session.Select(Sel.Caret(path, this.session.Selection.From));
                this.view.ShowSelection();
                this.view.ReadSelection();
                return;
            }

            // A row, a column or a table deleted around its cell hides the cell, not the object, which is then no
            // longer drawn (review F-004): the popover closes too, and says so.
            if (this.Index() < 0 || this.Island(this.id) == null)
            {
                var focused = this.box.Contains(Window.Instance.Document.ActiveElement);
                this.Close();
                this.session.Status = Deleted;
                if (!focused) return;

                this.surface.Focus();
                this.view.ShowSelection();
                return;
            }

            // Never under a composition: its provisional text is the IME's until it ends.
            if (this.source != null && !this.composing && touched.Has(this.flow)) this.Reread();
            this.Show();
        }

        private void Reread()
        {
            var text = this.Text();
            if (this.linear && text == this.shownTex) return;
            if (this.linear)
            {
                // Another seat's LaTeX (or an undo): its linear form, else the LaTeX itself, said once.
                var form = EquationMath.Linear(text, true);
                if (form == null)
                {
                    this.linear = false;
                    this.Marks();
                    this.Note("Changed elsewhere: shown as LaTeX");
                }
                else
                {
                    this.shownTex = text;
                    text = form;
                }
            }

            var before = this.source.Value;
            if (before == text) return;

            var diff = Reconcile.Diff(before, text);
            var area = DomShims.TextArea(this.source);
            var start = Map(area.SelectionStart, diff);
            var end = Map(area.SelectionEnd, diff);
            this.source.Value = text;
            area.SetSelectionRange(start, end);
        }

        // Esc and the close button put the caret after the island, in the editor.
        private void Leave()
        {
            var index = this.Index();
            var path = this.holder;
            this.DropEmpty();
            this.Close();
            if (index < 0) return;

            this.surface.Focus();
            this.session.Select(Sel.Caret(path, index + 1));
            this.view.ShowSelection();
            this.view.ReadSelection();
        }

        private void Close()
        {
            if (this.box == null) return;

            this.box.ParentNode.RemoveChild(this.box);
            this.box = null;
            this.source = null;
            this.modes = null;
            this.note = null;
            this.gallery = null;
            this.galleryKind = null;
            this.linear = false;
            this.shownTex = null;
            this.ticket++;
            this.flow = null;
            this.inputs = null;
            this.id = null;
            this.holder = null;

            // A composition the close cut short holds nothing back.
            this.composing = false;
            this.Release();
        }

        private void Focus()
        {
            if (this.source != null) this.source.Focus();
            else if (this.inputs.Count > 0) this.inputs[0].Focus();
            else this.box.QuerySelector("[data-test=island-close]").Focus();
        }

        // Draws the preview and shows the props, but not in the box being typed in, then places
        // the popover under the island, kept inside the editor's box
        // across, in page coordinates: nothing on the page is positioned. A tall one, such as an
        // image's, may reach past the editor's bottom rather than cover the text above.
        private void Show()
        {
            var item = this.session.Doc.Open(this.holder).Items[this.Index()];
            var text = this.source == null ? "" : this.Text();
            var preview = this.box.QuerySelector("[data-test=island-preview]");
            if (this.renderers.Has(item.Type)) this.renderers.Paint(preview, item.Type, text, item.Props);
            else preview.TextContent = text;
            for (var k = 0; k < this.inputs.Count; k++) if (this.inputs[k] != Window.Instance.Document.ActiveElement) this.inputs[k].Value = item.Props.Get(this.keys[k]) ?? "";

            var at = DomShims.Rect(this.Island(this.id));
            var edge = DomShims.Rect(this.surface);
            this.box.Style.MaxWidth = edge.Width + "px";
            this.box.Style.MaxHeight = edge.Height + "px";
            var own = DomShims.Rect(this.box);
            this.box.Style.Left = (Math.Max(edge.Left, Math.Min(at.Left, edge.Right - own.Width)) + Window.Instance.PageXOffset) + "px";
            this.box.Style.Top = (Math.Max(edge.Top, at.Bottom + 4) + Window.Instance.PageYOffset) + "px";
        }

        // The shown island with this id, or null when the object is hidden or gone.
        private Element Island(string id)
        {
            return DomShims.Find(this.surface, "[data-test=object]", "data-id", id);
        }

        // The object the popover shows when it is hidden; null while it shows. Opens no flow.
        private Item Hidden()
        {
            var shown = this.Find(this.holder, this.id);
            return shown != null && this.session.Specs.IsHidden(shown.Props) ? shown : null;
        }

        // The object with this id in the flow at path; null when there is none.
        private Item Find(string path, string id)
        {
            var flows = this.session.Doc.Flows;
            for (var f = 0; f < flows.Count; f++)
            {
                for (var i = 0; flows[f].Path == path && i < flows[f].Items.Count; i++) if (flows[f].Items[i].Kind == ItemKind.Object && flows[f].Items[i].Id == id) return flows[f].Items[i];
            }

            return null;
        }

        // The open object's item index in the flow it stands in; -1 when it is hidden or gone.
        private int Index()
        {
            var items = this.session.Doc.Open(this.holder).Items;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Kind == ItemKind.Object && items[i].Id == this.id && !this.session.Specs.IsHidden(items[i].Props)) return i;
            }

            return -1;
        }

        // The source's text; "" for a flow nobody typed in, which is not opened here.
        private string Text()
        {
            return ParaText.Read(this.session.Doc, this.flow, this.session.Specs);
        }

        // A box offset after a change: kept before it, moved by it after it, and at the end of
        // the new text inside it.
        private static int Map(int at, TextDiff diff)
        {
            if (at <= diff.Start) return at;
            if (at >= diff.Start + diff.Removed) return at + diff.Inserted.Length - diff.Removed;
            return diff.Start + diff.Inserted.Length;
        }
    }
}
