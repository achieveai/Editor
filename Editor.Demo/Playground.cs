namespace Editor.Demo
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control;
    using Editor.Control.View;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Sunlight.Framework;

    /// <summary>
    /// The playground (/editor-playground.html): one editor with the toolbar, and its Markdown beside
    /// it. The Markdown box can be edited and loaded back. An authority in the page takes the edits.
    /// </summary>
    internal sealed class Playground
    {
        public const string Sample =
            "# Editor playground\n\n"
            + "Type anywhere. Select some text and try the **toolbar** above.\n\n"
            + "## Things to try\n\n"
            + "- Make a word **bold** with Ctrl+B\n"
            + "- Press Ctrl+K to add a link, like [this one](https://example.com)\n"
            + "- Turn a line into a heading, a list or a quote\n\n"
            + "1. Numbered lists count by themselves\n"
            + "2. Indent and outdent move an item in and out\n\n"
            + "> A quote stands apart from the text around it.\n\n"
            + "Type in a table's cells as in the text. Tab moves to the next cell; Enter starts a new line in one.\n\n"
            + "<!-- table cols: 2* 120px 1* -->\n"
            + "| Task | Owner | Notes |\n"
            + "| --- | --- | --- |\n"
            + "| Write the plan | Ana | First draft is done |\n"
            + "| Review it | Ben | Due Friday |\n\n"
            + "Undo with Ctrl+Z and redo with Ctrl+Y. The Markdown on the right follows as you type.";

        private static readonly NamedLogger Log = Logger.ForCategory("Editor");

        private readonly Element surface;
        private readonly Element tools;
        private readonly Element note;
        private readonly Element markdown;
        private readonly Element losses;
        private readonly IslandDrawings drawings = new IslandDrawings();
        private readonly IslandRenderers renderers = new IslandRenderers();
        private readonly Action<Touched> changed;
        private readonly Action<Batch> outgoing;
        private readonly Action<string, int> acked;

        private Authority authority;
        private Session session;
        private EditorControl editor;
        private EditorToolbar toolbar;
        private bool showing;
        private bool reading;

        public Playground(Element root)
        {
            this.changed = touched => this.ShowMarkdownSoon();
            this.outgoing = batch => this.authority.Submit(batch);
            this.acked = (id, version) => this.session.Ack(id, version);
            this.drawings.AddTo(this.renderers);

            // Page lifetime: these controls live as long as the page, so their handlers are never removed.
            var head = Html.Add(root, "header", null, null);
            Html.Add(head, "strong", null, "Editor playground");
            Html.Add(head, "button", "play-reset", "Start over").Bind("click", (button, evt) => this.Open(Sample));
            Html.Add(head, "button", "play-clear", "Empty page").Bind("click", (button, evt) => this.Open(""));
            var demo = Html.Add(head, "a", null, "Two-seat co-editing demo");
            demo.SetAttribute("href", "editor-demo.html");
            Html.Add(head, "span", "build-id", "build " + BuildStamp.Id);
            Window.Instance.Bind("awb-smiles-ready", (window, evt) => { if (this.editor != null) this.editor.Repaint(); });

            var main = Html.Add(root, "main", null, null);
            var page = Html.Add(main, "section", "play-page", null);
            this.tools = Html.Add(page, "div", "play-toolbar", null);
            this.surface = Html.Add(page, "div", "editor-play", null);
            this.note = Html.Add(page, "p", "play-note", "");
            this.note.SetAttribute("role", "status");

            var side = Html.Add(main, "section", "play-side", null);
            var bar = Html.Add(side, "header", null, null);
            Html.Add(bar, "strong", null, "Markdown");
            Html.Add(bar, "button", "play-load", "Load into the editor").Bind("click", (button, evt) => this.Open(((TextAreaElement)this.markdown).Value));
            this.markdown = Html.Add(side, "textarea", "play-markdown", null);
            this.markdown.SetAttribute("spellcheck", "false");
            this.markdown.SetAttribute("aria-label", "The document as Markdown");
            this.losses = Html.Add(side, "p", "play-losses", "");
        }

        /// <summary>Starts again from <paramref name="text"/>, read as Markdown. Text it cannot read leaves the page as it was.</summary>
        public void Open(string text)
        {
            var specs = SpecTable.Standard();
            var reader = new Session("F", "file", new Doc(), 0, specs);
            if (text.Length > 0)
            {
                // As a file: it may add tables, and keeps what Markdown cannot say as raw blocks.
                var read = reader.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", text) });
                if (read.Error != null)
                {
                    this.note.TextContent = "Could not read that Markdown: " + read.Reason;
                    return;
                }
            }

            this.Close();
            this.authority = new Authority(reader.Doc, 0, specs);
            this.authority.Acked += this.acked;
            this.session = new Session("P", "you", this.authority.Doc.Clone(), this.authority.Version, specs);
            this.session.Html = new Editor.Core.Formats.Html(Editor.Control.Dom.DomMarkup.Parse, specs) { Presentation = Editor.Control.View.EquationMath.Presentation };
            this.session.Outgoing += this.outgoing;
            this.session.Changed += this.changed;
            this.editor = EditorControl.Mount(this.surface, this.session, this.renderers);
            this.editor.Notes(status => this.note.TextContent = status);
            this.toolbar = EditorToolbar.Mount(this.tools, this.editor, true);
            this.note.TextContent = "";
            this.ShowMarkdown();
            this.editor.Focus();
            Log.Info("Editor playground open", new[] { "chars", text.Length.ToString() });
        }

        private void Close()
        {
            if (this.session == null) return;
            this.toolbar.Unmount();
            this.editor.Unmount();
            this.session.Outgoing -= this.outgoing;
            this.session.Changed -= this.changed;
            this.authority.Acked -= this.acked;
            this.surface.InnerHTML = "";
        }

        // Once per burst of changes, after them. A Read fires Changed itself, and that one is not a change.
        private void ShowMarkdownSoon()
        {
            if (this.showing || this.reading) return;
            this.showing = true;
            System.Web.Globals.SetTimeout(() =>
            {
                this.showing = false;
                this.ShowMarkdown();
            }, 0);
        }

        // The box keeps what the user is typing in it: it follows the editor only while it has no focus.
        private void ShowMarkdown()
        {
            this.reading = true;
            ReadResult read;
            try
            {
                read = this.session.Read(Markdown.Format);
            }
            finally
            {
                this.reading = false;
            }

            // The file's text: the pictures' data after it, as a save writes them.
            var resources = Markdown.Write(this.session.Doc.Open(Doc.Body), this.session.Specs, this.session.Doc).Resources;
            if (Window.Instance.Document.ActiveElement != this.markdown) ((TextAreaElement)this.markdown).Value = Markdown.WithResources(read.Text, resources);
            this.losses.TextContent = read.Losses.Count == 0 ? "" : "Markdown leaves out: " + LlmConsole.Joined(read.Losses, ", ");
        }
    }
}
