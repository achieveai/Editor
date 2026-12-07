namespace Editor.Control.Dom
{
    using System.Runtime.CompilerServices;
    using System.Web.Html;
    using Editor.Core.Formats;

    /// <summary>
    /// HTML parsed by the browser's DOMParser, as the markup tree Core reads. The parsed document
    /// is not the page's: its scripts never run.
    /// </summary>
    public sealed class DomMarkup : IMarkupNode
    {
        // One DOM node per wrapper, never a list of DOM nodes (NScript #165).
        private readonly Node node;

        private DomMarkup(Node node)
        {
            this.node = node;
        }

        public string Name { get { return this.node.NodeName.ToLowerCase(); } }

        public string Text { get { return this.node.NodeType == ElementType.Text ? this.node.NodeValue : null; } }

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

        [Script(@"return new @:DOMParser().parseFromString(html, 'text/html').body;")]
        private static extern Node Body(string html);
    }
}
