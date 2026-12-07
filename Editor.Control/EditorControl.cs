namespace Editor.Control
{
    using System;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.Input;
    using Editor.Control.View;
    using Editor.Core.Commands;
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
