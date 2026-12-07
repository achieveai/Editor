namespace Editor.Control.Dom
{
    using System.Web.Html;

    /// <summary>A place in the DOM, as a selection names it: a node and an offset into it.</summary>
    public sealed class DomPoint
    {
        public readonly Node Node;
        public readonly int Offset;

        public DomPoint(Node node, int offset)
        {
            this.Node = node;
            this.Offset = offset;
        }
    }
}
