namespace Editor.Control.Dom
{
    using System.Web.Html;
    using Editor.Core.Formats;

    /// <summary>
    /// HTML parsed by the browser's DOMParser, as the markup tree Core reads. The parsed document
    /// is not the page's: its scripts never run.
    /// </summary>
    public sealed class DomMarkup : IMarkupNode
    {
        private readonly Node node;

        private DomMarkup(Node node)
        {
            this.node = node;
        }

        public string Name { get { return this.node.NodeName.ToLowerCase(); } }

        public string Text { get { return this.node.NodeType == ElementType.Text || this.node.NodeType == ElementType.Comment ? this.node.NodeValue : null; } }

        public int Count { get { return this.node.ChildNodes.Length; } }

        /// <summary>The body of <paramref name="html"/>, parsed as a text/html document.</summary>
        public static IMarkupNode Parse(string html)
        {
            return new DomMarkup(Body(html));
        }

        public string Attr(string name)
        {
            return this.node.NodeType == ElementType.Element ? this.node.GetAttribute(name) : null;
        }

        public IMarkupNode Child(int index)
        {
            return new DomMarkup(this.node.ChildNodes[index]);
        }

        private static Node Body(string html)
        {
            return new DomParser().ParseFromString(html, "text/html").Body;
        }
    }
}
