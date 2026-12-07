namespace Editor.Core.Ops
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>Adds items at a position. Its inverse is a Set that hides them.</summary>
    public sealed class InsertOp : Op
    {
        public readonly Item[] Items;

        public InsertOp(string path, int at, Item[] items)
            : base(path, at, at + items.Length)
        {
            this.Items = items;
        }

        public int At { get { return this.From; } }

        public override string Kind { get { return "Insert"; } }

        public override List<Op> Apply(Doc doc, SpecTable specs, string step)
        {
            var items = doc.Open(this.Path).Items;
            if (this.At < 0 || this.At > items.Count) throw new ArgumentException("Insert at " + this.At.ToString() + " is outside flow " + this.Path + ".");

            // Clones: the same op is applied at every seat, and each seat changes its own items.
            for (var i = 0; i < this.Items.Length; i++) items.Insert(this.At + i, this.Items[i].Clone());

            var inverse = new List<Op>();
            inverse.Add(new SetOp(this.Path, this.From, this.To, specs.HideKey(step), SpecTable.On, true));
            return inverse;
        }

        public override Pos MapPoint(Pos point)
        {
            var moves = point.Path == this.Path
                && (this.At < point.Offset || (this.At == point.Offset && point.Bias == Bias.After));
            return moves ? new Pos(point.Path, point.Offset + this.Items.Length, point.Bias) : point;
        }

        // One quoted piece per run of items with the same properties, each followed by them:
        // Insert b@12 "blue " bold=1, "x"
        public override string Describe()
        {
            var line = "Insert " + this.Path + "@" + this.At.ToString();
            var i = 0;
            while (i < this.Items.Length)
            {
                var props = this.Items[i].Props;
                var text = "";
                line += i == 0 ? " \"" : ", \"";
                for (; i < this.Items.Length && this.Items[i].Props.SameAs(props); i++)
                {
                    var item = this.Items[i];
                    text += item.Kind == ItemKind.Char ? item.Text : item.Kind == ItemKind.Break ? "¶" : "{" + item.Type + " " + item.Id + "}";
                }

                line += text + "\"";
                for (var p = 0; p < props.Count; p++) line += " " + props.KeyAt(p) + "=" + props.ValueAt(p);
            }

            return line;
        }

        // Over an Insert: it moves right if the other is before it. At the same spot, one that
        // starts no paragraph sits ahead of one that does, so text typed at a paragraph's end stays
        // in it; else the first one sits first.
        protected override void OverInsert(InsertOp over, bool first, SpecTable specs, List<Op> result)
        {
            var breaks = this.Items.Length > 0 && this.Items[0].Kind == ItemKind.Break;
            var ahead = breaks == (over.Items.Length > 0 && over.Items[0].Kind == ItemKind.Break) ? first : !breaks;
            var at = over.MapPoint(new Pos(this.Path, this.At, ahead ? Bias.Before : Bias.After)).Offset;
            result.Add(new InsertOp(this.Path, at, this.Items));
        }

        // Over a Move: it stays right after the item it followed.
        protected override void OverMove(MoveOp over, bool first, SpecTable specs, List<Op> result)
        {
            result.Add(new InsertOp(this.Path, over.MapPoint(new Pos(this.Path, this.At, Bias.After)).Offset, this.Items));
        }

        // Over a Set: strictly inside its range, the new items take its value.
        protected override void OverSet(SetOp over, bool first, SpecTable specs, List<Op> result)
        {
            var items = this.Items;
            if (over.From < this.At && this.At < over.To)
            {
                items = new Item[this.Items.Length];
                for (var i = 0; i < items.Length; i++)
                {
                    items[i] = this.Items[i].Clone();
                    items[i].Props = items[i].Props.With(over.Key, over.Value);
                }
            }

            result.Add(new InsertOp(this.Path, this.At, items));
            over.Meet(this, specs, result);
        }
    }
}
