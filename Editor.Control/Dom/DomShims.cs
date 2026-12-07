namespace Editor.Control.Dom
{
    using System;
    using System.Runtime.CompilerServices;
    using System.Web.Html;

    /// <summary>One-line shims for what NScript's DOM bindings lack.</summary>
    public static class DomShims
    {
        [Script(@"return window.getSelection();")]
        public static extern DomSelection Selection();

        [Script(@"return evt;")]
        public static extern DomInputEvent Input(ElementEvent evt);

        [Script(@"return evt;")]
        public static extern DomClipboardEvent Clipboard(ElementEvent evt);

        [Script(@"return el;")]
        public static extern DomTextArea TextArea(TextAreaElement el);

        /// <summary>Focuses the element where it is: a contenteditable focused by focus() scrolls to its caret.</summary>
        [Script(@"el.focus({ preventScroll: true });")]
        public static extern void FocusStill(Element el);

        /// <summary>The element a focus or blur event's focus goes to, or comes from; null for none.</summary>
        [Script(@"return evt.relatedTarget;")]
        public static extern Element RelatedTarget(ElementEvent evt);

        [Script(@"return el.getBoundingClientRect();")]
        public static extern DomRect Rect(Element el);

        /// <summary>True for a key pressed during an IME composition: the key is the IME's (Chromium also sends keyCode 229).</summary>
        [Script(@"return evt.isComposing || evt.keyCode === 229;")]
        public static extern bool Composing(ElementEvent evt);

        /// <summary>
        /// The first element under root that matches the selector and whose attribute holds
        /// exactly this value; null for none. The value is compared as it is, never put in a
        /// selector: a loaded document's ids are any text, and CSS.escape turns a NUL into
        /// U+FFFD, the id of another element.
        /// </summary>
        public static Element Find(Element root, string selector, string name, string value)
        {
            return Find(root, selector, name, value, null, null);
        }

        /// <summary>As <see cref="Find(Element, string, string, string)"/>, with a second attribute that must hold its value too.</summary>
        public static Element Find(Element root, string selector, string name, string value, string other, string otherValue)
        {
            if (value == null) return null;
            var found = root.QuerySelectorAll(selector);
            for (var i = 0; i < found.Length; i++)
            {
                var element = found[i].As<Element>();
                if (element.GetAttribute(name) == value && (other == null || element.GetAttribute(other) == otherValue)) return element;
            }

            return null;
        }
    }
}
