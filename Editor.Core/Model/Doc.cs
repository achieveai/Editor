namespace Editor.Core.Model
{
    using System.Collections.Generic;

    /// <summary>
    /// The flows of one document. A flow exists from the first time its path is named, so a flow
    /// an object owns, such as a table cell at "b/t1/r3/c2", needs no op to create it.
    /// </summary>
    public sealed class Doc
    {
        public const string Body = "b";

        public readonly List<Flow> Flows = new List<Flow>();

        public Doc()
        {
            this.Open(Body);
        }

        /// <summary>The flow at <paramref name="path"/>. A path named for the first time gets its flow here.</summary>
        public Flow Open(string path)
        {
            for (var i = 0; i < this.Flows.Count; i++)
            {
                if (this.Flows[i].Path == path) return this.Flows[i];
            }

            var flow = new Flow(path);
            this.Flows.Add(flow);
            return flow;
        }

        public Doc Clone()
        {
            var copy = new Doc();
            copy.Flows.Clear();
            for (var i = 0; i < this.Flows.Count; i++) copy.Flows.Add(this.Flows[i].Clone());
            return copy;
        }
    }
}
