namespace Editor.Control.Dom
{
    using System.Runtime.CompilerServices;

    /// <summary>The browser's DOMRect, as <see cref="DomShims.Rect"/> gives it: viewport pixels.</summary>
    [IgnoreNamespace, ScriptName("DOMRect")]
    public sealed class DomRect
    {
        public extern double Left
        { get; }

        public extern double Top
        { get; }

        public extern double Right
        { get; }

        public extern double Bottom
        { get; }

        public extern double Width
        { get; }

        public extern double Height
        { get; }
    }
}
