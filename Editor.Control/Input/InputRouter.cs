namespace Editor.Control.Input
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.View;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// The two lanes, in the body and in each table cell alike: a cell is an editing host of its
    /// own whose flow holds paragraphs, so the same keys, commands and toolbar act there (the
    /// view's hosts). Native: text typed or deleted inside one paragraph is left to the browser,
    /// and read back into ops once it is done. Managed: anything else is stopped, and a command
    /// does it on the model; a paste, copy and cut too. What no command does yet, such as a drop, is only stopped.
    /// A composition (an IME) is native to its end: nothing is read back and other seats' ops
    /// are held until then, so the browser's DOM stays still under it; nothing is sent until it commits.
    /// </summary>
    public sealed class InputRouter
    {
        // The typing and deleting keys. Inside one paragraph the browser may act on them.
        private const string Keys =
            " insertText insertReplacementText deleteContentBackward deleteContentForward deleteWordBackward deleteWordForward ";

        private readonly Element surface;
        private readonly EditorView view;
        private readonly Session session;
        private readonly Action<Element, ElementEvent> beforeInput;
        private readonly Action<Element, ElementEvent> input;
        private readonly Action<Element, ElementEvent> keyDown;
        private readonly Action<Element, ElementEvent> compositionStart;
        private readonly Action<Element, ElementEvent> compositionEnd;
        private readonly Action<Element, ElementEvent> blur;
        private readonly Action<Element, ElementEvent> mouseDown;
        private readonly Action<ElementEvent> selectionChange;
        private readonly Action arriving;
        private readonly Action<Element, ElementEvent> paste;
        private readonly Action<Element, ElementEvent> copy;
        private readonly Action<Element, ElementEvent> cut;

        // While composing: the flow and the paragraph the composition is in, by index. Nothing
        // redraws under it, as other seats' ops are held and every local action ends the composition first.
        private bool composing;
        private string composingPath;
        private int composingParagraph;

        // The selection across paragraphs the composition replaces, as it was at its start; null
        // for none. Nothing deletes it until the composition commits text (End).
        private Sel replacing;

        // "ArrowUp" or "ArrowDown" pressed at a caret in the body, until the move it makes is read
        // (CrossTable); null for none.
        private string vertical;

        public InputRouter(Element surface, EditorView view, Session session)
        {
            this.surface = surface;
            this.view = view;
            this.session = session;
            this.beforeInput = this.OnBeforeInput;
            this.input = this.OnInput;
            this.paste = this.OnPaste;
            this.copy = (element, evt) => this.Copy(evt, false);
            this.cut = (element, evt) => this.Copy(evt, true);
            this.keyDown = this.OnKeyDown;
            this.compositionStart = this.OnCompositionStart;
            this.compositionEnd = this.OnCompositionEnd;
            this.blur = this.OnCompositionEnd;

            // A click in the editor moves the caret but does not end a composition, so it is
            // ended here, before the caret moves (capture phase). A press on an island picks it:
            // the browser would put the caret after it.
            this.mouseDown = (element, evt) =>
            {
                this.vertical = null;
                this.Commit();
                if (this.view.Pick(evt.Target)) evt.PreventDefault();
            };
            this.selectionChange = this.OnSelectionChange;

            // A click's caret reaches the session at its selectionchange; a batch landing first would
            // redraw and put back the old one, so the browser's is read before it.
            this.arriving = () => this.Settle(false);
            session.Arriving += this.arriving;

            surface.Bind("beforeinput", this.beforeInput);
            surface.Bind("input", this.input);
            surface.Bind("paste", this.paste);
            surface.Bind("copy", this.copy);
            surface.Bind("cut", this.cut);
            surface.Bind("keydown", this.keyDown);
            surface.Bind("compositionstart", this.compositionStart);
            surface.Bind("compositionend", this.compositionEnd);
            surface.Bind("blur", this.blur);
            surface.Bind("mousedown", this.mouseDown, true);
            Window.Instance.Document.AddEventListener("selectionchange", this.selectionChange);
        }

        /// <summary>Told the session's Status after each command, undo or redo (EditorControl.Notes).</summary>
        public Action<string> Noted;

        /// <summary>Given a pasted picture file, when the paste holds nothing else (EditorControl.AllowImages); null: a paste takes only text.</summary>
        public Action<File> PastedImage;

        /// <summary>Word's Alt+=, a new equation (EditorControl.AllowEquations); null: the key stays the browser's.</summary>
        public Action AltEquals;

        /// <summary>
        /// Stops listening. A composition still going on ends here: its text is read back and the
        /// other seats' held ops come in, so the seat is not left holding them.
        /// </summary>
        public void Detach()
        {
            try
            {
                if (this.composing) this.End();
            }
            finally
            {
                // Unbound even when the read-back throws: else the gone editor still takes keys.
                this.Unbind();
            }
        }

        private void Unbind()
        {
            this.surface.UnBind("beforeinput", this.beforeInput);
            this.surface.UnBind("input", this.input);
            this.surface.UnBind("paste", this.paste);
            this.surface.UnBind("copy", this.copy);
            this.surface.UnBind("cut", this.cut);
            this.surface.UnBind("keydown", this.keyDown);
            this.surface.UnBind("compositionstart", this.compositionStart);
            this.surface.UnBind("compositionend", this.compositionEnd);
            this.surface.UnBind("blur", this.blur);
            this.surface.UnBind("mousedown", this.mouseDown, true);
            Window.Instance.Document.RemoveEventListener("selectionchange", this.selectionChange);
            this.session.Arriving -= this.arriving;
        }

        /// <summary>
        /// The managed lane: runs a command on the selection. A composition is ended, and text
        /// the browser typed and the selection it holds are read, so the command acts on what
        /// the user sees.
        /// </summary>
        public void Run(Command command)
        {
            this.Commit();
            this.Settle();
            this.Execute(command, Origins.Command);
        }

        // A command, then its selection in the browser: one that only moves the selection, as the
        // first Backspace beside a locked block picks it, has no ops for the view to draw.
        private void Execute(Command command, string origin)
        {
            this.session.Execute(command, origin);
            if (this.view.OwnsSelection()) this.view.ShowSelection();
            this.Note();
        }

        private void Note()
        {
            if (this.Noted != null) this.Noted(this.session.Status);
        }

        /// <summary>
        /// Undo, or redo: takes back the seat's own newest edit, or brings back the one it undid
        /// last. A composition is ended and typed text is read first, so it is the edit taken back.
        /// </summary>
        public void Replay(bool redo)
        {
            this.Commit();
            this.Settle();
            if (redo) this.session.Redo();
            else this.session.Undo();
            this.Note();
        }

        private void OnBeforeInput(Element element, ElementEvent evt)
        {
            var input = DomShims.Input(evt);
            var type = input.InputType;

            // A composition cannot be stopped: the browser types it, and it is read back at its end.
            if (type == "insertCompositionText") return;

            // Input from outside the composition: it ended without saying so.
            if (this.composing && !input.IsComposing) this.End();

            // The selection is read before anything acts on it: the selectionchange that tells
            // of a caret move can come after the next key.
            this.Settle();

            // Pending marks: the browser would type the text plain, so the insert is ours. A
            // spell-check replacement stays native: it takes the look of the word it replaces.
            var styled = this.session.Marks != null && type == "insertText";
            if (!styled && this.IsNative(type)) return;

            evt.PreventDefault();
            var command = Pick(type, input.Data);

            // Text a command inserts is still typing: the letters after it go on with its undo step.
            if (command != null) this.Execute(command, type.IndexOf("Text") >= 0 ? Origins.Typed : Origins.Command);
        }

        // A space the browser typed may end an input rule's prefix ("- " makes a bullet). The rule
        // is a command of its own, after the space is read, so one undo brings the prefix back.
        // Never during a composition, and only when a rule applies: a command that changes
        // nothing would end the typing undo step.
        private void OnInput(Element element, ElementEvent evt)
        {
            this.CatchUp();
            var input = DomShims.Input(evt);
            if (this.composing || input.InputType != "insertText" || input.Data != " ") return;

            var rule = Commands.InputRule(this.session.Doc, this.session.Selection, this.session.Specs);
            if (rule != null) this.session.Execute(rule);
        }

        // A paste is the model's: the browser's own is stopped, and the clipboard's html, else its
        // plain text, goes in as one edit. A composition is ended and typed text is read first. A picture file goes to
        // PastedImage when the html keeps nothing (only breaks): a screenshot, or a browser's or Office's "Copy image",
        // whose <img> points at another host or a file. A table copied with a picture of it (Excel) stays a table.
        private void OnPaste(Element element, ElementEvent evt)
        {
            evt.PreventDefault();
            var data = DomShims.Clipboard(evt).ClipboardData;
            this.Commit();
            this.Settle();
            var html = data.GetData("text/html");
            var picture = this.PastedImage == null ? null : Picture(data);
            if (picture != null && (string.IsNullOrEmpty(html) || this.session.Html == null || Empty(this.session.Html.Read(html).Items)))
            {
                this.PastedImage(picture);
                return;
            }

            this.session.Paste(html, data.GetData("text/plain"));
            this.Note();
        }

        /// <summary>Pastes html, else plain text, as a paste does: the toolbar's Paste button reads them from the clipboard.</summary>
        internal void PasteText(string html, string text)
        {
            this.Commit();
            this.Settle();
            this.session.Paste(html, text);
            this.Note();
        }

        // The clipboard's first picture file; null for none.
        private static File Picture(DataTransfer data)
        {
            for (var i = 0; i < data.Items.Length; i++)
            {
                if (data.Items[i].Kind == "file" && data.Items[i].Type.IndexOf("image/") == 0) return data.Items[i].GetAsFile();
            }

            return null;
        }

        private static bool Empty(List<Item> items)
        {
            for (var i = 0; i < items.Count; i++) if (items[i].Kind != ItemKind.Break) return false;
            return true;
        }

        // A copy, or a cut, is the model's too (step 5): the browser's own copy holds data-color
        // spans, which carry no style, so pasted back they would lose their colour. The clipboard
        // gets the selection's live text as html and as plain text, one line per paragraph and per
        // line break (U+2028 is no line in a plain text editor); a cut
        // then deletes the selection. At a caret both leave the event to the browser: there is nothing to copy.
        private void Copy(ElementEvent evt, bool cut)
        {
            this.Commit();
            this.Settle();

            // A cut over a locked block is refused, as typing is: it would take the block and copy nothing.
            if (cut && Commands.HoldsLocked(this.session.Doc.Open(this.session.Selection.Path), this.session.Selection, this.session.Specs))
            {
                evt.PreventDefault();
                this.session.Status = Commands.LockedSelection;
                this.Note();
                return;
            }

            var copied = this.session.Copy();
            if (copied == null) return;

            evt.PreventDefault();
            var data = DomShims.Clipboard(evt).ClipboardData;
            data.SetData("text/html", copied.Text);
            data.SetData("text/plain", copied.Content.Substring(1).Replace(ParaText.Island, "").Replace(ParaText.Line, "\n"));
            if (cut) this.Run(Commands.Delete);
        }

        // The marks: Ctrl+B, I, U, Ctrl+Shift+X (strikethrough), Ctrl+. and Ctrl+, (super- and
        // subscript), Ctrl+Shift+H (highlight), Ctrl+E (code), Ctrl+\\ (clear formatting); Alt+= (a new equation, AltEquals); undo: Ctrl+Z, and Ctrl+Y
        // or Ctrl+Shift+Z. Cmd on a Mac. The browser's own bold, italic, underline and undo never
        // run. Run and Replay end a composition first.
        private void OnKeyDown(Element element, ElementEvent evt)
        {
            // A key read before the selectionchange of an armed ArrowUp or ArrowDown (input can run ahead of that task)
            // settles the move first, as the selectionchange would: a letter never types in the cell it landed in.
            if (this.vertical != null) this.OnSelectionChange(null);
            this.vertical = null;
            if (this.StepOverTable(evt)) return;
            if (this.ArmVertical(evt)) return;
            if (this.TabIndent(evt)) return;
            if (evt.AltKey && !evt.CtrlKey && !evt.MetaKey && evt.Key == "=" && evt.KeyCode != 229 && !this.composing && this.AltEquals != null)
            {
                evt.PreventDefault();
                this.AltEquals();
                return;
            }

            var key = evt.CtrlKey || evt.MetaKey ? evt.Key.ToLowerCase() : "";
            var mark = key == "b" ? SpecTable.Bold : key == "i" ? SpecTable.Italic : key == "u" ? SpecTable.Underline
                : key == "." ? SpecTable.Super : key == "," ? SpecTable.Sub
                : key == "x" && evt.ShiftKey ? SpecTable.Strike : key == "h" && evt.ShiftKey ? SpecTable.Highlight : key == "e" && !evt.ShiftKey ? SpecTable.Code : null;
            if (mark == null && key != "\\" && key != "z" && key != "y") return;

            evt.PreventDefault();
            if (mark != null) this.Run(Commands.Toggle(mark));
            else if (key == "\\") this.Run(Commands.Clear);
            else this.Replay(key == "y" || evt.ShiftKey);
        }

        // Tab and Shift+Tab in the body indent and outdent the paragraphs of the selection (list items change level),
        // as in Word, and the focus never leaves the editor. A cell is CellInput's (next and previous cell). Ctrl, Alt,
        // Cmd and the keys of a composition stay the browser's.
        private bool TabIndent(ElementEvent evt)
        {
            if (evt.Key != "Tab" || evt.CtrlKey || evt.MetaKey || evt.AltKey || evt.KeyCode == 229 || this.composing) return false;

            var focus = DomShims.Selection().FocusNode;
            if (focus != null && this.view.CellOf(focus) != null) return false;

            evt.PreventDefault();
            this.Run(Commands.Indent(evt.ShiftKey ? -1 : 1));
            return true;
        }

        // ArrowRight or ArrowLeft at a caret in the body right beside a table steps over the table,
        // as over any island: Chromium would put the caret into the table's first or last cell, an
        // editing host of its own, and the next letter would type there. Enter on a picked table goes
        // into it. Shift, Ctrl, Alt or Cmd with the arrow, and keys of a composition, stay the browser's.
        private bool StepOverTable(ElementEvent evt)
        {
            var right = evt.Key == "ArrowRight";
            if (!right && evt.Key != "ArrowLeft") return false;
            if (evt.ShiftKey || evt.CtrlKey || evt.MetaKey || evt.AltKey || evt.KeyCode == 229 || this.composing) return false;

            this.Settle();
            var sel = this.session.Selection;
            if (!this.view.OwnsSelection() || sel.Path != Doc.Body || sel.From != sel.To) return false;

            // The unit the arrow crosses: the next shown item to the right, the one before to the left.
            var items = this.session.Doc.Open(Doc.Body).Items;
            var step = right ? 1 : -1;
            var at = right ? sel.From : sel.From - 1;
            while (at >= 0 && at < items.Count && this.session.Specs.IsHidden(items[at].Props)) at += step;
            if (at < 0 || at >= items.Count || items[at].Kind != ItemKind.Object || items[at].Type != TableGrid.Type) return false;

            evt.PreventDefault();
            this.session.Select(Sel.Caret(Doc.Body, right ? at + 1 : at));
            this.view.ShowSelection();
            return true;
        }

        // ArrowUp or ArrowDown at a caret in the body: the browser moves a line, and from the line
        // beside a table Chromium puts the caret into one of its cells, an editing host of its own,
        // where the next letter would type. The browser still makes the move, as a line of a wrapped
        // paragraph is only known to it; CrossTable reads where it went.
        private bool ArmVertical(ElementEvent evt)
        {
            if (evt.Key != "ArrowUp" && evt.Key != "ArrowDown") return false;
            if (evt.ShiftKey || evt.CtrlKey || evt.MetaKey || evt.AltKey || evt.KeyCode == 229 || this.composing) return false;

            this.Settle();
            var sel = this.session.Selection;
            if (!this.view.OwnsSelection() || sel.Path != Doc.Body || sel.From != sel.To) return false;
            this.vertical = evt.Key;
            return true;
        }

        // The move of an armed ArrowUp or ArrowDown that landed in a cell of a body table crosses the
        // table instead: down to the start of the next visible paragraph, up to the end of the one
        // before (beside the table when there is none). Paragraphs by their visible breaks
        // (ParaText.Starts): hidden text after the table (it replaced a paragraph's text) or a hidden
        // break (an Enter undone) would otherwise hold the caret in the table's paragraph, where a
        // letter makes a new one. True when it moved the caret.
        private bool CrossTable()
        {
            var down = this.vertical == "ArrowDown";
            this.vertical = null;
            var focus = DomShims.Selection().FocusNode;
            var cell = focus == null ? null : this.view.CellOf(focus);
            if (cell == null) return false;

            var flow = this.session.Doc.Open(Doc.Body);
            var items = flow.Items;
            var table = -1;
            for (var i = 0; i < items.Count && table < 0; i++)
            {
                if (items[i].Kind == ItemKind.Object && this.view.TablePath(cell) == Doc.Body + "/" + items[i].Id) table = i;
            }

            if (table < 0) return false;

            var starts = ParaText.Starts(flow, this.session.Specs);
            var own = ParaText.IndexAt(starts, table);
            var at = table;
            if (down && own + 1 < starts.Count) at = starts[own + 1] + 1;
            else if (down) at = table + 1;
            else if (own > 0) at = starts[own];
            this.session.Select(Sel.Caret(Doc.Body, at));
            this.view.ShowSelection();
            return true;
        }

        private void OnSelectionChange(ElementEvent evt)
        {
            // A real move clears the last command's note: it spoke of the selection that was. A move
            // CrossTable redirected is one too.
            var was = this.session.Selection;
            if (this.vertical == null || this.composing || !this.CrossTable()) this.Settle(false);
            if (this.session.Status.Length == 0 || this.session.Selection.SameAs(was)) return;
            this.session.Status = "";
            this.Note();
        }

        // A composition starts at a caret inside one paragraph: the browser would delete a
        // selection across paragraphs natively and merge their nodes, which the read-back of one
        // paragraph cannot follow. So the caret goes to that selection's start, where the
        // composition types, and its committed text is typed over the selection at its end, as one
        // edit (End). A composition given up sends nothing, leaves no undo or redo, and puts the
        // selection back.
        // Other seats' ops are held until it ends; the hold is set last, after anything that can
        // throw, so a failed start holds nothing.
        private void OnCompositionStart(Element element, ElementEvent evt)
        {
            this.Settle();
            var selection = DomShims.Selection();
            var host = this.view.SelectionHost();
            this.replacing = null;
            if (host != null && this.view.ParagraphOf(host, selection.AnchorNode) != this.view.ParagraphOf(host, selection.FocusNode))
            {
                this.replacing = this.session.Selection;
                this.session.Select(Sel.Caret(this.replacing.Path, this.replacing.From));
                this.view.ShowSelection();
            }

            host = this.view.SelectionHost();
            this.composingPath = host == null ? null : this.view.PathOf(host);
            this.composingParagraph = host != null ? this.view.ParagraphOf(host, selection.FocusNode) : -1;
            this.session.Hold = true;
            this.composing = true;
        }

        // The end of a composition, or a blur during one, which ends it too. Runs once.
        private void OnCompositionEnd(Element element, ElementEvent evt)
        {
            if (this.composing) this.End();
        }

        // Ends a composition: the browser commits its text on blur (compositionend runs inside
        // Blur). In a cell the cell has the focus, as its own editing host. The surface's blur
        // listener never hears a cell's blur (blur does not bubble), so a composition the blur
        // left going, as when no compositionend came, is ended here: the action after it never
        // runs on a seat that still holds.
        private void Commit()
        {
            if (!this.composing) return;

            var host = this.view.SelectionHost() ?? this.surface;
            host.Blur();
            if (host == this.surface) this.surface.Focus();
            else DomShims.FocusStill(host);
            if (this.composing) this.End();
        }

        // The composition's paragraph is read back as one edit, in the pending marks' look (only
        // here: other native text, as a spell-check fix, takes the look of what it replaces).
        // The caret is the browser's when it is still in that paragraph, else the paragraph's end.
        // The selection is read before the held ops come in, so they move it as they move the
        // text, and the redraw shows it.
        // A composition that replaces a selection across paragraphs goes in as typing over it
        // (ReplaceSelection), before the held ops come in.
        private void End()
        {
            this.composing = false;
            var replacing = this.replacing;
            this.replacing = null;
            try
            {
                if (replacing == null || !this.ReplaceSelection(replacing)) this.ReadComposition();
            }
            finally
            {
                // Released even when the read-back throws: else the seat holds every later op.
                this.session.Hold = false;
            }
        }

        // The composition typed at the start of the selection it replaces (OnCompositionStart), so
        // its paragraph reads as the model's with the committed text at that point. That text is
        // typed over the selection as a key's would be: one command, so a locked block refuses it
        // as it refuses typing, and the insert and the delete are one edit, in the document
        // and sent whole before any listener hears of it. A composition that committed nothing, as
        // one given up, changes nothing and puts the selection back, as the user still sees it.
        // False when the paragraph changed otherwise: it is read back as it is (ReadComposition).
        private bool ReplaceSelection(Sel replaced)
        {
            var paragraph = this.composingParagraph;
            var host = this.composingPath == replaced.Path ? this.view.HostFor(replaced.Path) : null;
            if (host == null || !this.view.Has(host, paragraph)) return false;

            var flow = this.session.Doc.Open(replaced.Path);
            var start = this.view.StartOf(host, paragraph);
            var at = ParaText.ToVisible(flow, start, replaced.From, this.session.Specs);
            var diff = Reconcile.Diff(ParaText.Text(flow, start, this.session.Specs), ParaText.Clean(this.view.TextOf(host, paragraph)), at);
            if (diff.Removed > 0 || diff.Start != at) return false;

            var typed = diff.Inserted;
            try
            {
                if (typed.Length > 0) this.session.Execute((doc, sel, marks, specs, ids) => Commands.Type(typed)(doc, replaced, marks, specs, ids), Origins.Typed);
                else this.session.Select(replaced);
            }
            finally
            {
                // The paragraph is drawn as the model has it, even when a listener threw: a refused
                // commit leaves the browser's text in it.
                this.view.Check(host, paragraph);
                if (this.view.OwnsSelection()) this.view.ShowSelection();
            }

            this.Note();
            return true;
        }

        // The composition's paragraph read back as one edit.
        private void ReadComposition()
        {
            var paragraph = this.composingParagraph;
            var selection = DomShims.Selection();
            var host = this.composingPath == null ? null : this.view.HostFor(this.composingPath);
            if (host != null && this.view.Has(host, paragraph))
            {
                var text = this.view.TextOf(host, paragraph);
                var start = this.view.StartOf(host, paragraph);
                var inside = this.view.SelectionHost() == host && this.view.ParagraphOf(host, selection.FocusNode) == paragraph;
                this.session.ReadBack(
                    this.composingPath,
                    start,
                    text,
                    inside ? this.view.TextBefore(host, selection.FocusNode, selection.FocusOffset) : text.Length,
                    this.session.Marks);
            }

            this.view.Check(host, paragraph);
            if (this.view.OwnsSelection()) this.view.ReadSelection();
        }

        // Text the browser typed goes into the model, then the selection it holds. In that order:
        // the browser can change text without an input event, and offsets are read from the model.
        // Not while composing: the composition is read once, at its end. Before an action, a
        // selection that spans two hosts (the body and a cell) is clamped to its anchor's (the
        // view's Clamp), so nothing acts on the last range the session held; a move or a batch
        // arriving leaves it be, as a drag is still going on.
        private void Settle()
        {
            this.Settle(true);
        }

        private void Settle(bool clamp)
        {
            if (this.composing) return;
            if (clamp && this.view.Clamp()) return;
            if (!this.view.OwnsSelection()) return;

            this.CatchUp();
            this.view.ReadSelection();
        }

        /// <summary>
        /// Reads what the browser holds into the session, as a command does first: a key or a click
        /// can come before the selectionchange of the move just made.
        /// </summary>
        public void Sync()
        {
            this.Commit();
            var was = this.session.Selection;
            this.Settle();

            // A move read in here clears the last note, as OnSelectionChange does: its selectionchange,
            // coming after, sees no move (PR #249 review).
            if (this.session.Status.Length == 0 || this.session.Selection.SameAs(was)) return;
            this.session.Status = "";
            this.Note();
        }

        // The command that does what the browser was about to do. Null when there is none yet.
        private static Command Pick(string type, string data)
        {
            if (type == "insertParagraph") return Commands.Enter;
            if (type == "insertLineBreak") return Commands.Type(ParaText.Line);
            if (Keys.IndexOf(" " + type + " ") < 0) return null;
            if (type.IndexOf("delete") < 0) return data == null ? null : Commands.Type(data);
            return type.IndexOf("Backward") >= 0 ? (Command)Commands.Backspace : Commands.Delete;
        }

        // Native: a text change that stays inside one paragraph and takes no island. A delete at
        // the paragraph's edge would join two. A delete beside an island, or a key over a range
        // that holds one, is a command's: the browser would take the island's node.
        private bool IsNative(string type)
        {
            var host = this.view.SelectionHost();
            if (Keys.IndexOf(" " + type + " ") < 0 || host == null) return false;

            var selection = DomShims.Selection();
            var paragraph = this.view.ParagraphOf(host, selection.FocusNode);
            if (paragraph < 0 || paragraph != this.view.ParagraphOf(host, selection.AnchorNode)) return false;

            // The units the key takes: the range, or at a caret the one a delete takes.
            var head = this.view.TextBefore(host, selection.FocusNode, selection.FocusOffset);
            var anchor = this.view.TextBefore(host, selection.AnchorNode, selection.AnchorOffset);
            var text = this.view.TextOf(host, paragraph);
            var from = Math.Min(head, anchor);
            var to = Math.Max(head, anchor);

            // Beside an island alone in its paragraph, text may take a paragraph of its own (Commands.Type).
            if (from == to && type == "insertText" && text == ParaText.Island) return false;
            if (from == to && type.IndexOf("delete") >= 0)
            {
                from = type.IndexOf("Backward") >= 0 ? from - 1 : from;
                to = from + 1;
                if (from < 0 || to > text.Length) return false;
            }

            // U+FFFC: an island (ParaText.Island).
            return text.Substring(from, to - from).IndexOf('\uFFFC') < 0;
        }

        // Reads the paragraph under the caret back into ops, then checks its DOM against the model.
        // Not while composing.
        private void CatchUp()
        {
            if (this.composing) return;

            var selection = DomShims.Selection();
            var host = this.view.SelectionHost();
            var paragraph = host != null ? this.view.ParagraphOf(host, selection.FocusNode) : -1;
            if (host != null && this.view.Has(host, paragraph))
            {
                this.session.ReadBack(
                    this.view.PathOf(host),
                    this.view.StartOf(host, paragraph),
                    this.view.TextOf(host, paragraph),
                    this.view.TextBefore(host, selection.FocusNode, selection.FocusOffset));

                // Before the check: a swapped paragraph puts back the session's caret.
                this.view.ReadSelection();
            }

            this.view.Check(host, paragraph);
        }
    }
}
