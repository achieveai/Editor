namespace Editor.Core.Ops
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// Moves the items [Start, End) to just before item Target, which lies outside them: whole
    /// paragraphs, from a break to a later break or the flow's end. Items keep their properties,
    /// so hidden and struck pieces travel. Its inverse is the Move that puts them back.
    /// </summary>
    public sealed class MoveOp : Op
    {
        public readonly int Start;
        public readonly int End;
        public readonly int Target;

        // From..To is the region it reorders, as it stands once applied.
        public MoveOp(string path, int start, int end, int target)
            : base(path, start < target ? start : target, end > target ? end : target)
        {
            this.Start = start;
            this.End = end;
            this.Target = target;
        }

        public override string Kind { get { return "Move"; } }

        /// <summary>True when it changes nothing: no items, or a target at its own edge.</summary>
        public bool Idle { get { return this.Start == this.End || this.Target == this.Start || this.Target == this.End; } }

        /// <summary>Where item <paramref name="j"/> lands. An item at or past the flow's end stays.</summary>
        public int Image(int j)
        {
            var n = this.End - this.Start;
            if (this.Target <= this.Start)
            {
                return j < this.Target || j >= this.End ? j : j < this.Start ? j + n : j - this.Start + this.Target;
            }

            return j < this.Start || j >= this.Target ? j : j < this.End ? j - this.Start + this.Target - n : j - n;
        }

        /// <summary>The Move that puts the items back, before the item that followed them.</summary>
        public MoveOp Inverse()
        {
            var n = this.End - this.Start;
            return this.Target <= this.Start
                ? new MoveOp(this.Path, this.Target, this.Target + n, this.End)
                : new MoveOp(this.Path, this.Target - n, this.Target, this.Start);
        }

        public override List<Op> Apply(Doc doc, SpecTable specs, string step)
        {
            var items = doc.Open(this.Path).Items;
            if (this.Start < 0 || this.Start > this.End || this.End > items.Count || this.Target < 0 || this.Target > items.Count
                || (this.Start < this.Target && this.Target < this.End))
            {
                throw new ArgumentException(this.Describe() + " is outside flow " + this.Path + ".");
            }

            // Plain loops: the block comes out, then goes in where its target now is.
            var block = new List<Item>();
            for (var i = this.Start; i < this.End; i++) block.Add(items[i]);
            for (var i = 0; i < block.Count; i++) items.RemoveAt(this.Start);
            var at = this.Target <= this.Start ? this.Target : this.Target - block.Count;
            for (var i = 0; i < block.Count; i++) items.Insert(at + i, block[i]);

            var inverse = new List<Op>();
            inverse.Add(this.Inverse());
            return inverse;
        }

        // A point belongs to the item before it: the start and the end of the block's text
        // travel; Start and Target stay. A point in another flow passes through.
        public override Pos MapPoint(Pos point)
        {
            return point.Path != this.Path || point.Offset == 0 ? point : new Pos(point.Path, this.Image(point.Offset - 1) + 1, point.Bias);
        }

        // A step over the seat's own later op: Start, End - 1 and Target follow their items
        // (the flow's end counts as one), with no conflict rule and no attach.
        public override List<Op> Moved(Op over)
        {
            var result = new List<Op>();
            result.Add(new MoveOp(this.Path, this.Follow(over, this.Start), this.Follow(over, this.End - 1) + 1, this.Follow(over, this.Target)));
            return result;
        }

        private int Follow(Op over, int item)
        {
            return over.MapPoint(new Pos(this.Path, item + 1, Bias.Before)).Offset - 1;
        }

        public override string Describe()
        {
            return "Move " + this.Path + " " + this.Start.ToString() + ".." + this.End.ToString() + " >" + this.Target.ToString();
        }

        /// <summary>
        /// This Move once <paramref name="o"/> is in. Two moves that share an item, or that would
        /// each put its block inside the other's, conflict: the first one wins and the later one
        /// is dropped. Otherwise the ends and the target follow their items, and a
        /// block that o put right above this one goes along with it. An undo or redo
        /// <paramref name="step"/> crosses without that. A step that comes in idle stays,
        /// even where o moved other paragraphs: a later op of its own seat made it so and can
        /// make it move again. One that o leaves idle is a dead press, as when o made the
        /// same move. Neither o nor a Move sent is ever idle: an undo leaves an idle Move out.
        /// </summary>
        internal void Over(MoveOp o, bool first, bool step, List<Op> result)
        {
            if (this.Start == o.Start && this.End == o.End && this.Target == o.Target) return;

            var shared = this.Start < o.End && o.Start < this.End;
            var cycle = o.Start <= this.Target && this.Target < o.End && this.Start <= o.Target && o.Target < this.End;
            if (shared || cycle)
            {
                // The first one wins: o is taken back and this applies as made.
                if (!first) return;
                result.Add(o.Inverse());
                result.Add(this);
                return;
            }

            // At the same target the first block sits first.
            var start = !step && o.Target == this.Start ? o.Image(o.Start) : o.Image(this.Start);
            var target = this.Target == o.Target && first ? o.Image(o.Start) : o.Image(this.Target);
            var moved = new MoveOp(this.Path, start, o.Image(this.End - 1) + 1, target);
            if (!moved.Idle || (step && this.Idle)) result.Add(moved);
        }

        // Over an Insert: each of Start, End and Target shifts when the insert is at or before it.
        protected override void OverInsert(InsertOp over, bool first, SpecTable specs, List<Op> result)
        {
            var k = over.Items.Length;
            var at = over.At;
            result.Add(new MoveOp(this.Path, this.Start + (at <= this.Start ? k : 0), this.End + (at <= this.End ? k : 0), this.Target + (at <= this.Target ? k : 0)));
        }

        protected override void OverSet(SetOp over, bool first, SpecTable specs, List<Op> result)
        {
            result.Add(this);
        }

        protected override void OverMove(MoveOp over, bool first, SpecTable specs, List<Op> result)
        {
            this.Over(over, first, false, result);
        }
    }
}
