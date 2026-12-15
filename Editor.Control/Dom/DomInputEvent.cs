namespace Editor.Control.Dom
{
    using System.Runtime.CompilerServices;

    /// <summary>The browser's InputEvent, as "beforeinput" and "input" carry it.</summary>
    [IgnoreNamespace, ScriptName("InputEvent")]
    public sealed class DomInputEvent
    {
        public extern string InputType
        { get; }

        /// <summary>The text an insert carries. Null for a delete, a paste or a new paragraph.</summary>
        public extern string Data
        { get; }

        /// <summary>True for an event inside a composition, as an IME's keys are.</summary>
        public extern bool IsComposing
        { get; }
    }

    /// <summary>The browser's MouseEvent, as "click" carries it.</summary>
    [IgnoreNamespace, ScriptName("MouseEvent")]
    public sealed class DomMouseEvent
    {
        /// <summary>The click count: 0 for a click a key made (Enter or Space on a button), 1 or more for a press.</summary>
        public extern int Detail
        { get; }
    }
}
