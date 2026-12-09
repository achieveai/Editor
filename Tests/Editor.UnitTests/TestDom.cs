namespace Editor.UnitTests
{
    using System.Runtime.CompilerServices;
    using System.Web.Html;

    /// <summary>What a test asks of the browser that NScript's DOM bindings lack.</summary>
    public static class TestDom
    {
        /// <summary>
        /// Sends an InputEvent to an element, as the browser does around a key. True when a
        /// listener stopped it, so the browser would not act.
        /// </summary>
        [Script(@"return !target.dispatchEvent(new @:InputEvent(type, { inputType: inputType, data: data, bubbles: true, cancelable: true }));")]
        public static extern bool Fire(Element target, string type, string inputType, string data);

        /// <summary>Sends a mouse press to an element, as the browser does. True when a listener stopped it.</summary>
        [Script(@"return !target.dispatchEvent(new @:MouseEvent('mousedown', { bubbles: true, cancelable: true }));")]
        public static extern bool Press(Element target);

        /// <summary>Sends a click to an element, as the browser does after a press and its release.</summary>
        [Script(@"target.dispatchEvent(new @:MouseEvent('click', { bubbles: true, cancelable: true }));")]
        public static extern void Click(Element target);

        /// <summary>Sends a keydown of <paramref name="key"/>, with Shift when asked. True when a listener stopped it.</summary>
        [Script(@"return !target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, shiftKey: shift, bubbles: true, cancelable: true }));")]
        public static extern bool Key(Element target, string key, bool shift);

        /// <summary>Sends a keydown of <paramref name="key"/> with Ctrl, and Shift when asked. True when a listener stopped it.</summary>
        [Script(@"return !target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, ctrlKey: true, shiftKey: shift, bubbles: true, cancelable: true }));")]
        public static extern bool Ctrl(Element target, string key, bool shift);

        /// <summary>Puts the browser's caret at a point and tells the page now, as a click does a moment later.</summary>
        [Script(@"@:window.getSelection().setBaseAndExtent(node, offset, node, offset); @:document.dispatchEvent(new @:Event('selectionchange'));")]
        public static extern void Caret(Node node, int offset);

        /// <summary>Puts the browser's caret at a point and tells the page nothing yet, as a click does before its selectionchange.</summary>
        [Script(@"@:window.getSelection().setBaseAndExtent(node, offset, node, offset);")]
        public static extern void Move(Node node, int offset);

        /// <summary>Sets the browser's selection from one point to another and tells the page nothing yet, as a drag or Shift+click does before its selectionchange.</summary>
        [Script(@"@:window.getSelection().setBaseAndExtent(anchor, anchorOffset, focus, focusOffset);")]
        public static extern void Span(Node anchor, int anchorOffset, Node focus, int focusOffset);

        /// <summary>Tells the page of a selectionchange without moving anything, as the browser does after the editor shows a selection.</summary>
        [Script(@"@:document.dispatchEvent(new @:Event('selectionchange'));")]
        public static extern void SelectionChange();

        /// <summary>The node name of the last child of an element's open shadow root, or "" without one.</summary>
        [Script(@"var root = host.shadowRoot; return root && root.lastChild ? root.lastChild.nodeName : '';")]
        public static extern string ShadowLast(Element host);

        /// <summary>The text of an element's open shadow root, or "" without one.</summary>
        [Script(@"var root = host.shadowRoot; return root ? root.textContent : '';")]
        public static extern string ShadowText(Element host);

        /// <summary>
        /// Sends a "copy" or "cut" ClipboardEvent with a clipboard of its own, as Ctrl+C and Ctrl+X
        /// do; the desktop clipboard is not touched. Gives "stopped" or "native" (a listener left
        /// it to the browser), then what the event's clipboard holds as html and as plain text,
        /// joined by "|".
        /// </summary>
        [Script(@"var e = new @:ClipboardEvent(type, { clipboardData: new @:DataTransfer(), bubbles: true, cancelable: true }); var kept = target.dispatchEvent(e); return (kept ? 'native' : 'stopped') + '|' + e.clipboardData.getData('text/html') + '|' + e.clipboardData.getData('text/plain');")]
        public static extern string Clip(Element target, string type);

        /// <summary>Sends a "paste" ClipboardEvent whose clipboard holds this plain text. True when a listener stopped it.</summary>
        [Script(@"var data = new @:DataTransfer(); data.setData('text/plain', text); return !target.dispatchEvent(new @:ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));")]
        public static extern bool Paste(Element target, string text);

        /// <summary>Sends a "paste" ClipboardEvent whose clipboard holds this html and this plain text, as a copy from the editor leaves it. True when a listener stopped it.</summary>
        [Script(@"var data = new @:DataTransfer(); data.setData('text/html', html); data.setData('text/plain', text); return !target.dispatchEvent(new @:ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));")]
        public static extern bool PasteHtml(Element target, string html, string text);

        /// <summary>Sends the "input" an IME's provisional text makes: insertCompositionText, inside a composition.</summary>
        [Script(@"target.dispatchEvent(new @:InputEvent('input', { inputType: 'insertCompositionText', data: data, isComposing: true, bubbles: true }));")]
        public static extern void ComposingInput(Element target, string data);

        /// <summary>
        /// Presses an arrow key as the browser plays it: the keydown goes through the page's
        /// handlers, and unless one stopped it the caret lands at the point given, where the
        /// browser puts it, then the page hears the selectionchange. The landing is given, not
        /// computed: a synthetic keydown moves nothing, and Selection.modify does not step over a
        /// contenteditable=false island in headless Chromium. True when a listener stopped the key.
        /// </summary>
        [Script(@"var kept = target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, bubbles: true, cancelable: true })); if (kept) @:window.getSelection().setBaseAndExtent(node, offset, node, offset); @:document.dispatchEvent(new @:Event('selectionchange')); return !kept;")]
        public static extern bool Arrow(Element target, string key, Node node, int offset);

        /// <summary>
        /// Presses an arrow key as <see cref="Arrow"/> does, but the page hears no selectionchange yet: the next key
        /// comes first, as input can run ahead of that task. True when a listener stopped the key.
        /// </summary>
        [Script(@"var kept = target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, bubbles: true, cancelable: true })); if (kept) @:window.getSelection().setBaseAndExtent(node, offset, node, offset); return !kept;")]
        public static extern bool ArrowLate(Element target, string key, Node node, int offset);

        /// <summary>Sends a keydown with Ctrl held, as Ctrl+Z. True when a listener stopped it.</summary>
        [Script(@"return !target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, ctrlKey: true, bubbles: true, cancelable: true }));")]
        public static extern bool KeyCtrl(Element target, string key);

        /// <summary>Sends a keydown with Alt held, as Alt+F10. True when a listener stopped it.</summary>
        [Script(@"return !target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, altKey: true, bubbles: true, cancelable: true }));")]
        public static extern bool KeyAlt(Element target, string key);

        /// <summary>Sends a PointerEvent of the main button, pointer 1, at a point of the window.</summary>
        [Script(@"target.dispatchEvent(new @:PointerEvent(type, { pointerId: 1, button: 0, clientX: x, clientY: y, bubbles: true, cancelable: true }));")]
        public static extern void Pointer(Element target, string type, double x, double y);

        /// <summary>Sends a CompositionEvent, as "compositionstart" or "compositionend" of an IME.</summary>
        [Script(@"target.dispatchEvent(new @:CompositionEvent(type, { data: data, bubbles: true }));")]
        public static extern void Compose(Element target, string type, string data);

        /// <summary>
        /// Sends a CompositionEvent as <see cref="Compose"/> does, but an error a listener throws is
        /// heard, not reported to the page (QUnit would fail the test on it): gives its message, or "".
        /// </summary>
        [Script(@"var was = @:window.onerror; var heard = ''; @:window.onerror = function (message) { heard = '' + message; return true; }; target.dispatchEvent(new @:CompositionEvent(type, { data: data, bubbles: true })); @:window.onerror = was; return heard;")]
        public static extern string ComposeQuiet(Element target, string type, string data);

        /// <summary>Sends a blur, as the browser does when the element loses the focus.</summary>
        [Script(@"target.dispatchEvent(new @:FocusEvent('blur'));")]
        public static extern void Blur(Element target);

        /// <summary>
        /// Sends a keydown of <paramref name="key"/>, inside an IME composition when asked
        /// (isComposing), and listens on the document meanwhile. Gives "stopped" or "native" (a
        /// listener stopped it, or not), then "|", then "bubbled" when it reached the document or
        /// "kept" when a listener kept it from there.
        /// </summary>
        [Script(@"var heard = false; var hear = function () { heard = true; }; @:document.addEventListener('keydown', hear); var kept = target.dispatchEvent(new @:KeyboardEvent('keydown', { key: key, isComposing: composing, bubbles: true, cancelable: true })); @:document.removeEventListener('keydown', hear); return (kept ? 'native' : 'stopped') + '|' + (heard ? 'bubbled' : 'kept');")]
        public static extern string KeyHeard(Element target, string key, bool composing);

        /// <summary>Sends a MouseEvent, as "dblclick".</summary>
        [Script(@"target.dispatchEvent(new @:MouseEvent(type, { bubbles: true, cancelable: true }));")]
        public static extern void Mouse(Element target, string type);
    }
}
