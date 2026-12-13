namespace Editor.Demo
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Web.Html;
    using Editor.Control;
    using Editor.Control.Dom;
    using Editor.Control.View;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Sunlight.Framework;

    /// <summary>
    /// The demo page. Seats A and B each edit their own copy of one document; an authority in the
    /// page puts their batches in one order. A wire between them can be slowed, and each seat can
    /// leave it. Every control and readout has a data-test name.
    /// </summary>
    internal sealed class DemoPage
    {
        public const string Sample = "Hello big world";

        private static readonly string[] Seats = { "A", "B" };

        private static readonly NamedLogger Log = Logger.ForCategory("Editor");

        private readonly SeatPanel[] panels = new SeatPanel[Seats.Length];
        private readonly Session[] sessions = new Session[Seats.Length];
        private readonly EditorControl[] editors = new EditorControl[Seats.Length];
        private readonly Wire.Link[] links = new Wire.Link[Seats.Length];
        private readonly Action<string>[] pasted = new Action<string>[Seats.Length];
        private readonly Element agree;
        private readonly Element delayShown;
        private readonly Element authorityVersion;
        private readonly Element authorityDump;
        private readonly Element loadError;
        private readonly Element saveDiff;
        private readonly OpsLog log;
        private readonly LlmConsole console;
        private readonly Action<ElementEvent> selectionChange;
        private readonly Action<Touched> changed;

        // The page's island renderers, shared by both seats, which the debug switch makes throw.
        private readonly IslandDrawings drawings = new IslandDrawings();
        private readonly IslandRenderers renderers = new IslandRenderers();

        private Authority authority;
        private Wire wire;
        private Session llm;
        private Wire.Link llmLink;
        private int delay;

        // The text of the Markdown file open in the room, as last loaded: what a save keeps the layout of. Null for none.
        private string fileText;

        // A refresh is asked for and waits for the browser to be idle (RefreshSoon).
        private bool refreshing;

        // When the page last saw a paste begin, in ms since 1970: the paste log line's time.
        private double pasteStart;

        public DemoPage(Element root)
        {
            var bar = Html.Add(root, "header", null, null);
            Html.Add(bar, "strong", null, "Editor demo");
            Html.Add(bar, "span", "build-id", "build " + BuildStamp.Id);

            // Page lifetime: the buttons live as long as the page, so these are never removed.
            Html.Add(bar, "button", "reset-sample", "Reset: sample text").Bind("click", (button, evt) => this.Open(Sample));
            Html.Add(bar, "button", "reset-empty", "Reset: empty").Bind("click", (button, evt) => this.Open(""));
            Html.Add(bar, "button", "reset-paras", "Reset: four paragraphs").Bind("click", (button, evt) => this.Open("One\nTwo\nThree\nFour"));
            Html.Add(bar, "span", null, "wire delay");
            Html.Add(bar, "button", "delay-0", "0").Bind("click", (button, evt) => this.SetDelay(0));
            Html.Add(bar, "button", "delay-2000", "2000").Bind("click", (button, evt) => this.SetDelay(2000));
            Html.Add(bar, "button", "delay-3000", "3000").Bind("click", (button, evt) => this.SetDelay(3000));
            Html.Add(bar, "button", "delay-5000", "5000").Bind("click", (button, evt) => this.SetDelay(5000));

            // A renderer that throws breaks no redraw. Its islands show their source as text.
            this.drawings.AddTo(this.renderers);
            var throws = Html.Add(bar, "button", "debug-renderer-throws", "Renderer throws: off");
            throws.Bind("click", (button, evt) =>
            {
                this.drawings.Throws = !this.drawings.Throws;
                throws.TextContent = this.drawings.Throws ? "Renderer throws: on" : "Renderer throws: off";
                this.Repaint();
            });

            // The SMILES module loads after this script. Once it has, every island is drawn again.
            Window.Instance.Bind("awb-smiles-ready", (window, evt) => this.Repaint());

            // A dump to load, as a dump-X readout shows one: the room restarts from it. A text that
            // is not one leaves the room as it is, and load-error says why.
            var load = Html.Add(root, "header", "load-row", null);
            var json = Html.Add(load, "textarea", "load-json", null);
            json.SetAttribute("placeholder", "JSON, as dump-A shows it");
            Html.Add(load, "button", "load-json-button", "Load JSON").Bind("click", (button, evt) => this.Load(((TextAreaElement)json).Value));
            this.loadError = Html.Add(load, "span", "load-error", "");

            // A Markdown file to open, as the file editor opens one (rule Y): the room restarts
            // from it. Save preview shows the lines a save would change in it, and no others.
            var file = Html.Add(root, "header", "file-row", null);
            var markdown = Html.Add(file, "textarea", "load-md", null);
            markdown.SetAttribute("placeholder", "Markdown, as a file holds it");
            Html.Add(file, "button", "load-md-button", "Open Markdown file").Bind("click", (button, evt) => this.OpenFile(((TextAreaElement)markdown).Value));
            Html.Add(file, "button", "save-preview", "Save preview").Bind("click", (button, evt) => this.PreviewSave());
            this.saveDiff = Html.Add(root, "pre", "save-diff", "");

            // Readouts change size, so they get a row of their own and the buttons keep their place.
            var state = Html.Add(root, "header", "readout-page", null);
            Html.Add(state, "span", null, "wire now");
            this.delayShown = Html.Add(state, "span", "delay", "");
            this.agree = Html.Add(state, "span", "agree-badge", "");

            var seats = Html.Add(root, "main", null, null);
            for (var i = 0; i < Seats.Length; i++) this.panels[i] = this.Panel(seats, i);
            for (var i = 0; i < Seats.Length; i++) this.pasted[i] = this.Pasted(i);

            // Page lifetime. A paste's time runs from here: the capture phase, ahead of the editor's own listener.
            seats.Bind("paste", (element, evt) => this.pasteStart = DateTime.Now.GetTime(), true);

            // A popover's prop box runs its Prop on change, and a table tool its command on click,
            // before this: a refused one changes no document, so the seats' status is shown here.
            Action<Element, ElementEvent> status = (element, evt) =>
            {
                for (var i = 0; this.wire != null && i < Seats.Length; i++) this.panels[i].ShowStatus(this.sessions[i]);
            };
            seats.Bind("change", status);
            seats.Bind("click", status);

            var panel = Html.Add(seats, "section", "authority", null);
            var head = Html.Add(panel, "header", null, null);
            Html.Add(head, "strong", null, "Authority");
            Html.Add(head, "span", null, "version");
            this.authorityVersion = Html.Add(head, "span", "version-auth", "");
            this.authorityDump = Html.Add(panel, "pre", "dump-auth", "");

            var ops = Html.Add(root, "section", null, null);
            Html.Add(ops, "strong", null, "Ops log");
            this.log = new OpsLog(ops);

            // The LLM seat: a full-width row under the two editors and the authority.
            this.console = new LlmConsole(seats, this.log, () => this.console.Read(this.llm), () => this.console.Edit(this.llm), () => this.console.Undo(this.llm));
            this.selectionChange = evt => this.ShowCarets();

            // An edit that waits behind a batch in flight sends nothing, so the wire does not report it.
            this.changed = touched => this.RefreshSoon();
        }

        /// <summary>
        /// A new document for both seats, holding <paramref name="text"/>. The old one is dropped,
        /// and with it any edit a seat had not got through: the page keeps no local copy.
        /// </summary>
        public void Open(string text)
        {
            this.Open(new Doc(), text);
        }

        // Restarts the room from a dump, or shows why the text is not one and changes nothing.
        // The log gets counts, never the text.
        private void Load(string text)
        {
            Doc doc;
            try
            {
                doc = DocJson.Read(text);
            }
            catch (Exception error)
            {
                Html.Verdict(this.loadError, false, error.Message);
                Log.Info("Editor load", new[] { "ok", "false", "chars", text.Length.ToString() });
                return;
            }

            this.Open(doc, "");
            Log.Info("Editor load", new[] { "ok", "true", "chars", text.Length.ToString(), "flows", doc.Flows.Count.ToString() });
        }

        // Restarts the room from a Markdown file, read as the file editor reads one, or shows why
        // it cannot and changes nothing. The log gets counts, never the text.
        private void OpenFile(string text)
        {
            var specs = SpecTable.Standard();
            var disk = new Session("F", "file", new Doc(), 0, specs);
            var read = disk.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", text) });
            Log.Info("Editor open file", new[] { "ok", (read.Error == null).ToString(), "chars", text.Length.ToString() });
            if (read.Error != null)
            {
                Html.Verdict(this.loadError, false, read.Error + ": " + read.Reason);
                return;
            }

            this.Open(disk.Doc, "");
            this.fileText = text;
            this.saveDiff.TextContent = "";
        }

        // The lines a save of the room's document would change in the open file: "-" for the
        // file's, "+" for the save's, between the lines both keep.
        private void PreviewSave()
        {
            if (this.fileText == null)
            {
                this.saveDiff.TextContent = "No Markdown file open.";
                return;
            }

            // Save answers null for a file over the size limit too, and keeps no layout for a result over it.
            var text = Layout.Save(this.fileText, this.authority.Doc, this.sessions[0].Specs);
            if (text == null || Layout.Over(text))
            {
                this.saveDiff.TextContent = Layout.Over(this.fileText) || text != null
                    ? "Save refused: the " + (text == null ? "file is" : "saved file would be") + " over the size limit (" + Layout.MaxChars.ToString() + " characters or " + Layout.MaxLines.ToString() + " lines). Nothing would be written."
                    : "Save refused: the file's own layout cannot hold this edit without changing a block nobody edited. Nothing would be written.";
                return;
            }

            var saved = text.Split('\n');
            var was = this.fileText.Split('\n');
            var head = 0;
            while (head < was.Length && head < saved.Length && was[head] == saved[head]) head++;
            var tail = 0;
            while (tail < was.Length - head && tail < saved.Length - head && was[was.Length - 1 - tail] == saved[saved.Length - 1 - tail]) tail++;
            var diff = head == was.Length && head == saved.Length ? "Save writes the file back byte for byte." : "@@ line " + (head + 1) + " @@";
            for (var i = head; i < was.Length - tail; i++) diff += "\n- " + was[i];
            for (var i = head; i < saved.Length - tail; i++) diff += "\n+ " + saved[i];
            this.saveDiff.TextContent = diff;
        }

        // A room on doc, with text typed into it as version 1 when there is some.
        private void Open(Doc doc, string text)
        {
            this.fileText = null;
            var unsent = this.Unsent();
            this.Close();
            this.log.Clear();
            for (var i = 0; i < unsent.Count; i++)
            {
                this.log.Add(unsent[i], "lost", "the reset dropped this seat's unsent edits; the page keeps no local copy");
            }

            var specs = SpecTable.Standard();
            this.loadError.RemoveAttribute("data-state");
            this.loadError.TextContent = "";
            this.authority = new Authority(doc, 0, specs);
            if (text.Length > 0) this.authority.Submit(Seed(text));

            this.wire = new Wire(this.authority, this.log, this.RefreshSoon);
            this.wire.Delay = this.delay;
            for (var i = 0; i < Seats.Length; i++)
            {
                this.sessions[i] = new Session(Seats[i], "user-" + Seats[i], this.authority.Doc.Clone(), this.authority.Version, specs);
                this.sessions[i].Html = new Editor.Core.Formats.Html(Editor.Control.Dom.DomMarkup.Parse, specs) { Presentation = Editor.Control.View.EquationMath.Presentation };
                this.links[i] = this.wire.Join(this.sessions[i]);
                this.editors[i] = EditorControl.Mount(this.panels[i].Surface, this.sessions[i], this.renderers);
                this.editors[i].Watch(this.panels[i].ShowPatch);
                this.editors[i].Notes(this.panels[i].ShowNote);
                this.sessions[i].Changed += this.changed;
                this.sessions[i].Pasted += this.pasted[i];
            }

            // An LLM seat always holds: what others type waits for its next Read.
            this.llm = new Session(LlmConsole.Seat, "llm", this.authority.Doc.Clone(), this.authority.Version, specs);
            this.llm.Hold = true;
            this.llm.Html = new Editor.Core.Formats.Html(Editor.Control.Dom.DomMarkup.Parse, specs);
            this.llmLink = this.wire.Join(this.llm);
            this.llm.Changed += this.changed;
            this.console.Clear(this.llm);

            // Added after the editors' own listeners, so the carets shown are the ones they just read.
            Window.Instance.Document.AddEventListener("selectionchange", this.selectionChange);
            this.Refresh();
        }

        /// <summary>Unmounts the editors and stops the wire: a new room, or a test that is done with the page.</summary>
        public void Close()
        {
            if (this.wire == null) return;

            Window.Instance.Document.RemoveEventListener("selectionchange", this.selectionChange);
            for (var i = 0; i < Seats.Length; i++)
            {
                this.sessions[i].Changed -= this.changed;
                this.sessions[i].Pasted -= this.pasted[i];
                this.editors[i].Unmount();
            }

            this.llm.Changed -= this.changed;
            this.wire.Close();
        }

        // The seats with a batch in flight or edits waiting behind it.
        private List<string> Unsent()
        {
            var unsent = new List<string>();
            for (var i = 0; this.wire != null && i < Seats.Length; i++)
            {
                if (this.sessions[i].InFlight != null || this.sessions[i].Waiting > 0) unsent.Add(Seats[i]);
            }

            if (this.wire != null && (this.llm.InFlight != null || this.llm.Waiting > 0)) unsent.Add(LlmConsole.Seat);
            return unsent;
        }

        // A method of its own, so each panel's buttons close over their own seat. A command, undo or
        // redo that changes nothing changes no document either, so the seat's status is shown here.
        private SeatPanel Panel(Element parent, int seat)
        {
            return new SeatPanel(
                parent,
                Seats[seat],
                command =>
                {
                    this.editors[seat].Run(command);
                    this.panels[seat].ShowStatus(this.sessions[seat]);
                },
                () =>
                {
                    this.editors[seat].Undo();
                    this.panels[seat].ShowStatus(this.sessions[seat]);
                },
                () =>
                {
                    this.editors[seat].Redo();
                    this.panels[seat].ShowStatus(this.sessions[seat]);
                },
                () => this.wire.SetOffline(this.links[seat], !this.links[seat].Offline),
                command =>
                {
                    this.editors[seat].Insert(command);
                    this.panels[seat].ShowStatus(this.sessions[seat]);
                });
        }

        private void Repaint()
        {
            for (var i = 0; this.wire != null && i < Seats.Length; i++) this.editors[i].Repaint();
        }

        // A method of its own, so each seat's handler closes over its own seat. Shows what a paste
        // did not keep, also when it changed nothing, and logs it: counts and time, never text.
        private Action<string> Pasted(int seat)
        {
            return kind =>
            {
                var session = this.sessions[seat];
                var notKept = session.Status.Length == 0 ? 0 : session.Status.Split(';').Length;
                Log.Info("Editor paste", new[] { "seat", session.Seat, "kind", kind, "version", session.Version.ToString(), "waiting", session.Waiting.ToString(), "notKept", notKept.ToString(), "ms", (DateTime.Now.GetTime() - this.pasteStart).ToString() });
                this.panels[seat].ShowStatus(session);
            };
        }

        private void SetDelay(int milliseconds)
        {
            this.delay = milliseconds;
            this.wire.Delay = milliseconds;
            this.log.Add("wire", "delay", milliseconds + " ms each way, for messages sent from now on");
            this.Refresh();
        }

        // The sample text as the authority's version 1, as if a seat had typed it before anyone
        // joined. A "\n" starts a paragraph.
        private static Batch Seed(string text)
        {
            var caret = Sel.Caret(Doc.Body, 1);
            var items = Item.Chars(text, Props.Empty);
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i].Text == "\n") items[i] = Item.OfBreak(Props.Empty);
            }

            var ops = new Op[] { new InsertOp(Doc.Body, 1, items) };
            return new Batch("seed#1", "seed", "seed", 0, ops, caret, caret, "seed");
        }

        // One key changes a seat, the authority and the other seats, each of which asked for a
        // refresh, and each refresh writes four dumps. They come once, when the browser is idle,
        // so the key's own frame paints the editors first; within 100 ms at the latest.
        private void RefreshSoon()
        {
            if (this.refreshing) return;

            this.refreshing = true;
            WhenIdle(() =>
            {
                this.refreshing = false;
                this.Refresh();
            });
        }

        private static void WhenIdle(Action action)
        {
            DomLibraries.RequestIdleCallback(action, new DomIdleOptions { Timeout = 100 });
        }

        private void Refresh()
        {
            var truth = DocDump.Write(this.authority.Doc);
            this.authorityVersion.TextContent = this.authority.Version.ToString();
            this.authorityDump.TextContent = truth;
            this.delayShown.TextContent = this.delay + " ms each way";

            // Seat L first, so a seat with an editor that differs is the one named. While L holds
            // ops it lacks them on purpose, so it is left out and the badge says so.
            var verdict = "agree";
            var llmDump = this.console.Show(this.llm, this.llmLink);
            if (this.llm.Held == 0 && llmDump != truth) verdict = "DIFF seat " + LlmConsole.Seat + " line " + FirstDiff(llmDump, truth);
            for (var i = Seats.Length - 1; i >= 0; i--)
            {
                var dump = this.panels[i].Show(this.sessions[i], this.links[i]);
                if (dump != truth) verdict = "DIFF seat " + Seats[i] + " line " + FirstDiff(dump, truth);
            }

            var holds = this.llm.Held == 0 ? "" : " (" + LlmConsole.Seat + " holds " + this.llm.Held + " ops)";
            Html.Verdict(this.agree, verdict == "agree", verdict + holds);
        }

        private void ShowCarets()
        {
            for (var i = 0; i < Seats.Length; i++) this.panels[i].ShowCaret(this.sessions[i]);
        }

        // The first line, counted from 1, where two dumps differ.
        private static int FirstDiff(string one, string other)
        {
            var a = one.Split('\n');
            var b = other.Split('\n');
            var line = 0;
            while (line < a.Length && line < b.Length && a[line] == b[line]) line++;
            return line + 1;
        }
    }
}
