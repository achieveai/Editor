namespace Editor.Control.Dom
{
    using System.Runtime.CompilerServices;
    using System.Web.Html;

    /// <summary>The browser's Selection. NScript's own Selection class has no members.</summary>
    [IgnoreNamespace, ScriptName("Selection")]
    public sealed class DomSelection
    {
        public extern Node AnchorNode
        { get; }

        public extern int AnchorOffset
        { get; }

        public extern Node FocusNode
        { get; }

        public extern int FocusOffset
        { get; }

        public extern void SetBaseAndExtent(Node anchorNode, int anchorOffset, Node focusNode, int focusOffset);
    }
}
