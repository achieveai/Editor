namespace Editor.Core.Ops
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// Sets one property on a range of items; a null value removes it. Its inverse is the Sets
    /// that put the old values back.
    /// </summary>
    public sealed class SetOp : Op
    {
        public readonly string Key;
        public readonly string Value;

        /// <summary>
        /// True for a Set nobody made on purpose: an inverse, or a Set gained by the extra rule.
        /// Where it overlaps a Set of the same property that was made on purpose, it goes
        /// underneath, whichever of the two came first.
        /// </summary>
        public readonly bool Yields;

        /// <summary>
        /// The ids of the objects in the range when the Set was made, null for none. An insert
        /// into a flow one of them owns meets this Set as one inside its range would. The seat
        /// fills it as it applies its own Set (Session.Own); Describe does not print it.
        /// </summary>
        public readonly string[] Objects;

        public SetOp(string path, int from, int to, string key, string value)
            : this(path, from, to, key, value, false)
        {
        }

        public SetOp(string path, int from, int to, string key, string value, bool yields)
            : this(path, from, to, key, value, yields, null)
        {
        }

        public SetOp(string path, int from, int to, string key, string value, bool yields, string[] objects)
            : base(path, from, to)
        {
            this.Key = key;
            this.Value = value;
            this.Yields = yields;
            this.Objects = objects;
        }

        public override string Kind { get { return "Set"; } }

        public override List<Op> Apply(Doc doc, SpecTable specs, string step)
        {
            var items = doc.Open(this.Path).Items;
            if (this.From < 0 || this.From > this.To || this.To > items.Count)
            {
                throw new ArgumentException("Set " + this.From.ToString() + ".." + this.To.ToString() + " is outside flow " + this.Path + ".");
            }

            // One inverse Set per run of items that had the same old value.
            var inverse = new List<Op>();
            var runStart = this.From;
            for (var i = this.From; i < this.To; i++)
            {
                var old = items[i].Props.Get(this.Key);
                items[i].Props = items[i].Props.With(this.Key, this.Value);
                if (i + 1 < this.To && items[i + 1].Props.Get(this.Key) == old) continue;

                inverse.Add(new SetOp(this.Path, runStart, i + 1, this.Key, old, true));
                runStart = i + 1;
            }

            return inverse;
        }

        public override Pos MapPoint(Pos point)
        {
            return point;
        }

        public override string Describe()
        {
            return "Set " + this.Path + " " + this.From.ToString() + ".." + this.To.ToString() + " " + this.Key + "=" + (this.Value == null ? "null" : this.Value) + (this.Yields ? " under" : "");
        }

        /// <summary>The same Set, as one that yields.</summary>
        public SetOp Yielding()
        {
            return new SetOp(this.Path, this.From, this.To, this.Key, this.Value, true, this.Objects);
        }

        /// <summary>Adds the same Set on from..to with this value to result, unless the range is empty.</summary>
        public void Span(int from, int to, string value, List<Op> result)
        {
            if (from < to) result.Add(new SetOp(this.Path, from, to, this.Key, value, this.Yields, this.Objects));
        }

        /// <summary>The same Set, listing these objects.</summary>
        public SetOp WithObjects(string[] objects)
        {
            return new SetOp(this.Path, this.From, this.To, this.Key, this.Value, this.Yields, objects);
        }

        /// <summary>The ids of the objects in from..to of a flow, null for none.</summary>
        public static string[] ObjectsIn(Flow flow, int from, int to)
        {
            string[] ids = null;
            for (var i = from; i < to && i < flow.Items.Count; i++)
            {
                if (flow.Items[i].Kind == ItemKind.Object) ids = Union(ids, new[] { flow.Items[i].Id });
            }

            return ids;
        }

        /// <summary>The ids in either list, each once, null for none.</summary>
        public static string[] Union(string[] a, string[] b)
        {
            if (a == null || b == null) return a == null ? b : a;
            var all = new List<string>();
            for (var i = 0; i < a.Length; i++) all.Add(a[i]);
            for (var i = 0; i < b.Length; i++) if (all.IndexOf(b[i]) < 0) all.Add(b[i]);
            var ids = new string[all.Count];
            for (var i = 0; i < all.Count; i++) ids[i] = all[i];
            return ids;
        }

        /// <summary>
        /// This Set once <paramref name="over"/> is in, for position only: its ends move right,
        /// and an insert strictly inside makes the range grow. A Move gives the pieces its items
        /// now lie in.
        /// </summary>
        public override List<Op> Moved(Op over)
        {
            var result = new List<Op>();
            var move = over as MoveOp;
            if (move != null && move.Path == this.Path) this.OverMove(move, false, null, result);
            else result.Add(this.Shifted(over));
            return result;
        }

        // An insert strictly inside also brings the objects it carries into the list.
        private SetOp Shifted(Op over)
        {
            var objects = this.Objects;
            var insert = over as InsertOp;
            if (insert != null && insert.Path == this.Path && this.From < insert.At && insert.At < this.To)
            {
                for (var i = 0; i < insert.Items.Length; i++)
                {
                    if (insert.Items[i].Kind == ItemKind.Object) objects = Union(objects, new[] { insert.Items[i].Id });
                }
            }

            // An empty Set keeps its ends equal: mapped apart over an insert at its offset, the
            // start after the insert and the end before it, it would come out reversed.
            var from = over.MapPoint(new Pos(this.Path, this.From, Bias.After)).Offset;
            return new SetOp(
                this.Path,
                from,
                this.From == this.To ? from : over.MapPoint(new Pos(this.Path, this.To, Bias.Before)).Offset,
                this.Key,
                this.Value,
                this.Yields,
                objects);
        }

        /// <summary>
        /// The one extra rule. This Set and an Insert that did not see each other meet when the
        /// insert lands strictly inside the range, or in a flow an object of the range owns. A
        /// property with a partner then gains a Set of the partner, with the same value, over the
        /// range, grown by the new items when they are in this flow. Both ops add this same Set
        /// when they are made current, so both sides end the same.
        /// </summary>
        public void Meet(InsertOp insert, SpecTable specs, List<Op> result)
        {
            var partner = specs.PartnerOf(this.Key);
            if (partner == null) return;

            if (insert.Path != this.Path)
            {
                if (this.Owns(insert.Path)) result.Add(new SetOp(this.Path, this.From, this.To, partner, this.Value, true));
                return;
            }

            if (insert.At <= this.From || insert.At >= this.To) return;
            result.Add(new SetOp(this.Path, this.From, this.To + insert.Items.Length, partner, this.Value, true));
        }

        // True when the path lies under this Set's flow and one of its segments is a listed id.
        private bool Owns(string path)
        {
            if (this.Objects == null || Ordinal.IndexOf(path, this.Path + "/", 0) != 0) return false;
            var inner = path.Substring(this.Path.Length) + "/";
            for (var i = 0; i < this.Objects.Length; i++) if (Ordinal.IndexOf(inner, "/" + this.Objects[i] + "/", 0) >= 0) return true;
            return false;
        }

        protected override void OverInsert(InsertOp over, bool first, SpecTable specs, List<Op> result)
        {
            result.Add(this.Shifted(over));
            this.Meet(over, specs, result);
        }

        // Over a Set of the same key: where they overlap, one stays on top and the other goes
        // underneath, so it keeps only what lies outside. A Set that yields goes underneath.
        // Between two that both yield, or that both do not, the first one does.
        protected override void OverSet(SetOp over, bool first, SpecTable specs, List<Op> result)
        {
            var under = over.Key == this.Key && (this.Yields == over.Yields ? first : this.Yields);
            this.Span(this.From, under && over.From < this.To ? over.From : this.To, this.Value, result);
            if (under) this.Span(over.To > this.From ? over.To : this.From, this.To, this.Value, result);
        }

        // Over a Move: the same items where they now lie, as runs. A block moved across the
        // range's edge splits it in two at most.
        protected override void OverMove(MoveOp over, bool first, SpecTable specs, List<Op> result)
        {
            var back = over.Inverse();
            var to = this.To > over.To ? this.To : over.To;
            var run = -1;
            for (var p = this.From < over.From ? this.From : over.From; p <= to; p++)
            {
                var j = p < to ? back.Image(p) : -1;
                var inside = this.From <= j && j < this.To;
                if (inside && run < 0) run = p;
                if (inside || run < 0) continue;

                this.Span(run, p, this.Value, result);
                run = -1;
            }
        }
    }
}
