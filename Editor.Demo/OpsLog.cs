namespace Editor.Demo
{
    using System;
    using System.Web.Html;
    using Editor.Core.Sync;

    /// <summary>
    /// The live log on the page: one line for each batch a seat sends, each batch the authority
    /// commits, and each time a seat leaves or rejoins the wire. A commit line shows the text of
    /// the document, so the log stays on the page and goes to no server log.
    /// </summary>
    internal sealed class OpsLog
    {
        /// <summary>Marks a batch that was made on an older version and made current before it was committed.</summary>
        private const string MadeCurrent = " ↻";

        private readonly Element list;

        public OpsLog(Element parent)
        {
            this.list = Html.Add(parent, "ol", "ops-log", null);
        }

        public void Clear()
        {
            this.list.ClearChildren();
        }

        /// <summary>The batch as committed: its base and its version, then its ops with their text.</summary>
        public void AddCommit(Batch batch, int version)
        {
            var ops = "";
            for (var i = 0; i < batch.Ops.Length; i++) ops += (i == 0 ? "" : "; ") + batch.Ops[i].Describe();

            var late = batch.BaseVersion + 1 == version ? "" : MadeCurrent;
            this.Add(batch.Seat, "commit", batch.Id + " | " + batch.BaseVersion.ToString() + "→" + version.ToString() + late + " | " + ops);
        }

        public void Add(string seat, string kind, string what)
        {
            // The time of day in UTC, to the millisecond.
            var time = DateTime.Now.ToISOString().Substring(11, 12);
            Html.Add(this.list, "li", "ops-log-line", time + " | " + seat + " | " + kind + " | " + what);
        }
    }
}
