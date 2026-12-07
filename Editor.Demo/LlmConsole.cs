namespace Editor.Demo
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Core.Formats;
    using Editor.Core.Sync;
    using Sunlight.Framework;

    /// <summary>
    /// The LLM seat's console: by hand, what an LLM does through tool calls. The seat holds, so
    /// what others type waits until Read, which shows the seat's view as Markdown or HTML, one
    /// numbered block per paragraph, or the whole document as JSON, one numbered line per line;
    /// the numbers are not part of the text. Edit finds a quote in Markdown or HTML text
    /// and replaces it; Undo takes back the newest Edit. The page log may show text; the server
    /// log gets shapes only, never the text.
    /// </summary>
    internal sealed class LlmConsole
    {
        public const string Seat = "L";

        // The lines the HTML writer writes around blocks: shown in the read box with no number.
        private const string Wrappers = " <ul> </ul> <ol> </ol> <blockquote> </blockquote> ";

        private static readonly NamedLogger Log = Logger.ForCategory("Editor");

        private readonly OpsLog page;

        // The format Read and Edit use: a select of markdown, html and json (Read only).
        private readonly Element format;
        private readonly Element readBox;
        private readonly Element version;
        private readonly Element inFlight;
        private readonly Element waiting;
        private readonly Element queue;
        private readonly Element held;
        private readonly Element readChanged;
        private readonly Element readLosses;
        private readonly Element undoDepth;

        // The textareas of the pairs. Lists of Element: a list of the DOM type TextAreaElement
        // names it at run time, where no such constructor exists.
        private readonly List<Element> finds = new List<Element>();
        private readonly List<Element> replaces = new List<Element>();
        private readonly Element editResult;
        private readonly Element editError;
        private readonly Element editPair;
        private readonly Element editNearest;
        private readonly Element editBlocks;
        private readonly Element editChanged;
        private readonly Element editUnseen;
        private readonly Element editMadeOn;
        private readonly Element dump;

        // The seat's version at its last Read, or when it joined: what its view is as of.
        private int readAt;

        /// <param name="read">Called when Read is clicked.</param>
        /// <param name="edit">Called when Edit is clicked.</param>
        /// <param name="undo">Called when Undo is clicked.</param>
        public LlmConsole(Element parent, OpsLog page, Action read, Action edit, Action undo)
        {
            this.page = page;
            var panel = Html.Add(parent, "section", "seat-" + Seat, null);
            var tools = Html.Add(panel, "header", "tools-" + Seat, null);
            Html.Add(tools, "strong", null, "Seat " + Seat + " (LLM)");

            // Page lifetime: the buttons live as long as the page, so these are never removed.
            Html.Add(tools, "button", "read-" + Seat, "Read").Bind("click", (button, evt) => read());
            Html.Add(tools, "button", "undo-" + Seat, "Undo").Bind("click", (button, evt) => undo());
            this.format = Html.Add(tools, "select", "format-" + Seat, null);
            Html.Add(this.format, "option", null, Markdown.Format).SetAttribute("value", Markdown.Format);
            Html.Add(this.format, "option", null, Markdown.File).SetAttribute("value", Markdown.File);
            Html.Add(this.format, "option", null, Editor.Core.Formats.Html.Format).SetAttribute("value", Editor.Core.Formats.Html.Format);
            Html.Add(this.format, "option", null, DocJson.Format).SetAttribute("value", DocJson.Format);

            // Two find and replace pairs, one per line; the text is in the format Read shows.
            var form = Html.Add(panel, "header", "edit-form-" + Seat, null);
            this.Pair(form, 1);
            Html.Add(form, "button", "edit-" + Seat, "Edit").Bind("click", (button, evt) => edit());
            this.editResult = Html.Add(form, "span", "edit-result-" + Seat, "");
            this.Pair(form, 2);

            this.readBox = Html.Add(panel, "ol", "read-box-" + Seat, null);

            var head = Html.Add(panel, "header", "readout-" + Seat, null);
            Html.Add(head, "span", null, "version");
            this.version = Html.Add(head, "span", "version-" + Seat, "");
            Html.Add(head, "span", null, "in flight");
            this.inFlight = Html.Add(head, "span", "inflight-" + Seat, "");
            Html.Add(head, "span", null, "waiting ops");
            this.waiting = Html.Add(head, "span", "buffer-" + Seat, "");
            Html.Add(head, "span", null, "on the wire");
            this.queue = Html.Add(head, "span", "queue-" + Seat, "");
            Html.Add(head, "span", null, "held ops");
            this.held = Html.Add(head, "span", "held-" + Seat, "");
            Html.Add(head, "span", null, "changed at last Read");
            this.readChanged = Html.Add(head, "span", "read-changed-" + Seat, "");
            Html.Add(head, "span", null, "not shown at last Read");
            this.readLosses = Html.Add(head, "span", "read-losses-" + Seat, "");
            Html.Add(head, "span", null, "undo steps");
            this.undoDepth = Html.Add(head, "span", "undo-depth-" + Seat, "");

            var edits = Html.Add(panel, "header", "readout-edit-" + Seat, null);
            Html.Add(edits, "span", null, "Edit error");
            this.editError = Html.Add(edits, "span", "edit-error-" + Seat, "");
            Html.Add(edits, "span", null, "refused pair");
            this.editPair = Html.Add(edits, "span", "edit-pair-" + Seat, "");
            Html.Add(edits, "span", null, "nearest text");
            this.editNearest = Html.Add(edits, "span", "edit-nearest-" + Seat, "");
            Html.Add(edits, "span", null, "blocks of the error");
            this.editBlocks = Html.Add(edits, "span", "edit-blocks-" + Seat, "");
            Html.Add(edits, "span", null, "changed by Edit");
            this.editChanged = Html.Add(edits, "span", "edit-changed-" + Seat, "");
            Html.Add(edits, "span", null, "unseen (next Read)");
            this.editUnseen = Html.Add(edits, "span", "edit-unseen-" + Seat, "");
            Html.Add(edits, "span", null, "made on");
            this.editMadeOn = Html.Add(edits, "span", "edit-made-on-" + Seat, "");

            this.dump = Html.Add(panel, "pre", "dump-" + Seat, "");
        }

        /// <summary>A new document: what the last Read and Edit showed is gone, and the seat's view is as of the version it joined at.</summary>
        public void Clear(Session session)
        {
            this.readAt = session.Version;
            this.readBox.ClearChildren();
            this.readChanged.TextContent = "";
            this.readLosses.TextContent = "";
            this.editResult.RemoveAttribute("data-state");
            this.editResult.TextContent = "";
            this.ShowEdit("", "", "", "", "", "", "");
        }

        /// <summary>Reads the seat's view and shows it, one block per item of the box.</summary>
        public void Read(Session session)
        {
            var format = this.Format();
            var result = session.Read(format);
            this.readAt = session.Version;

            // Markdown blocks are where the reader starts them, so a SMILES fence or a pipe table is
            // one block of several lines. In HTML a block is one line, and a list or quote line
            // around blocks is no block.
            var lines = result.Text.Split('\n');
            var starts = format == Markdown.Format ? Markdown.Read(result.Text).BlockAt : format == Markdown.File ? Markdown.ReadFile(result.Text).BlockAt : null;
            var blocks = 0;
            this.readBox.ClearChildren();
            for (var i = 0; i < (starts == null ? lines.Length : starts.Count); i++)
            {
                var end = starts == null || i + 1 == starts.Count ? result.Text.Length : starts[i + 1] - 2;
                var block = starts == null ? lines[i] : result.Text.Substring(starts[i], end - starts[i]);
                var wrapper = starts == null && Wrappers.IndexOf(" " + block + " ") >= 0;
                Html.Add(this.readBox, "li", wrapper ? "read-wrap" : "read-block", block);
                if (!wrapper) blocks++;
            }

            var changed = Numbers(result.Changed);
            var losses = Joined(result.Losses, "; ");
            this.readChanged.TextContent = changed;
            this.readLosses.TextContent = losses;
            Log.Info("Editor read", new[] { "seat", session.Seat, "format", format, "version", session.Version.ToString(), "blocks", blocks.ToString(), "changed", changed, "losses", result.Losses.Count.ToString() });
            this.page.Add(session.Seat, "read", "v" + session.Version.ToString() + ", " + blocks.ToString() + " block(s), changed " + (changed.Length == 0 ? "none" : changed) + (losses.Length == 0 ? "" : ", not shown: " + losses));
        }

        /// <summary>
        /// Edits the seat's view with the pairs in the form, in order. A pair with both boxes
        /// empty is left out; a refused pair is named by its line in the form.
        /// </summary>
        public void Edit(Session session)
        {
            var pairs = new List<FindReplace>();
            var lines = new List<int>();
            for (var p = 0; p < this.finds.Count; p++)
            {
                var find = ((TextAreaElement)this.finds[p]).Value;
                var replace = ((TextAreaElement)this.replaces[p]).Value;
                if (find.Length == 0 && replace.Length == 0) continue;
                pairs.Add(new FindReplace(find, replace));
                lines.Add(p + 1);
            }

            var now = session.Version;
            var holding = session.Held;
            var format = this.Format();
            if (format == DocJson.Format)
            {
                Html.Verdict(this.editResult, false, "Edit takes " + Markdown.Format + " or " + Editor.Core.Formats.Html.Format + ", not " + DocJson.Format);
                return;
            }

            var result = session.Edit(format, pairs);
            var ok = result.Error == null;
            var pair = ok ? "" : lines[result.Pair - 1].ToString();
            var blocks = Each(result.Blocks);
            var changed = Numbers(result.Changed);
            var unseen = Unseen(result, format);
            var madeOn = ok && changed.Length > 0 ? "made on v" + this.readAt.ToString() + ", current at v" + now.ToString() + " over " + holding.ToString() + " held ops" : "";
            this.ShowEdit(ok ? "" : result.Error, pair, result.Nearest, blocks, changed, unseen, madeOn);

            var said = (ok ? (changed.Length == 0 ? "no change" : "changed " + changed) : result.Error + ", pair " + pair + (blocks.Length == 0 ? "" : ", blocks " + blocks))
                + (result.Reason.Length == 0 ? "" : ": " + result.Reason)
                + (unseen.Length == 0 ? "" : ", unseen " + unseen) + (madeOn.Length == 0 ? "" : ", " + madeOn);
            Html.Verdict(this.editResult, ok, said);
            Log.Info("Editor edit", new[] { "seat", session.Seat, "format", format, "version", now.ToString(), "readAt", this.readAt.ToString(), "held", holding.ToString(), "pairs", pairs.Count.ToString(), "error", ok ? "none" : result.Error, "pair", pair, "nearestChars", result.Nearest.Length.ToString(), "blocks", blocks, "changed", changed, "unseen", Numbers(result.Unseen), "unseenLooks", result.UnseenLooks.Count.ToString(), "lost", result.Lost.Count.ToString() });
            this.page.Add(session.Seat, ok ? "edit" : "refused", said + (result.Nearest.Length == 0 ? "" : ", nearest \"" + result.Nearest + "\""));
        }

        /// <summary>
        /// Takes back the seat's newest Edit not taken back yet, as Edit with undo does. A step
        /// that gives way to all of what others set since changes nothing.
        /// </summary>
        public void Undo(Session session)
        {
            var now = session.Version;
            var holding = session.Held;
            var steps = session.UndoDepth;
            var result = session.UndoEdit();
            var changed = Numbers(result.Changed);
            var unseen = Numbers(result.Unseen);
            this.ShowEdit("", "", "", "", changed, unseen, "");

            var said = "undo: " + (steps == 0 ? "nothing to undo" : changed.Length == 0 ? "no change" : "changed " + changed) + (unseen.Length == 0 ? "" : ", unseen " + unseen);
            Html.Verdict(this.editResult, true, said);
            Log.Info("Editor undo", new[] { "seat", session.Seat, "version", now.ToString(), "held", holding.ToString(), "steps", steps.ToString(), "changed", changed, "unseen", unseen });
            this.page.Add(session.Seat, "undo", said);
        }

        /// <summary>Shows the seat's state and returns its dump.</summary>
        public string Show(Session session, Wire.Link link)
        {
            var text = DocDump.Write(session.Doc);
            this.version.TextContent = session.Version.ToString();
            this.inFlight.TextContent = session.InFlight == null ? "none" : session.InFlight;
            this.waiting.TextContent = session.Waiting.ToString();
            this.queue.TextContent = "up " + link.Up.Count.ToString() + ", down " + link.Down.Count.ToString();
            this.held.TextContent = session.Held.ToString();
            this.undoDepth.TextContent = session.UndoDepth.ToString();
            this.dump.TextContent = text;
            return text;
        }

        // The format picked in the select.
        private string Format()
        {
            var select = (SelectElement)this.format;
            return select.Options[select.SelectedIndex].Value;
        }

        // The readouts of the last Edit or Undo.
        private void ShowEdit(string error, string pair, string nearest, string blocks, string changed, string unseen, string madeOn)
        {
            this.editError.TextContent = error;
            this.editPair.TextContent = pair;
            this.editNearest.TextContent = nearest;
            this.editBlocks.TextContent = blocks;
            this.editChanged.TextContent = changed;
            this.editUnseen.TextContent = unseen;
            this.editMadeOn.TextContent = madeOn;
        }

        // The find and replace boxes of pair n, the nth line of the form.
        private void Pair(Element form, int n)
        {
            var find = Html.Add(form, "textarea", "find-" + n.ToString() + "-" + Seat, null);
            find.SetAttribute("placeholder", n == 1 ? "find (empty: the whole text)" : "then find, in the text pair 1 left");
            var replace = Html.Add(form, "textarea", "replace-" + n.ToString() + "-" + Seat, null);
            replace.SetAttribute("placeholder", "replace with");
            this.finds.Add(find);
            this.replaces.Add(replace);
        }

        // The unseen blocks of an Edit, then the looks of the held ops the format does not show:
        // "1 (color: not shown in markdown; Read in html)". Empty for none.
        private static string Unseen(EditResult result, string format)
        {
            var unseen = Numbers(result.Unseen);
            if (result.UnseenLooks.Count == 0) return unseen;

            return unseen + (unseen.Length == 0 ? "" : " ") + "(" + Joined(result.UnseenLooks, ", ") + ": not shown in " + format
                + (format == Markdown.Format ? "; Read in " + Editor.Core.Formats.Html.Format : "") + ")";
        }

        // The lines one after another, with the separator between them. Empty for none.
        internal static string Joined(List<string> lines, string separator)
        {
            var text = "";
            for (var i = 0; i < lines.Count; i++) text += (i == 0 ? "" : separator) + lines[i];
            return text;
        }

        // Block numbers in order, a run of them as "1-3": "1-3, 5". Empty for none.
        private static string Numbers(List<int> blocks)
        {
            var text = "";
            for (var i = 0; i < blocks.Count; i++)
            {
                var last = i;
                while (last + 1 < blocks.Count && blocks[last + 1] == blocks[last] + 1) last++;
                text += (text.Length == 0 ? "" : ", ") + blocks[i].ToString() + (last > i ? "-" + blocks[last].ToString() : "");
                i = last;
            }

            return text;
        }

        // Block numbers one by one, a repeat too: "1, 1" is two matches in block 1.
        private static string Each(List<int> blocks)
        {
            var text = "";
            for (var i = 0; i < blocks.Count; i++) text += (i == 0 ? "" : ", ") + blocks[i].ToString();
            return text;
        }
    }
}
