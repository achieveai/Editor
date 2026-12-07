namespace Editor.Core.Sync
{
    using System.Collections.Generic;
    using Editor.Core.Ops;
    using Editor.Core.Specs;

    /// <summary>
    /// One seat's undo steps and redo steps. A step holds the ops that take back one edit of
    /// the seat, the newest first: Sets, and a Move for a move. Every step is kept current, so
    /// an undo is its newest step applied as a new edit. A step never inserts and never removes.
    /// </summary>
    /// <remarks>
    /// A Set another seat made on purpose meets the steps in authority order: an older step gives
    /// way to it; a newer step of an edit on purpose takes its value where no older step did.
    /// </remarks>
    public sealed class UndoChain
    {
        // The version of a batch not yet acked: later than any (int.MaxValue; NScript has no MaxValue).
        private const int Unacked = 2147483647;

        private readonly List<Step> undo = new List<Step>();
        private readonly List<Step> redo = new List<Step>();

        // The step that takes the inverses of the edit being applied.
        private Step open;

        public int UndoDepth
        {
            get
            {
                var count = 0;
                for (var s = 0; s < this.undo.Count; s++) count += this.undo[s].Taken ? 0 : 1;
                return count;
            }
        }

        public int RedoDepth { get { return this.redo.Count; } }

        /// <summary>
        /// A new edit of the seat starts, to be sent in batch number <paramref name="batch"/>.
        /// Its inverse is a new undo step, or goes on with the newest one when
        /// <paramref name="joins"/>. Nothing is left to redo.
        /// </summary>
        public void Edit(bool joins, int batch)
        {
            this.redo.Clear();
            if (!joins || this.undo.Count == 0 || this.undo[this.undo.Count - 1].Taken) this.undo.Add(new Step(batch, true));
            this.open = this.undo[this.undo.Count - 1];
        }

        /// <summary>
        /// The newest step to undo or redo, once it has met the held Sets (on a copy, so the next
        /// Read meets only the steps left). Its take-back is a new step on the other side, sent in
        /// batch <paramref name="batch"/>. An undo of an edit on purpose stays, taken, until its
        /// batch is acked and a Read ran, so a Set committed under the edit corrects it. Null if none.
        /// </summary>
        public List<Op> Take(bool redo, int batch, List<Op> held, List<int> versions, SpecTable specs)
        {
            var from = redo ? this.redo : this.undo;
            var index = from.Count - 1;
            while (index >= 0 && from[index].Taken) index--;
            if (index < 0) return null;

            var undoCopy = Copy(this.undo);
            var redoCopy = Copy(this.redo);
            var met = new List<int>();
            for (var i = 0; i < held.Count; i++)
            {
                Cross(undoCopy, redoCopy, held[i], versions[i], specs, null);
                if (!met.Contains(versions[i])) met.Add(versions[i]);
            }

            var ops = Live((redo ? redoCopy : undoCopy)[index].Ops);
            var step = from[index];
            // A redo is the edit on purpose again: the undo step it opens meets other seats' Sets
            // as the edit's own step did. An undo's redo step is not one.
            this.open = new Step(batch, redo);
            this.open.Met = met;
            if (!redo && step.OnPurpose && ops.Count > 0)
            {
                step.Taken = true;
                step.Ops = new List<Op>(ops);
                step.UndoBatch = batch;
                step.Met = met;
                step.Opened = this.open;
            }
            else
            {
                from.RemoveAt(index);
            }

            // A redo of a taken undo goes on top of it: nothing is left for it to correct.
            for (var s = this.undo.Count - 1; redo && s >= 0; s--)
            {
                if (this.undo[s].Taken && this.undo[s].Opened == step) this.undo.RemoveAt(s);
            }

            (redo ? this.undo : this.redo).Add(this.open);
            return ops;
        }

        /// <summary>The seat's batch number <paramref name="batch"/> was committed as <paramref name="version"/>.</summary>
        public void Committed(int batch, int version)
        {
            for (var s = 0; s < this.undo.Count; s++)
            {
                if (this.undo[s].Batch == batch && this.undo[s].Version == Unacked) this.undo[s].Version = version;
                if (this.undo[s].Taken && this.undo[s].UndoBatch == batch) this.undo[s].UndoVersion = version;
            }

            for (var s = 0; s < this.redo.Count; s++)
            {
                if (this.redo[s].Batch == batch && this.redo[s].Version == Unacked) this.redo[s].Version = version;
            }
        }

        /// <summary>After a Read: a taken step whose undo is acked has nothing left to meet.</summary>
        public void Settle()
        {
            for (var s = this.undo.Count - 1; s >= 0; s--)
            {
                if (this.undo[s].Taken && this.undo[s].UndoVersion != Unacked) this.undo.RemoveAt(s);
            }
        }

        /// <summary>
        /// The seat applied an op of its own, with this inverse. Over the seat's own op the
        /// steps only move, redo steps too (an undo may be a Move). The inverse goes in front of
        /// the step that is open; that step's older ops apply after it, so they move through it too.
        /// </summary>
        public void Did(Op op, List<Op> inverse)
        {
            for (var s = 0; s < this.undo.Count; s++) this.undo[s].Ops = Moved(this.undo[s].Ops, op);
            for (var s = 0; s < this.redo.Count; s++) this.redo[s].Ops = Moved(this.redo[s].Ops, op);
            for (var i = 0; i < inverse.Count; i++) this.open.Ops = Moved(this.open.Ops, inverse[i]);
            for (var i = inverse.Count - 1; i >= 0; i--) Push(this.open.Ops, inverse[i]);
        }

        // The ops of a step, less any idle Move: it changes nothing, so an undo never sends one.
        // The step keeps it, as a later op can make it move again.
        private static List<Op> Live(List<Op> ops)
        {
            var live = new List<Op>();
            for (var i = 0; i < ops.Count; i++)
            {
                var move = ops[i] as MoveOp;
                if (move == null || !move.Idle) live.Add(ops[i]);
            }

            return live;
        }

        private static List<Op> Moved(List<Op> ops, Op op)
        {
            var now = new List<Op>();
            for (var i = 0; i < ops.Count; i++) now.AddRange(ops[i].Moved(op));
            return now;
        }

        /// <summary>
        /// Ops of another seat, committed as <paramref name="version"/>, are in. Every step is made
        /// current over them, as an edit that had not seen them (a step that hides text grows over
        /// text typed inside it); a Set made on purpose meets them in authority order. Returns the
        /// corrections carried over these ops, plus one for each piece a taken step took. A step
        /// with nothing left stays a step: undoing it changes nothing.
        /// </summary>
        public List<Op> Crossed(List<Op> theirs, int version, SpecTable specs, List<Op> corrections)
        {
            for (var t = 0; t < theirs.Count; t++)
            {
                corrections = Over(corrections, theirs[t], specs);
                Cross(this.undo, this.redo, theirs[t], version, specs, corrections);
            }

            return corrections;
        }

        private static void Cross(List<Step> undo, List<Step> redo, Op theirs, int version, SpecTable specs, List<Op> corrections)
        {
            // A Set made on purpose: the part of it no step has taken yet. Oldest step first.
            var set = theirs as SetOp;
            var onPurpose = set != null && !set.Yields;
            var left = new List<int[]>();
            if (onPurpose) left.Add(new[] { set.From, set.To });
            var skip = new List<Step>();
            for (var s = 0; s < undo.Count; s++)
            {
                var step = undo[s];
                if (Seen(step, theirs, version)) continue;
                if (!onPurpose || !step.OnPurpose || step.Version <= version)
                {
                    step.Ops = Over(step.Ops, theirs, specs);
                    continue;
                }

                var taken = Take(step, set, left, specs, corrections);
                for (var c = 0; c < taken.Count; c++) left = Without(left, taken[c]);
                if (step.Taken && taken.Count > 0) skip.Add(step.Opened);
            }

            // The redo a taken step opened keeps the edit's own values where that step took the Set.
            for (var s = 0; s < redo.Count; s++)
            {
                if (!Seen(redo[s], theirs, version) && !skip.Contains(redo[s])) redo[s].Ops = Over(redo[s].Ops, theirs, specs);
            }
        }

        // A newer step of an edit on purpose: each of its Sets of the same property takes the
        // Set's value inside left, and keeps its own outside. Returns the ranges it took.
        private static List<int[]> Take(Step step, SetOp set, List<int[]> left, SpecTable specs, List<Op> corrections)
        {
            var now = new List<Op>();
            var taken = new List<int[]>();
            for (var i = 0; i < step.Ops.Count; i++)
            {
                var mine = step.Ops[i] as SetOp;
                if (mine == null || mine.Path != set.Path || mine.Key != set.Key)
                {
                    now.AddRange(step.Ops[i].Rebase(set, false, specs));
                    continue;
                }

                var at = mine.From;
                for (var r = 0; r < left.Count; r++)
                {
                    var from = left[r][0] > mine.From ? left[r][0] : mine.From;
                    var to = left[r][1] < mine.To ? left[r][1] : mine.To;
                    if (from >= to) continue;
                    mine.Span(at, from, mine.Value, now);
                    mine.Span(from, to, set.Value, now);

                    // The undo op is made already: a Set corrects it with this value.
                    if (step.Taken && corrections != null && mine.Value != set.Value) corrections.Add(new SetOp(set.Path, from, to, set.Key, set.Value, true));
                    taken.Add(new[] { from, to });
                    at = to;
                }

                mine.Span(at, mine.To, mine.Value, now);
            }

            step.Ops = now;
            return taken;
        }

        // A held Set of a batch this step already took in when it was made (Take). Held Inserts
        // still move it.
        private static bool Seen(Step step, Op theirs, int version)
        {
            return theirs is SetOp && step.Met.Contains(version);
        }

        private static List<int[]> Without(List<int[]> ranges, int[] cut)
        {
            var left = new List<int[]>();
            for (var r = 0; r < ranges.Count; r++)
            {
                var range = ranges[r];
                if (cut[1] <= range[0] || cut[0] >= range[1])
                {
                    left.Add(range);
                    continue;
                }

                if (range[0] < cut[0]) left.Add(new[] { range[0], cut[0] });
                if (cut[1] < range[1]) left.Add(new[] { cut[1], range[1] });
            }

            return left;
        }

        private static List<Op> Over(List<Op> ops, Op theirs, SpecTable specs)
        {
            var now = new List<Op>();
            for (var i = 0; i < ops.Count; i++) now.AddRange(ops[i].RebaseStep(theirs, specs));
            return now;
        }

        private static List<Step> Copy(List<Step> steps)
        {
            var copy = new List<Step>();
            for (var s = 0; s < steps.Count; s++)
            {
                var step = new Step(steps[s].Batch, steps[s].OnPurpose);
                step.Ops = new List<Op>(steps[s].Ops);
                step.Version = steps[s].Version;
                step.Taken = steps[s].Taken;
                step.Met = steps[s].Met;
                copy.Add(step);
            }

            return copy;
        }

        // Adds an op at the front of a step. Typed text hides under one id, so the Set of a
        // letter joins the Set of the letter before it.
        private static void Push(List<Op> step, Op op)
        {
            var set = op as SetOp;
            var before = step.Count > 0 ? step[0] as SetOp : null;
            if (set == null || before == null || before.Path != set.Path || before.Key != set.Key || before.Value != set.Value || before.To != set.From)
            {
                step.Insert(0, op);
                return;
            }

            step[0] = new SetOp(set.Path, before.From, set.To, set.Key, set.Value, true, SetOp.Union(before.Objects, set.Objects));
        }

        private sealed class Step
        {
            public readonly int Batch;

            // The inverse of an edit on purpose, or of a redo (the edit again). An undo opens one that is not.
            public readonly bool OnPurpose;

            public List<Op> Ops = new List<Op>();

            // The commit version of the batch; until it is acked, later than any.
            public int Version = Unacked;

            // The commit versions of the held Sets the step took in when Take made it. A held Set
            // that Take never met, as it set only held text, is not one of them.
            public List<int> Met = new List<int>();

            // An undo of this step is made and not yet settled: its batch, its version once
            // acked, and the redo step it opened.
            public bool Taken;
            public int UndoBatch;
            public int UndoVersion = Unacked;
            public Step Opened;

            public Step(int batch, bool onPurpose)
            {
                this.Batch = batch;
                this.OnPurpose = onPurpose;
            }
        }
    }
}
