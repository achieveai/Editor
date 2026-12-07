namespace Editor.Core.Sync
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;

    /// <summary>
    /// One seat: its copy of the document, the last version it has, its one batch in flight and
    /// the edits made since. It has no transport and no DOM. A host carries
    /// <see cref="Outgoing"/> to the authority and calls <see cref="Receive"/> and
    /// <see cref="Ack"/> with what comes back, in version order.
    /// </summary>
    public sealed class Session
    {
        public readonly string Seat;
        public readonly string User;
        public readonly Doc Doc;
        public readonly SpecTable Specs;

        // Two counters, so the delete keys of a seat's own edits count 1, 2, 3 in the ops log.
        private readonly Ids ids;
        private readonly Ids steps;
        private readonly UndoChain chain = new UndoChain();
        private int batches;

        // The id of the undo step being made, and whether it is typing that the next typed
        // text goes on with.
        private string step;
        private bool typing;

        // The ops of the batch in flight and of the edits waiting behind it. Both are kept
        // current: every batch that arrives crosses them.
        private List<Op> sent = new List<Op>();
        private List<Op> waiting = new List<Op>();
        private Sel waitingFrom;
        private string waitingOrigin;
        private string acked;

        // Other seats' ops the document does not have yet, kept current over the seat's own.
        // The document with them in is the committed version plus sent plus waiting. heldBatches
        // is the same ops as the undo steps take them (see Receive), a list per batch, with the
        // version each batch was committed as.
        private List<Op> held = new List<Op>();
        private List<List<Op>> heldBatches = new List<List<Op>>();
        private List<int> heldVersions = new List<int>();
        private bool hold;

        // The number of the seat's batch in flight.
        private int inFlightBatch;

        // The batch in flight when its Outgoing threw: Send hands it over again.
        private Batch unsent;

        public Session(string seat, string user, Doc doc, int version, SpecTable specs)
        {
            this.Seat = seat;
            this.User = user;
            this.Doc = doc;
            this.Version = version;
            this.Specs = specs;
            this.ids = new Ids(seat, Highest(doc, seat + "."));
            this.steps = new Ids(seat + ".u", Highest(doc, seat + ".u."));
            this.Selection = Sel.Caret(Model.Doc.Body, 1);
            this.waitingFrom = this.Selection;
            this.Status = "";
        }

        public int Version { get; private set; }

        /// <summary>The seat's selection. Whoever shows the document keeps it current with <see cref="Select"/>.</summary>
        public Sel Selection { get; private set; }

        /// <summary>
        /// Pending marks: the properties the next typed text takes, whatever the text around it
        /// looks like. Null for none. They are not in the document, and they last until the
        /// seat edits or the selection moves.
        /// </summary>
        public Props Marks { get; private set; }

        /// <summary>The id of the batch the authority has not answered yet. Null for none.</summary>
        public string InFlight { get; private set; }

        /// <summary>How many ops wait for that answer before they are sent.</summary>
        public int Waiting { get { return this.waiting.Count; } }

        /// <summary>How many of this seat's edits Undo can take back, and how many Redo can bring back.</summary>
        public int UndoDepth { get { return this.chain.UndoDepth; } }

        public int RedoDepth { get { return this.chain.RedoDepth; } }

        /// <summary>
        /// Whether the seat holds. Other seats' batches still arrive and move its version, but
        /// their ops wait in <see cref="Held"/>: the document stays as the seat last read it,
        /// plus its own edits. <see cref="Read"/> takes them in, and so does switching it off.
        /// </summary>
        public bool Hold
        {
            get
            {
                return this.hold;
            }

            set
            {
                this.hold = value;
                if (!value) this.Absorb();
            }
        }

        /// <summary>How many ops of other seats wait for the next <see cref="Read"/>.</summary>
        public int Held { get { return this.held.Count; } }

        /// <summary>The HTML format a Read or an Edit in html uses. The host sets it, as Core has no HTML parser.</summary>
        public Html Html { get; set; }

        public const string NothingToUndo = "Nothing of yours to undo";
        public const string Replaced = "Others already replaced that edit; nothing changed";

        /// <summary>The note of an action refused because the seat has made every id it can (Ids.Max). Open the document again for a new seat.</summary>
        public const string NoIds = "This seat has no ids left; nothing changed";

        /// <summary>
        /// What the seat's last command, undo, redo or paste has to say, in one line: why it changed
        /// nothing ("Select the text to link"), or what a paste did not keep ("italic not kept; code
        /// not kept"). "" for nothing, and before any. Text the browser types leaves it as it is.
        /// A view may set its own line too, such as the island editor's "That object was deleted".
        /// </summary>
        public string Status { get; set; }

        /// <summary>A paste ended, whether it changed the document or not, with the kind it read: "html" or "text". <see cref="Status"/> is current.</summary>
        public event Action<string> Pasted;

        /// <summary>
        /// A paste over the selection, as one edit: <paramref name="html"/> as <see cref="Html"/>
        /// reads it when there is some, else the lines of <paramref name="plain"/>. Without a
        /// reader the html's formatting is not kept, and <see cref="Status"/> says so.
        /// </summary>
        public void Paste(string html, string plain)
        {
            var read = html != null && html.Length > 0 && this.Html != null ? this.Html.Read(html) : null;
            this.Execute(read != null ? Commands.Paste(read.Items) : Commands.PasteText(plain == null ? "" : plain), Origins.Command);
            if (this.Status.Length == 0) this.Status = read != null ? Formats.Html.NotKept(read) : html != null && html.Length > 0 ? "formatting not kept: no html reader" : "";
            if (this.Pasted != null) this.Pasted(read != null ? "html" : "text");
        }

        /// <summary>
        /// The selection for a copy or a cut, as <see cref="Html"/> writes it: its live text only,
        /// struck text left out (step 5), and its tables with their merges. <see cref="Written.Content"/> less its first line feed is
        /// the plain text, one line per paragraph and per table row, its cells by tab. Null at a caret, and with no <see cref="Html"/>.
        /// </summary>
        public Written Copy()
        {
            var sel = this.Selection;
            if (this.Html == null || sel.From == sel.To) return null;
            return this.Html.Write(Formats.Html.Slice(this.Doc.Open(sel.Path), sel.From, sel.To, this.Specs), this.Specs, this.Doc, true);
        }

        /// <summary>A batch this seat made, to be sent to the authority.</summary>
        public event Action<Batch> Outgoing;

        /// <summary>The document changed, by this seat or another.</summary>
        public event Action<Touched> Changed;

        /// <summary>Before another seat's batch is taken in: a view reads what its browser holds first.</summary>
        public event Action Arriving;

        /// <summary>The selection as its user just put it.</summary>
        public void Select(Sel sel)
        {
            if (!sel.SameAs(this.Selection))
            {
                this.Marks = null;
                this.typing = false;
            }

            this.Selection = sel;
        }

        /// <summary>Ends the typed undo step: the text typed next starts a new one, as in a table cell just opened.</summary>
        public void EndStep()
        {
            this.typing = false;
        }

        /// <summary>
        /// The seat's view of the body as text in <paramref name="format"/>, markdown or html,
        /// once the ops it held are in; or json, the whole document as <see cref="DocDump"/> writes
        /// it. Its changed blocks are the ones those ops touched.
        /// </summary>
        public ReadResult Read(string format)
        {
            var form = format == DocJson.Format ? null : this.FormatOf(format);
            var touched = this.Absorb();
            var body = this.Doc.Open(Model.Doc.Body);
            var changed = Markdown.BlocksUnder(body, this.Specs, touched);
            if (form == null) return new ReadResult(DocDump.Write(this.Doc), changed, new List<string>());
            var written = form.Write(body, this.Specs, this.Doc);
            return new ReadResult(written.Text, changed, written.Losses);
        }

        // The format a Read or an Edit names. An Edit takes no json.
        private ITextFormat FormatOf(string format)
        {
            // A doc with a locked block came from a file, and only the file reader reads its source back.
            var body = this.Doc.Open(Model.Doc.Body);
            for (var i = 0; format == Markdown.Format && i < body.Items.Count; i++) if (body.Items[i].Props.Get(SpecTable.Locked) != null) return Markdown.FileInstance;
            if (format == Markdown.Format) return Markdown.Instance;
            if (format == Markdown.File) return Markdown.FileInstance;
            if (format != Formats.Html.Format) throw new NotSupportedException("Edit takes " + Markdown.Format + " or " + Formats.Html.Format + ", and Read " + DocJson.Format + " too, not " + format + ".");
            if (this.Html == null) throw new NotSupportedException("html needs a markup parser");
            return this.Html;
        }

        /// <summary>
        /// Typed text, read back: the paragraph at <paramref name="start"/> now reads
        /// <paramref name="text"/>, and the caret sits <paramref name="caret"/> characters into it.
        /// The change begins no later than the caret, less what was typed: a letter typed beside
        /// the same letter goes in where the caret is, not past its twin, which may look different.
        /// The text is cleaned first (<see cref="ParaText.Clean"/>), and the caret counts what is left.
        /// </summary>
        public void ReadBack(string path, int start, string text, int caret)
        {
            this.ReadBack(path, start, text, caret, null);
        }

        /// <summary>
        /// As <see cref="ReadBack(string, int, string, int)"/>, with the look the inserted text
        /// takes: a composition's text takes the seat's pending marks, as typed text does.
        /// Null gives it the look of the text it replaces or follows.
        /// </summary>
        public void ReadBack(string path, int start, string text, int caret, Props marks)
        {
            var flow = this.Doc.Open(path);
            var before = ParaText.Text(flow, start, this.Specs);
            var at = ParaText.Clean(text.Substring(0, caret)).Length;
            var now = ParaText.Clean(text);
            var growth = now.Length - before.Length;
            var diff = Reconcile.Diff(before, now, growth > 0 ? at - growth : at);
            var selAfter = Sel.Caret(path, Reconcile.CaretAfter(flow, start, diff, this.Specs, at));
            this.Run(() =>
            {
                var ops = Reconcile.ToOps(flow, start, diff, this.Specs, this.ids);
                var insert = ops.Count > 0 ? ops[0] as InsertOp : null;
                if (insert != null && marks != null) ops[0] = new InsertOp(path, insert.At, Item.Chars(diff.Inserted, marks));
                if (ops.Count > 0) this.ApplyLocal(ops, Origins.Typed, selAfter);
            });
        }

        // Runs an action of the seat: true when it ran. False when the seat ran out of ids on the
        // way (Ids.Max): Next throws before an op applies (commands, plans and Reconcile only
        // plan; ApplyLocal takes its step id before Own), so nothing changed, and the action is
        // refused with Status NoIds. Any other throw goes on to the caller.
        private bool Run(Action action)
        {
            var refused = this.ids.Refused + this.steps.Refused;
            try
            {
                action();
                return true;
            }
            catch (Exception error)
            {
                // The same error object goes on: NScript 1.1.22 has no implicit rethrow (throw;).
                if (this.ids.Refused + this.steps.Refused == refused) throw error;
                this.Status = NoIds;
                return false;
            }
        }

        /// <summary>
        /// Runs a command on the seat's selection. Its ops are one edit, and <see cref="Status"/> is its note.
        /// A seat out of ids (Ids.Max) changes nothing, and its Status is <see cref="NoIds"/>; so does typed text read back.
        /// </summary>
        public void Execute(Command command)
        {
            this.Execute(command, Origins.Command);
        }

        /// <summary>
        /// Runs a command whose edit has this origin. Typed text that a command inserts is
        /// <see cref="Origins.Typed"/>: the text typed next goes on with its undo step.
        /// </summary>
        public void Execute(Command command, string origin)
        {
            this.Run(() =>
            {
                var edit = command(this.Doc, this.Selection, this.Marks, this.Specs, this.ids);
                this.Status = edit.Note ?? "";
                if (edit.Ops.Count > 0) this.ApplyLocal(edit.Ops, origin, edit.After);
                this.Selection = edit.After;
                this.Marks = edit.Marks;
                this.typing = this.typing && edit.Ops.Count > 0;
            });
        }

        /// <summary>
        /// Find and replace on the seat's view, written as <paramref name="format"/>: one undo
        /// step and one batch. A refused quote applies nothing, and so does a seat out of ids
        /// (<see cref="EditResult.NoIds"/>). Changed names the blocks the edit
        /// touched, as the view now numbers them, and Unseen the blocks others changed that the
        /// seat has not read.
        /// </summary>
        public EditResult Edit(string format, List<FindReplace> pairs)
        {
            var form = this.FormatOf(format);
            var body = this.Doc.Open(Model.Doc.Body);
            EditResult plan = null;
            var changed = new List<int>();
            var ran = this.Run(() =>
            {
                plan = TextEdit.Plan(body, this.Specs, this.ids, pairs, form, this.Doc);
                if (plan.Error != null || plan.Ops.Count == 0) return;
                var touched = this.ApplyLocal(plan.Ops, Origins.Edit, Map(this.Selection, plan.Ops));
                changed = Markdown.BlocksUnder(body, this.Specs, touched);
            });

            if (!ran) return new EditResult(EditResult.NoIds, 0, "", new List<int>(), changed, this.Unseen(), this.UnseenLooks(form), new List<string>(), new List<Op>());
            return new EditResult(plan.Error, plan.Pair, plan.Nearest, plan.Blocks, changed, this.Unseen(), this.UnseenLooks(form), plan.Lost, plan.Ops);
        }

        /// <summary>
        /// Edit with undo: takes back the seat's newest edit not taken back yet, as <see cref="Undo"/>
        /// does. Never an error: with nothing left to undo, Changed is empty and nothing is sent.
        /// Changed and Unseen as for <see cref="Edit"/>.
        /// </summary>
        public EditResult UndoEdit()
        {
            var touched = this.Undo();
            var changed = touched == null ? new List<int>() : Markdown.BlocksUnder(this.Doc.Open(Model.Doc.Body), this.Specs, touched);
            return new EditResult(null, 0, "", new List<int>(), changed, this.Unseen(), new List<string>(), new List<string>(), new List<Op>());
        }

        // The blocks the held ops touch once in, on a copy of the document: what the next Read
        // will name as changed, numbered as it will number them.
        private List<int> Unseen()
        {
            var doc = this.Doc.Clone();
            return Markdown.BlocksUnder(doc.Open(Model.Doc.Body), this.Specs, this.ApplyHeld(doc));
        }

        // The looks the held Sets give that the format does not write, by row name, each once.
        private List<string> UnseenLooks(ITextFormat form)
        {
            var names = new List<string>();
            for (var i = 0; i < this.held.Count; i++)
            {
                var set = this.held[i] as SetOp;
                if (set == null || !this.Specs.IsLook(set.Key) || form.Shows(set.Key)) continue;

                var name = this.Specs.Find(set.Key).Name;
                if (!names.Contains(name)) names.Add(name);
            }

            return names;
        }

        // Applies the held ops to doc. Returns what they touched.
        private Touched ApplyHeld(Doc doc)
        {
            var touched = new Touched();
            for (var i = 0; i < this.held.Count; i++)
            {
                this.held[i].Apply(doc, this.Specs, null);
                touched.Add(this.held[i]);
            }

            return touched;
        }

        /// <summary>
        /// A new edit of this seat: one undo step. Typed text goes on with the step of the text
        /// typed just before it. The ops are sent at once as a batch, or wait and join the next
        /// batch while one is in flight. Returns what they touched.
        /// </summary>
        public Touched ApplyLocal(List<Op> ops, string origin, Sel selAfter)
        {
            var joins = this.typing && origin == Origins.Typed;
            if (!joins) this.step = this.steps.Next();
            this.chain.Edit(joins, this.batches + 1);
            return this.Own(ops, origin, selAfter);
        }

        /// <summary>
        /// Takes back this seat's newest edit that is not taken back yet. It is a new edit, made
        /// of Sets. Returns what it touched, or null when there is nothing to undo.
        /// </summary>
        public Touched Undo()
        {
            return this.Replay(false);
        }

        /// <summary>Brings back the edit this seat undid last. Null when there is nothing to redo.</summary>
        public Touched Redo()
        {
            return this.Replay(true);
        }

        /// <summary>
        /// A batch of another seat, committed as <paramref name="version"/>. It comes first in
        /// the final order, so it crosses the batch in flight and then the edits waiting. A seat
        /// that holds keeps its ops for the next <see cref="Read"/>.
        /// </summary>
        public void Receive(Batch batch, int version)
        {
            if (this.Arriving != null) this.Arriving();
            this.Expect(version);

            // The undo steps take the batch as it lands on the seat's unsent ops, but whole: for
            // a step, an op the seat has not sent yet is underneath the batch.
            var unsent = OpLists.Yielding(this.sent);
            unsent.AddRange(OpLists.Yielding(this.waiting));
            this.heldBatches.Add(OpLists.Cross(new List<Op>(batch.Ops), unsent, new List<Op>(), this.Specs));
            this.heldVersions.Add(version);

            var sentNow = new List<Op>();
            var waitingNow = new List<Op>();
            var theirs = OpLists.Cross(new List<Op>(batch.Ops), this.sent, sentNow, this.Specs);
            theirs = OpLists.Cross(theirs, this.waiting, waitingNow, this.Specs);
            this.sent = sentNow;
            this.waiting = waitingNow;
            this.held.AddRange(theirs);

            this.waitingFrom = Map(this.waitingFrom, theirs);
            this.Version = version;
            if (!this.hold) this.Absorb();
        }

        /// <summary>
        /// This seat's batch in flight was committed as <paramref name="version"/>. The ack has
        /// no content: the seat already made the batch current the way the authority did.
        /// </summary>
        public void Ack(string batchId, int version)
        {
            // The answer to a batch that was sent twice comes twice. The seat took the first.
            // One id is enough: a seat sends again only its batch in flight.
            if (batchId == this.acked) return;

            if (this.InFlight != batchId)
            {
                throw new ArgumentException("Ack for batch " + batchId + ", which is not in flight at seat " + this.Seat + ".");
            }

            this.Expect(version);
            this.acked = batchId;
            this.chain.Committed(this.inFlightBatch, version);
            this.InFlight = null;
            this.sent = new List<Op>();
            this.Version = version;
            this.Send();
        }

        // Sends the edits that wait as one batch, unless a batch is still in flight. A batch whose
        // Outgoing threw goes out again first, same id: the authority takes an id once.
        private void Send()
        {
            var again = this.unsent;
            this.unsent = null;
            if (again != null && again.Id == this.InFlight)
            {
                this.Hand(again);
                return;
            }

            if (this.InFlight != null || this.waiting.Count == 0) return;

            this.batches++;
            var batch = new Batch(
                this.Seat + "#" + this.batches.ToString(), this.Seat, this.User, this.Version, this.waiting.ToArray(), this.waitingFrom, this.Selection, this.waitingOrigin);
            this.InFlight = batch.Id;
            this.inFlightBatch = this.batches;
            this.sent = this.waiting;
            this.waiting = new List<Op>();
            this.Hand(batch);
        }

        // Hands a batch in flight to Outgoing. A handler that throws leaves it in flight, kept
        // for the next Send, and the throw goes on to the caller. Kept only while it is still in
        // flight: a handler can take its ack and send the next batch, whose own failed send
        // keeps that newer batch, which this one must not replace.
        private void Hand(Batch batch)
        {
            var outgoing = this.Outgoing;
            if (outgoing == null) return;
            var handed = false;
            try
            {
                outgoing(batch);
                handed = true;
            }
            finally
            {
                if (!handed && this.InFlight == batch.Id) this.unsent = batch;
            }
        }

        private Touched Replay(bool redo)
        {
            var sets = new List<Op>();
            var versions = new List<int>();
            this.HeldSets(sets, versions);
            var ops = this.chain.Take(redo, this.batches + 1, sets, versions, this.Specs);
            this.Status = ops == null ? (redo ? "" : NothingToUndo) : ops.Count == 0 ? Replaced : "";
            return ops == null ? null : this.Own(ops, redo ? Origins.Redo : Origins.Undo, this.After(ops, this.Selection));
        }

        // The caret after an undo or a redo, at the end of what the step touched in the
        // selection's flow. A step only in a flow an object there owns, such as a note's text,
        // puts it after that object. A step that gave way to everything changed nothing:
        // the selection stays.
        private Sel After(List<Op> ops, Sel sel)
        {
            var touched = new Touched();
            for (var i = 0; i < ops.Count; i++) touched.Add(ops[i]);
            if (touched.Has(sel.Path)) return Sel.Caret(sel.Path, touched.To(sel.Path));

            var items = this.Doc.Open(sel.Path).Items;
            for (var i = 0; i < ops.Count; i++)
            {
                if (Ordinal.IndexOf(ops[i].Path, sel.Path + "/", 0) != 0) continue;
                var id = ops[i].Path.Substring(sel.Path.Length + 1);
                var slash = Ordinal.IndexOf(id, "/", 0);
                if (slash >= 0) id = id.Substring(0, slash);
                for (var k = 0; k < items.Count; k++) if (items[k].Kind == ItemKind.Object && items[k].Id == id) return Sel.Caret(sel.Path, k + 1);
            }

            return sel;
        }

        // A step meets the held ops at the next Read (Absorb). Taken before that, it meets their
        // Sets now as it would then (UndoChain.Take): each brought back over the Inserts ahead of
        // it to the view the step is written on, with its commit version. held will not do: where
        // the seat's own unsent Set covered another seat's, held keeps nothing of it.
        private void HeldSets(List<Op> sets, List<int> versions)
        {
            var whole = new List<Op>();
            var at = new List<int>();
            for (var e = 0; e < this.heldBatches.Count; e++)
            {
                for (var i = 0; i < this.heldBatches[e].Count; i++)
                {
                    whole.Add(this.heldBatches[e][i]);
                    at.Add(this.heldVersions[e]);
                }
            }

            for (var j = 0; j < whole.Count; j++)
            {
                if (!(whole[j] is SetOp)) continue;
                var pieces = new List<Op>();
                pieces.Add(whole[j]);
                for (var k = j - 1; k >= 0 && pieces.Count > 0; k--) pieces = Back(pieces, whole[k]);
                for (var p = 0; p < pieces.Count; p++)
                {
                    sets.Add(pieces[p]);
                    versions.Add(at[j]);
                }
            }
        }

        // Sets made after an op of their flow, as they read without it: an Insert's items drop
        // out, and a Move's items go back where they were, the Sets in pieces.
        private static List<Op> Back(List<Op> sets, Op op)
        {
            var insert = op as InsertOp;
            var move = op as MoveOp;
            var back = new List<Op>();
            for (var i = 0; i < sets.Count; i++)
            {
                var set = (SetOp)sets[i];
                if (op.Path != set.Path || (insert == null && move == null)) back.Add(set);
                else if (move != null) back.AddRange(set.Moved(move.Inverse()));
                else
                {
                    var kept = Back(set, insert);
                    if (kept != null) back.Add(kept);
                }
            }

            return back;
        }

        // A Set made after an Insert, as it reads without it: the inserted items drop out. Null
        // when it set only those.
        private static SetOp Back(SetOp set, InsertOp insert)
        {
            var from = Before(set.From, insert);
            var to = Before(set.To, insert);
            return from < to ? new SetOp(set.Path, from, to, set.Key, set.Value, set.Yields) : null;
        }

        // An offset made after an Insert, without it. One inside the inserted items is where they start.
        private static int Before(int offset, InsertOp insert)
        {
            return offset <= insert.At ? offset : Math.Max(insert.At, offset - insert.Items.Length);
        }

        // A Set of a property with a partner and no list, listing the objects in its range now.
        private Op Listed(Op op)
        {
            var set = op as SetOp;
            if (set == null || set.Objects != null || this.Specs.PartnerOf(set.Key) == null) return op;
            var ids = SetOp.ObjectsIn(this.Doc.Open(set.Path), set.From, set.To);
            return ids == null ? op : set.WithObjects(ids);
        }

        // The one path for the seat's own ops: a new edit, an undo or a redo. The chain takes
        // the inverse of each op as it is applied.
        private Touched Own(List<Op> made, string origin, Sel selAfter)
        {
            // Each Set of a property with a partner lists the objects in its range, before it
            // applies, and so does each inverse Set, after. The listed ops go on.
            var touched = new Touched();
            var ops = new List<Op>();
            for (var i = 0; i < made.Count; i++)
            {
                var op = this.Listed(made[i]);
                var inverse = op.Apply(this.Doc, this.Specs, this.step);
                for (var j = 0; j < inverse.Count; j++) inverse[j] = this.Listed(inverse[j]);
                this.chain.Did(op, inverse);
                touched.Add(op);
                ops.Add(op);
            }

            // The held ops are committed, so they come first. The seat's ops are sent as they
            // apply once those are in.
            var mine = new List<Op>();
            this.held = OpLists.Cross(this.held, ops, mine, this.Specs);
            var carried = OpLists.Yielding(ops);
            for (var e = 0; e < this.heldBatches.Count; e++)
            {
                var carriedOut = new List<Op>();
                this.heldBatches[e] = OpLists.Cross(this.heldBatches[e], carried, carriedOut, this.Specs);
                carried = carriedOut;
            }

            if (this.waiting.Count == 0) this.waitingFrom = this.Selection;
            for (var i = 0; i < mine.Count; i++) OpLists.Append(this.waiting, mine[i]);
            this.waitingOrigin = origin;
            this.Selection = selAfter;
            this.Marks = null;
            this.typing = origin == Origins.Typed;

            // A throw in a Changed handler, such as a view's redraw, still reaches the caller, but
            // never keeps ops already in the document from going out.
            try
            {
                var changed = this.Changed;
                if (changed != null) changed(touched);
            }
            finally
            {
                this.Send();
            }

            return touched;
        }

        // Takes the held ops in: they change the document and move the selection, and the undo
        // steps are made current over them. Returns what they touched.
        private Touched Absorb()
        {
            var touched = this.ApplyHeld(this.Doc);
            var corrections = new List<Op>();
            for (var e = 0; e < this.heldBatches.Count; e++) corrections = this.chain.Crossed(this.heldBatches[e], this.heldVersions[e], this.Specs, corrections);
            this.Selection = Map(this.Selection, this.held);
            this.held = new List<Op>();
            this.heldBatches = new List<List<Op>>();
            this.heldVersions = new List<int>();
            this.chain.Settle();

            // An undo op already made and sent meets a Set committed under its edit: the seat sends
            // a Set that corrects it, an op of its own with no undo step.
            if (corrections.Count > 0)
            {
                if (this.waiting.Count == 0) this.waitingFrom = this.Selection;
                for (var i = 0; i < corrections.Count; i++)
                {
                    corrections[i] = this.Listed(corrections[i]);
                    corrections[i].Apply(this.Doc, this.Specs, null);
                    touched.Add(corrections[i]);
                    OpLists.Append(this.waiting, corrections[i]);
                }

                this.waitingOrigin = Origins.Undo;
            }

            try
            {
                var changed = this.Changed;
                if (changed != null) changed(touched);
            }
            finally
            {
                if (corrections.Count > 0) this.Send();
            }

            return touched;
        }

        private static Sel Map(Sel sel, List<Op> ops)
        {
            for (var i = 0; i < ops.Count; i++) sel = new Sel(ops[i].MapPoint(sel.Anchor), ops[i].MapPoint(sel.Head));
            return sel;
        }

        private void Expect(int version)
        {
            if (version != this.Version + 1)
            {
                throw new ArgumentException("Seat " + this.Seat + " is at version " + this.Version.ToString() + " and was given version " + version.ToString() + ".");
            }
        }

        // The highest n of an id prefix + n in the document, 0 for none: an object's id, a
        // segment of a flow's path, or the id in a property's key ("deleted:A.u.3").
        private static int Highest(Doc doc, string prefix)
        {
            var top = 0;
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                var items = doc.Flows[f].Items;
                top = Math.Max(top, Highest(doc.Flows[f].Path, prefix));
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i].Kind == ItemKind.Object) top = Math.Max(top, Highest(items[i].Id, prefix));
                    for (var k = 0; k < items[i].Props.Count; k++) top = Math.Max(top, Highest(items[i].Props.KeyAt(k), prefix));
                }
            }

            return top;
        }

        // The same over the parts of a name between '/' and ':'. Digits are read by hand, ASCII
        // only (the same on both runtimes); more than 9 of them is no id a seat made: Ids.Max, where Next stops, has 9.
        private static int Highest(string name, string prefix)
        {
            var top = 0;
            var part = 0;
            for (var i = 0; i <= name.Length; i++)
            {
                if (i < name.Length && name[i] != '/' && name[i] != ':') continue;
                var digits = i - part - prefix.Length;
                var n = digits > 0 && digits <= 9 && name.Substring(part, prefix.Length) == prefix ? 0 : -1;
                for (var d = i - digits; n >= 0 && d < i; d++) n = name[d] >= '0' && name[d] <= '9' ? (n * 10) + (name[d] - '0') : -1;
                top = Math.Max(top, n);
                part = i + 1;
            }

            return top;
        }
    }
}
