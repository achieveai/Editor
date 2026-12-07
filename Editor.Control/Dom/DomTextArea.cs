namespace Editor.Control.Dom
{
    using System.Runtime.CompilerServices;

    /// <summary>The selection members of the browser's textarea, which NScript's TextAreaElement lacks.</summary>
    [IgnoreNamespace, ScriptName("HTMLTextAreaElement")]
    public sealed class DomTextArea
    {
        public extern int SelectionStart
        { get; }

        public extern int SelectionEnd
        { get; }

        public extern void SetSelectionRange(int start, int end);
    }
}
