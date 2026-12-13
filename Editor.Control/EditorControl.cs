namespace Editor.Control
{
    using System;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.Input;
    using Editor.Control.View;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Sync;

    /// <summary>An editor on a host element: a view of the session, the input that feeds it (the body's and the table cells'), the island popover and the table tools.</summary>
    public sealed class EditorControl
    {
        private readonly Element host;
        private readonly Session session;
        private readonly EditorView view;
        private readonly InputRouter router;
        private readonly IslandEditor islands;
        private readonly CellInput cells;
        private readonly TableTools tables;
        private readonly Action<Touched> redraw;
        private bool mounted = true;

        private EditorControl(Element host, Session session, IslandRenderers renderers)
        {
            this.host = host;
            this.session = session;
            this.view = new EditorView(host, session, renderers);
            this.router = new InputRouter(host, this.view, session);
            this.cells = new CellInput(host, this.view, session);
            this.redraw = this.view.Redraw;
            session.Changed += this.redraw;

            // After the redraw: the popover finds its island in the redrawn DOM.
            this.islands = new IslandEditor(host, this.view, session, renderers);
            this.tables = new TableTools(host, this.view, session, this.router);
        }

        public static EditorControl Mount(Element host, Session session)
        {
            return new EditorControl(host, session, new IslandRenderers());
        }

        /// <summary>Mounts with the host's island renderers: an object of a type in it is drawn by its renderer.</summary>
        public static EditorControl Mount(Element host, Session session, IslandRenderers renderers)
        {
            return new EditorControl(host, session, renderers);
        }

        internal Element Host { get { return this.host; } }

        internal Session Session { get { return this.session; } }

        /// <summary>Puts the focus back in the editor, with the session's selection, as after a toolbar menu.</summary>
        public void Focus()
        {
            DomShims.FocusStill(this.host);
            this.view.ShowSelection();
        }

        /// <summary>Reads the browser's selection and typed text into the session, as before a command.</summary>
        internal void Sync()
        {
            this.router.Sync();
        }

        /// <summary>Runs a command on the editor's selection, as a toolbar does.</summary>
        public void Run(Command command)
        {
            this.router.Run(command);
        }

        /// <summary>
        /// Runs a command that adds an object, as a toolbar does, and opens the popover on it. A
        /// command that adds nothing says why in the session's Status and opens nothing.
        /// </summary>
        public void Insert(Command command)
        {
            this.router.Run(command);
            if (this.session.Status.Length == 0) this.islands.OpenBefore();
        }

        /// <summary>
        /// Alt+= puts in a new empty equation, as Word does (<see cref="Commands.Equation"/>: Display on an empty line,
        /// else inline), with the popover on it. Without this call the key stays the browser's; the toolbar's Equation turns it on.
        /// </summary>
        internal void AllowEquations()
        {
            this.router.AltEquals = () => this.Insert(Commands.Equation(""));
        }

        /// <summary>A pasted picture file goes in as an image (<see cref="InsertImage"/>); without this call a paste takes only text. The toolbar's inserts turn it on.</summary>
        internal void AllowImages()
        {
            this.router.PastedImage = file => this.InsertImage(file, false);
        }

        /// <summary>
        /// Puts a picture file in as an image (<see cref="ImageFile"/>) once it is read, with the popover on it when
        /// <paramref name="popover"/>. Text selected meanwhile is not replaced: the picture goes in at the caret; an
        /// editor gone by then takes nothing. A file the browser cannot draw is refused with the note a refused src gets.
        /// </summary>
        internal void InsertImage(File file, bool popover)
        {
            var asked = this.session.Selection;
            ImageFile.Read(file, url =>
            {
                if (!this.mounted) return;
                // Refused as a command, so the host's note shows it (Notes), as for a .txt.
                if (url == null)
                {
                    this.Run((doc, sel, marks, specs, ids) => new Edit(new System.Collections.Generic.List<Editor.Core.Ops.Op>(), sel, marks, Commands.ImageSource));
                    return;
                }

                var now = this.session.Selection;
                if (!now.SameAs(asked)) this.session.Select(Sel.Caret(now.Path, now.Head.Offset));
                var command = Commands.Object(Markdown.Image, null, Props.Empty.With("src", url).With("alt", file.Name));
                if (popover) this.Insert(command);
                else this.Run(command);
            });
        }

        /// <summary>Pastes html, else plain text, at the selection, as a paste does (the toolbar's Paste button).</summary>
        internal void Paste(string html, string text)
        {
            this.router.PasteText(html, text);
        }

        /// <summary>Undo: takes back this seat's own newest edit. Other seats' edits stay.</summary>
        public void Undo()
        {
            this.router.Replay(false);
        }

        /// <summary>Redo: brings back the edit this seat undid last.</summary>
        public void Redo()
        {
            this.router.Replay(true);
        }

        /// <summary>Paints every island again, as after a renderer changed.</summary>
        public void Repaint()
        {
            this.view.Repaint();
        }

        /// <summary>
        /// Watches the patch law. Now and after every redraw, <paramref name="watch"/> is given
        /// null when the surface equals a fresh render of the document, or else the first
        /// paragraph that differs.
        /// </summary>
        public void Watch(Action<string> watch)
        {
            this.view.Watch(watch);
        }

        /// <summary>
        /// Tells <paramref name="noted"/> the session's Status after each key's command, undo or
        /// redo, so a key that changes nothing says why ("Locked block in the selection").
        /// </summary>
        public void Notes(Action<string> noted)
        {
            this.router.Noted = noted;
        }

        /// <summary>Stops listening and closes the popover. The host keeps what was last drawn.</summary>
        public void Unmount()
        {
            this.mounted = false;
            this.session.Changed -= this.redraw;
            try
            {
                // Ends a composition still going on, whose read-back may throw (a Changed handler's throw reaches it).
                this.router.Detach();
            }
            finally
            {
                this.cells.Detach();
                this.tables.Detach();
                this.islands.Detach();
            }
        }
    }
}
