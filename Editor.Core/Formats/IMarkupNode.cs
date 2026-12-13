namespace Editor.Core.Formats
{
    /// <summary>
    /// One node of parsed HTML, with no DOM type: Core has no parser, so the host gives it one
    /// (the browser's DOMParser in the page, a library in tests).
    /// </summary>
    public interface IMarkupNode
    {
        /// <summary>The tag in lower case, or "#text" for text and "#comment" for a comment.</summary>
        string Name { get; }

        /// <summary>The text of a "#text" or "#comment" node (Word hides its equations' OMML in a comment). Null for an element.</summary>
        string Text { get; }

        int Count { get; }

        /// <summary>The value of an element's attribute; null when it has none, and on any other node.</summary>
        string Attr(string name);

        IMarkupNode Child(int index);
    }
}
