namespace Editor.Core.Sync
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;

    /// <summary>
    /// The one place that puts every batch in one order. Each committed batch gets the next
    /// version. It has no transport: a host calls <see cref="Submit"/> and carries the two events.
    /// </summary>
    public sealed class Authority
    {
        public readonly Doc Doc;

        private readonly SpecTable specs;

        // The ops and the batch id of every version after the one it started on, as committed.
        private readonly int start;
        private readonly List<List<Op>> history = new List<List<Op>>();
        private readonly List<string> committed = new List<string>();

        public Authority(Doc doc, int version, SpecTable specs)
        {
            this.Doc = doc;
            this.start = version;
            this.Version = version;
            this.specs = specs;
        }

        public int Version { get; private set; }

        /// <summary>
        /// Asked of the document a batch would leave, after its ops applied to a copy and before any
        /// commit. False refuses the batch: it throws, as one whose ops do not apply, and changes nothing.
        /// None accepts every batch.
        /// </summary>
        public Func<Doc, bool> Accepts;

        /// <summary>
        /// A batch was committed as a version, with its ops as they were applied. For every seat
        /// but the one that sent it.
        /// </summary>
        public event Action<Batch, int> Committed;

        /// <summary>The batch with this id was committed as a version. For its sender, who already has the content.</summary>
        public event Action<string, int> Acked;

        /// <summary>
        /// Commits a batch. One made on an older version first crosses every batch committed
        /// since, as the later one. It is never refused for being late. A batch that was
        /// already committed is not committed again: its sender gets the same ack again. One whose
        /// ops do not all apply, or that <see cref="Accepts"/> refuses, throws and leaves the document and the version as they were.
        /// </summary>
        public void Submit(Batch batch)
        {
            var again = this.committed.IndexOf(batch.Id);
            if (again >= 0)
            {
                this.Ack(batch.Id, this.start + again + 1);
                return;
            }

            if (batch.BaseVersion < this.start || batch.BaseVersion > this.Version)
            {
                throw new ArgumentException("Batch " + batch.Id + " was made on version " + batch.BaseVersion.ToString() + ". The authority holds versions " + this.start.ToString() + " to " + this.Version.ToString() + ".");
            }

            var ops = new List<Op>(batch.Ops);
            for (var seen = batch.BaseVersion; seen < this.Version; seen++)
            {
                var current = new List<Op>();
                OpLists.Cross(this.history[seen - this.start], ops, current, this.specs);
                ops = current;
            }

            // Staged on a copy first: a batch one of whose ops does not apply throws there and
            // changes nothing (no op applied, no version), so sending it again cannot apply its
            // first ops twice. The authority keeps no inverses: undo is each seat's own.
            var staged = this.Doc.Clone();
            for (var i = 0; i < ops.Count; i++) ops[i].Apply(staged, this.specs, null);
            var accepts = this.Accepts;
            if (accepts != null && !accepts(staged)) throw new NotSupportedException("Batch " + batch.Id + " was not accepted.");
            for (var i = 0; i < ops.Count; i++) ops[i].Apply(this.Doc, this.specs, null);

            this.history.Add(ops);
            this.committed.Add(batch.Id);
            this.Version++;
            var version = this.Version;
            var heard = this.Committed;
            if (heard != null) heard(batch.With(ops.ToArray()), version);

            this.Ack(batch.Id, version);
        }

        private void Ack(string batchId, int version)
        {
            var acked = this.Acked;
            if (acked != null) acked(batchId, version);
        }
    }
}
