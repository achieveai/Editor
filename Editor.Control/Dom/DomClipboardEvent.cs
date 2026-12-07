namespace Editor.Control.Dom
{
    using System.Runtime.CompilerServices;
    using System.Web.Html;

    /// <summary>The browser's ClipboardEvent, as "paste", "copy" and "cut" carry it. NScript has none (achieveai/NScript#171).</summary>
    [IgnoreNamespace, ScriptName("ClipboardEvent")]
    public sealed class DomClipboardEvent
    {
        public extern DataTransfer ClipboardData
        { get; }
    }
}
