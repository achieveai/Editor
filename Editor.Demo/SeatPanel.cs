namespace Editor.Demo
{
    using System;
    using System.Web.Html;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// One seat on the page: a toolbar, its editor, and readouts of its version, undo steps,
    /// caret, patch check, unsent edits, last paste and document. The toolbar and the editor keep
    /// their place: every readout that changes size sits below them.
    /// </summary>
    internal sealed class SeatPanel
    {
        public readonly Element Surface;

        private readonly Element offline;
        private readonly Element link;
        private readonly Element version;
        private readonly Element undoDepth;
        private readonly Element redoDepth;
        private readonly Element caret;
        private readonly Element patch;
        private readonly Element inFlight;
        private readonly Element waiting;
        private readonly Element queue;
        private readonly Element heldOps;
        private readonly Element status;
        private readonly Element dump;

        /// <param name="run">Called with the command of the seat's button that was clicked.</param>
        /// <param name="undo">Called when the seat's Undo is clicked.</param>
        /// <param name="redo">Called when the seat's Redo is clicked.</param>
        /// <param name="toggle">Called when the seat's offline switch is clicked.</param>
        /// <param name="insert">Called with the command of an object button that opens the new object's popover.</param>
        public SeatPanel(Element parent, string seat, Action<Command> run, Action undo, Action redo, Action toggle, Action<Command> insert)
        {
            var panel = Html.Add(parent, "section", "seat-" + seat, null);
            var tools = Html.Add(panel, "header", "tools-" + seat, null);
            Html.Add(tools, "strong", null, "Seat " + seat);

            Button(tools, "bold-" + seat, "Bold", () => run(Commands.Toggle(SpecTable.Bold)));
            Button(tools, "color-red-" + seat, "Red", () => run(Commands.Mark(SpecTable.Color, "red")));
            Button(tools, "color-blue-" + seat, "Blue", () => run(Commands.Mark(SpecTable.Color, "blue")));
            Button(tools, "color-none-" + seat, "No colour", () => run(Commands.Mark(SpecTable.Color, null)));
            Button(tools, "h1-" + seat, "H1", () => run(Commands.Block(SpecTable.Heading, "1")));
            Button(tools, "h2-" + seat, "H2", () => run(Commands.Block(SpecTable.Heading, "2")));
            Button(tools, "bullet-" + seat, "Bullets", () => run(Commands.Block(SpecTable.List, "bullet")));
            Button(tools, "number-" + seat, "Numbers", () => run(Commands.Block(SpecTable.List, "number")));
            Button(tools, "quote-" + seat, "Quote", () => run(Commands.Block(SpecTable.Quote, SpecTable.On)));
            Button(tools, "indent-" + seat, "Indent", () => run(Commands.Indent(1)));
            Button(tools, "outdent-" + seat, "Outdent", () => run(Commands.Indent(-1)));
            Button(tools, "align-left-" + seat, "Left", () => run(Commands.Block(SpecTable.Align, "left")));
            Button(tools, "align-center-" + seat, "Centre", () => run(Commands.Block(SpecTable.Align, "center")));
            Button(tools, "align-right-" + seat, "Right", () => run(Commands.Block(SpecTable.Align, "right")));

            // "link-" + seat is the online readout below, so the link button is make-link.
            var url = Html.Add(tools, "input", "link-url-" + seat, null);
            url.SetAttribute("value", "https://example.test");
            Button(tools, "make-link-" + seat, "Link", () => run(Commands.Link(((InputElement)url).Value)));
            Button(tools, "unlink-" + seat, "Unlink", () => run(Commands.Mark(SpecTable.Link, null)));
            Button(tools, "move-up-" + seat, "Move up", () => run(Commands.MoveUp));
            Button(tools, "move-down-" + seat, "Move down", () => run(Commands.MoveDown));
            Button(tools, "accept-" + seat, "Accept", () => run(Commands.Accept));
            Button(tools, "keep-" + seat, "Keep", () => run(Commands.Keep));

            // A note's text is edited in the editor's island popover: a click on the note opens it.
            Button(tools, "note-" + seat, "Note", () => run(Commands.Object("note", "note")));

            // An equation, a SMILES and an image open their popover once in. A SMILES takes a paragraph of its own.
            Button(tools, "equation-" + seat, "Equation", () => insert(Commands.Object("math", "x^2")));
            Button(tools, "smiles-" + seat, "SMILES", () => insert(Commands.Object("smiles", "CCO", null, true)));
            Button(tools, "image-" + seat, "Image", () => insert(Commands.Object("image", null, Props.Empty.With("src", "images/login-workbench.jpg"))));

            // A 2x2 table: the caret goes after it; a click on a cell opens the cell editor.
            Button(tools, "table-" + seat, "Table", () => run(Commands.Table(2, 2)));
            Button(tools, "undo-" + seat, "Undo", undo);
            Button(tools, "redo-" + seat, "Redo", redo);
            this.offline = Html.Add(tools, "button", "offline-" + seat, "");
            this.offline.Bind("click", (element, evt) => toggle());
            this.link = Html.Add(tools, "span", "link-" + seat, "");

            this.Surface = Html.Add(panel, "div", "editor-" + seat, null);

            var head = Html.Add(panel, "header", "readout-" + seat, null);
            Html.Add(head, "span", null, "version");
            this.version = Html.Add(head, "span", "version-" + seat, "");
            Html.Add(head, "span", null, "undo steps");
            this.undoDepth = Html.Add(head, "span", "undo-depth-" + seat, "");
            Html.Add(head, "span", null, "redo steps");
            this.redoDepth = Html.Add(head, "span", "redo-depth-" + seat, "");
            Html.Add(head, "span", null, "caret");
            this.caret = Html.Add(head, "span", "caret-" + seat, "");

            var wire = Html.Add(panel, "header", "readout-wire-" + seat, null);
            Html.Add(wire, "span", null, "in flight");
            this.inFlight = Html.Add(wire, "span", "inflight-" + seat, "");
            Html.Add(wire, "span", null, "waiting ops");
            this.waiting = Html.Add(wire, "span", "buffer-" + seat, "");
            Html.Add(wire, "span", null, "on the wire");
            this.queue = Html.Add(wire, "span", "queue-" + seat, "");
            Html.Add(wire, "span", null, "held ops");
            this.heldOps = Html.Add(wire, "span", "held-" + seat, "");

            var pasted = Html.Add(panel, "header", "readout-status-" + seat, null);
            Html.Add(pasted, "span", null, "status");
            this.status = Html.Add(pasted, "span", "status-" + seat, "");

            this.patch = Html.Add(panel, "div", "patch-badge-" + seat, "");
            this.dump = Html.Add(panel, "pre", "dump-" + seat, "");
        }

        /// <summary>Shows the seat's state and returns its dump.</summary>
        public string Show(Session session, Wire.Link link)
        {
            var text = DocDump.Write(session.Doc);
            this.version.TextContent = session.Version.ToString();
            this.undoDepth.TextContent = session.UndoDepth.ToString();
            this.redoDepth.TextContent = session.RedoDepth.ToString();
            this.offline.TextContent = link.Offline ? "go online" : "go offline";
            this.link.TextContent = link.Offline ? "offline" : "online";
            this.inFlight.TextContent = session.InFlight == null ? "none" : session.InFlight;
            this.waiting.TextContent = session.Waiting.ToString();
            this.queue.TextContent = "up " + link.Up.Count.ToString() + ", down " + link.Down.Count.ToString();
            this.heldOps.TextContent = session.Held.ToString();
            this.dump.TextContent = text;
            this.ShowCaret(session);
            this.ShowStatus(session);
            return text;
        }

        /// <summary>The seat's status: why its last command, undo or redo changed nothing, or what its last paste did not keep.</summary>
        public void ShowStatus(Session session)
        {
            this.status.TextContent = session.Status;
        }

        /// <summary>A status the editor told of after a key's command, undo or redo (EditorControl.Notes).</summary>
        public void ShowNote(string note)
        {
            this.status.TextContent = note;
        }

        public void ShowCaret(Session session)
        {
            var anchor = Place(session, session.Selection.Anchor);
            var head = Place(session, session.Selection.Head);
            this.caret.TextContent = anchor == head ? head : anchor + " to " + head;
        }

        /// <summary>The patch check's verdict: null when the editor's DOM equals a fresh render of its document.</summary>
        public void ShowPatch(string fault)
        {
            Html.Verdict(this.patch, fault == null, fault == null ? "patch ok" : "PATCH DIFF " + fault);
        }

        // Page lifetime: the buttons live as long as the page, so these are never removed.
        // A button that took the mouse press would take the selection out of the editor.
        private static void Button(Element tools, string test, string label, Action click)
        {
            var button = Html.Add(tools, "button", test, label);
            button.Bind("mousedown", (element, evt) => evt.PreventDefault());
            button.Bind("click", (element, evt) => click());
        }

        // "b@16 p0+15": item offset 16 of flow b, which is 15 visible characters into paragraph 0.
        private static string Place(Session session, Pos pos)
        {
            var flow = session.Doc.Open(pos.Path);
            var starts = ParaText.Starts(flow, session.Specs);
            var index = ParaText.IndexAt(starts, pos.Offset);
            return pos.Path + "@" + pos.Offset.ToString() + " p" + index.ToString() + "+" + ParaText.ToVisible(flow, starts[index], pos.Offset, session.Specs).ToString();
        }
    }
}
