namespace Editor.Control.Dom
{
    using System;
    using System.Runtime.CompilerServices;
    using System.Web.Html;

    // Typed C# views of the browser's event constructors and what goes with them, which NScript 1.1.25 does not bind
    // (achieveai/NScript#239): an event target's listeners, a DataTransfer's items, File and window.onerror. The browser
    // tests play input with them. Declarations only: they emit no JavaScript of their own.

    /// <summary>An event constructor's options; only the ones set are passed.</summary>
    [JsonType]
    public sealed class DomEventInit
    {
        public extern bool Bubbles { get; set; }

        public extern bool Cancelable { get; set; }

        public extern string Key { get; set; }

        public extern bool ShiftKey { get; set; }

        public extern bool CtrlKey { get; set; }

        public extern bool AltKey { get; set; }

        public extern bool IsComposing { get; set; }

        public extern string InputType { get; set; }

        public extern string Data { get; set; }

        public extern DomDataTransfer ClipboardData { get; set; }

        public extern int PointerId { get; set; }

        public extern int Button { get; set; }

        public extern double ClientX { get; set; }

        public extern double ClientY { get; set; }
    }

    [ImportedType, IgnoreNamespace, ScriptName("Event")]
    public sealed class DomNewEvent
    {
        public extern DomNewEvent(string type);
    }

    [ImportedType, IgnoreNamespace, ScriptName("InputEvent")]
    public sealed class DomNewInputEvent
    {
        public extern DomNewInputEvent(string type, DomEventInit init);
    }

    [ImportedType, IgnoreNamespace, ScriptName("MouseEvent")]
    public sealed class DomNewMouseEvent
    {
        public extern DomNewMouseEvent(string type, DomEventInit init);
    }

    [ImportedType, IgnoreNamespace, ScriptName("KeyboardEvent")]
    public sealed class DomNewKeyEvent
    {
        public extern DomNewKeyEvent(string type, DomEventInit init);
    }

    [ImportedType, IgnoreNamespace, ScriptName("PointerEvent")]
    public sealed class DomNewPointerEvent
    {
        public extern DomNewPointerEvent(string type, DomEventInit init);
    }

    [ImportedType, IgnoreNamespace, ScriptName("CompositionEvent")]
    public sealed class DomNewCompositionEvent
    {
        public extern DomNewCompositionEvent(string type, DomEventInit init);
    }

    [ImportedType, IgnoreNamespace, ScriptName("FocusEvent")]
    public sealed class DomNewFocusEvent
    {
        public extern DomNewFocusEvent(string type);
    }

    [ImportedType, IgnoreNamespace, ScriptName("ClipboardEvent")]
    public sealed class DomNewClipboardEvent
    {
        public extern DomNewClipboardEvent(string type, DomEventInit init);

        public extern DomDataTransfer ClipboardData { get; }
    }

    /// <summary>An element or the document as an EventTarget: dispatchEvent takes any event, and listeners come off again.</summary>
    [ImportedType, IgnoreNamespace, ScriptName("EventTarget")]
    public sealed class DomEventTarget
    {
        /// <summary>False when a listener stopped the event (preventDefault).</summary>
        public extern bool DispatchEvent(object evt);

        public extern void AddEventListener(string type, Action<object> listener);

        public extern void RemoveEventListener(string type, Action<object> listener);
    }

    [ImportedType, IgnoreNamespace, ScriptName("DataTransfer")]
    public sealed class DomDataTransfer
    {
        public extern DomDataTransfer();

        public extern DomItemList Items { get; }

        public extern void SetData(string format, string data);

        public extern string GetData(string format);
    }

    [ImportedType, IgnoreNamespace, ScriptName("DataTransferItemList")]
    public sealed class DomItemList
    {
        public extern void Add(File file);
    }

    [ImportedType, IgnoreNamespace, ScriptName("File")]
    public sealed class DomFile
    {
        public extern DomFile(NativeArray parts, string name, DomFileInit init);
    }

    [JsonType]
    public sealed class DomFileInit
    {
        public extern string Type { get; set; }
    }
}
