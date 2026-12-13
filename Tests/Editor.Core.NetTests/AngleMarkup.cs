namespace Editor.Core.NetTests
{
    using AngleSharp.Dom;
    using AngleSharp.Html.Parser;
    using Editor.Core.Formats;

    /// <summary>
    /// HTML parsed by AngleSharp, as the markup tree Core reads: the .NET twin of the page's
    /// DomMarkup. AngleSharp follows the HTML5 tree builder, as DOMParser does. Tests only.
    /// </summary>
    internal sealed class AngleMarkup : IMarkupNode
    {
        private static readonly HtmlParser Parser = new HtmlParser();

        private readonly INode node;

        private AngleMarkup(INode node)
        {
            this.node = node;
        }

        public string Name => this.node.NodeName.ToLowerInvariant();

        public string Text => this.node.NodeType == NodeType.Text || this.node.NodeType == NodeType.Comment ? this.node.TextContent : null;

        public int Count => this.node.ChildNodes.Length;

        /// <summary>The body of <paramref name="html"/>, parsed as a text/html document.</summary>
        public static IMarkupNode Parse(string html)
        {
            return new AngleMarkup(Parser.ParseDocument(html).Body);
        }

        public string Attr(string name)
        {
            return this.node is IElement element ? element.GetAttribute(name) : null;
        }

        public IMarkupNode Child(int index)
        {
            return new AngleMarkup(this.node.ChildNodes[index]);
        }
    }
}
