namespace Editor.Control.Dom
{
    using System;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Web.Html;

    // Typed C# views of browser APIs NScript 1.1.25 does not bind (achieveai/NScript#239). Declarations only: each
    // member compiles to the browser's own call, so the editor reaches these APIs with no hand-written JavaScript.
    // A view is reached by a plain cast, (DomElement)(object)element, which NScript emits as the value itself.

    /// <summary>The window's members the editor and its tests need: <c>getSelection()</c>, <c>navigator</c>, <c>onerror</c>.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("window")]
    public static class DomWindow
    {
        public static extern DomSelection GetSelection();

        public static extern DomNavigator Navigator { get; }

        /// <summary>The page's error handler: true from it keeps an error from the page (and from QUnit).</summary>
        public static extern Func<object, bool> Onerror { get; set; }
    }

    /// <summary>An element's members NScript lacks, or batches: these read at once.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("Element")]
    public sealed class DomElement
    {
        public extern double ClientWidth { get; }

        public extern double ScrollWidth { get; }

        /// <summary>The open shadow root, or null for none.</summary>
        public extern Element ShadowRoot { get; }

        public extern void Focus(DomFocusOptions options);

        public extern DomRect GetBoundingClientRect();

        public extern Element AttachShadow(DomShadowInit init);
    }

    /// <summary>focus()'s options.</summary>
    [JsonType]
    public sealed class DomFocusOptions
    {
        public extern bool PreventScroll { get; set; }
    }

    /// <summary>attachShadow()'s options: mode "open" or "closed".</summary>
    [JsonType]
    public sealed class DomShadowInit
    {
        public extern string Mode { get; set; }
    }

    /// <summary>An event's members NScript's ElementEvent lacks: a focus event's other element, a key's composition.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("Event")]
    public sealed class DomEvent
    {
        /// <summary>The element a focus or blur event's focus goes to, or comes from; null for none.</summary>
        public extern Element RelatedTarget { get; }

        public extern bool IsComposing { get; }
    }

    /// <summary>A canvas: toDataURL with a raw quality (NScript's GetDataUrl boxes it, and the canvas ignores a box), and toBlob.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("HTMLCanvasElement")]
    public sealed class DomCanvas
    {
        public extern string ToDataURL(string type, double quality);

        public extern void ToBlob(Action<DomBlob> done, string type);
    }

    /// <summary>Calls back when an observed element's size changes.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("ResizeObserver")]
    public sealed class DomResizeObserver
    {
        public extern DomResizeObserver(Action changed);

        public extern void Observe(Element element);

        public extern void Disconnect();
    }

    /// <summary>Parses markup into an inert document: nothing in it loads or runs.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("DOMParser")]
    public sealed class DomParser
    {
        public extern DomParser();

        public extern Document ParseFromString(string markup, string type);
    }

    [ImportedType, IgnoreNamespace, ScriptName("Navigator")]
    public sealed class DomNavigator
    {
        /// <summary>The async clipboard; undefined outside a secure context.</summary>
        public extern DomClipboard Clipboard { get; }
    }

    /// <summary>The async clipboard's read(), which NScript's Clipboard lacks (it reads plain text only).</summary>
    [ImportedType, IgnoreNamespace, ScriptName("Clipboard")]
    public sealed class DomClipboard
    {
        /// <summary>The clipboard's items; rejects when the person refuses.</summary>
        public extern Task<NativeArray<DomClipboardItem>> Read();
    }

    [ImportedType, IgnoreNamespace, ScriptName("ClipboardItem")]
    public sealed class DomClipboardItem
    {
        /// <summary>The types the item holds, such as "text/html".</summary>
        public extern NativeArray<string> Types { get; }

        /// <summary>The item's data of a type it holds. ClipboardItem.getType: GetType is object's.</summary>
        [ScriptName("getType")]
        public extern Task<DomBlob> Data(string type);
    }

    [ImportedType, IgnoreNamespace, ScriptName("Blob")]
    public sealed class DomBlob
    {
        public extern Task<string> Text();
    }
}
