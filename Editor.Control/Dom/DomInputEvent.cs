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
}
