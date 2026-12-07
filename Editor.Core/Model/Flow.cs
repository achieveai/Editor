namespace Editor.Core.Model
{
    using System.Collections.Generic;

    /// <summary>
    /// A sequence of items under a path, such as "b" for the body. Born with one break, which
    /// nobody inserts, so a paragraph property always has a home.
    /// </summary>
    public sealed class Flow
    {
        public readonly string Path;
        public readonly List<Item> Items = new List<Item>();

        public Flow(string path)
        {
            this.Path = path;
            this.Items.Add(Item.OfBreak(Props.Empty));
        }

        public Flow Clone()
        {
            var copy = new Flow(this.Path);
            copy.Items.Clear();
            for (var i = 0; i < this.Items.Count; i++) copy.Items.Add(this.Items[i].Clone());
            return copy;
        }
    }
}
