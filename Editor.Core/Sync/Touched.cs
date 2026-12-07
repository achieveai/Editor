namespace Editor.Core.Sync
{
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;

    /// <summary>
    /// The items a change touched: one range per flow, as offsets once the whole change is in.
    /// The view redraws the paragraphs under it.
    /// </summary>
    public sealed class Touched
    {
        private readonly List<string> paths = new List<string>();
        private readonly List<int> starts = new List<int>();
        private readonly List<int> ends = new List<int>();

        /// <summary>Adds an op that was just applied. Call in the order the ops were applied.</summary>
        public void Add(Op op)
        {
            // The range so far moves with this op, then grows to hold it.
            var i = this.paths.IndexOf(op.Path);
            if (i >= 0)
            {
                this.starts[i] = op.MapPoint(new Pos(op.Path, this.starts[i], Bias.After)).Offset;
                this.ends[i] = op.MapPoint(new Pos(op.Path, this.ends[i], Bias.Before)).Offset;
            }

            this.Add(op.Path, op.From, op.To);
        }

        /// <summary>Grows the range of a flow to hold the items from..to.</summary>
        public void Add(string path, int from, int to)
        {
            var i = this.paths.IndexOf(path);
            if (i < 0)
            {
                this.paths.Add(path);
                this.starts.Add(from);
                this.ends.Add(to);
                return;
            }

            this.starts[i] = this.starts[i] < from ? this.starts[i] : from;
            this.ends[i] = this.ends[i] > to ? this.ends[i] : to;
        }

        public bool Has(string path) { return this.paths.IndexOf(path) >= 0; }

        /// <summary>True when the change touched a flow other than <paramref name="path"/>, such as a note's.</summary>
        public bool Beyond(string path)
        {
            for (var i = 0; i < this.paths.Count; i++) if (this.paths[i] != path) return true;
            return false;
        }

        /// <summary>True when the change touched the flow at <paramref name="path"/> or one under it, such as a table's cell.</summary>
        public bool Within(string path)
        {
            for (var i = 0; i < this.paths.Count; i++) if (this.paths[i] == path || Ordinal.IndexOf(this.paths[i], path + "/", 0) == 0) return true;
            return false;
        }

        public int From(string path) { return this.starts[this.paths.IndexOf(path)]; }

        public int To(string path) { return this.ends[this.paths.IndexOf(path)]; }
    }
}
