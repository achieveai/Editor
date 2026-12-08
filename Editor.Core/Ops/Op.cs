namespace Editor.Core.Ops
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// A change to one flow. It never changes after it is made, so the seats of one page can
    /// share it.
    /// </summary>
    public abstract class Op
    {
        public readonly string Path;

        /// <summary>The items it touches, as offsets once it is applied.</summary>
        public readonly int From;
        public readonly int To;

        protected Op(string path, int from, int to)
        {
            this.Path = path;
            this.From = from;
            this.To = to;
        }

        /// <summary>"Insert", "Set" or "Move".</summary>
        public abstract string Kind { get; }

        /// <summary>
        /// Changes the document and returns its inverse: the Sets that take the change back.
        /// <paramref name="step"/> is the id of the undo step the change belongs to. New items are
        /// hidden under it when the step is undone.
        /// </summary>
        public abstract List<Op> Apply(Doc doc, SpecTable specs, string step);

        /// <summary>Where a position lands once this op is applied.</summary>
        public abstract Pos MapPoint(Pos point);

        /// <summary>
        /// This op, made current against an op on the same document that it had not seen.
        /// <paramref name="first"/>: this op comes first in the final order. It comes back as
        /// no op or a few. It never reads the document.
        /// </summary>
        public List<Op> Rebase(Op over, bool first, SpecTable specs)
        {
            var result = new List<Op>();
            var insert = over as InsertOp;
            var move = over as MoveOp;
            if (over.Path != this.Path)
            {
                // Other flows pass, except for the meet of a Set and an insert into a flow an
                // object in the Set's range owns. Both sides add the same Set.
                result.Add(this);
                if (this is SetOp && insert != null) ((SetOp)this).Meet(insert, specs, result);
                else if (this is InsertOp && over is SetOp) ((SetOp)over).Meet((InsertOp)this, specs, result);
            }
            else if (insert != null) this.OverInsert(insert, first, specs, result);
            else if (move != null) this.OverMove(move, first, specs, result);
            else this.OverSet((SetOp)over, first, specs, result);

            return result;
        }

        /// <summary>
        /// An undo or redo step made current against an op it had not seen. A step is not part
        /// of convergence: it comes later, and a Move step crosses a Move without attach.
        /// Once undone, its op goes out and is rebased as any other.
        /// </summary>
        public List<Op> RebaseStep(Op over, SpecTable specs)
        {
            var move = this as MoveOp;
            var other = over as MoveOp;
            if (move == null || other == null || other.Path != this.Path) return this.Rebase(over, false, specs);

            var result = new List<Op>();
            move.Over(other, false, true, result);
            return result;
        }

        /// <summary>
        /// An undo or redo step's op once the seat's own op <paramref name="over"/> is in, for
        /// position only. An Insert is never part of a step.
        /// </summary>
        public virtual List<Op> Moved(Op over)
        {
            throw new InvalidOperationException(this.Kind + " is never part of an undo step.");
        }

        /// <summary>The op as one line of the ops log. It holds document text: never send it to a server log.</summary>
        public abstract string Describe();

        protected abstract void OverInsert(InsertOp over, bool first, SpecTable specs, List<Op> result);

        protected abstract void OverSet(SetOp over, bool first, SpecTable specs, List<Op> result);

        protected abstract void OverMove(MoveOp over, bool first, SpecTable specs, List<Op> result);
    }
}
