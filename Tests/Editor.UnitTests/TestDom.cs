namespace Editor.UnitTests
{
    using System;
    using System.Web.Html;
    using System.Web.Html.Graphics;
    using Editor.Control.Dom;

    /// <summary>What a test asks of the browser that NScript's DOM bindings lack, through the typed views of <c>Editor.Control.Dom</c>.</summary>
    public static class TestDom
    {
        /// <summary>
        /// Sends an InputEvent to an element, as the browser does around a key. True when a
        /// listener stopped it, so the browser would not act.
        /// </summary>
        public static bool Fire(Element target, string type, string inputType, string data)
        {
            return !Send(target, new DomNewInputEvent(type, new DomEventInit { InputType = inputType, Data = data, Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a mouse press to an element, as the browser does. True when a listener stopped it.</summary>
        public static bool Press(Element target)
        {
            return !Send(target, new DomNewMouseEvent("mousedown", new DomEventInit { Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a click to an element, as the browser does after a press and its release.</summary>
        public static void Click(Element target)
        {
            Send(target, new DomNewMouseEvent("click", new DomEventInit { Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a keydown of <paramref name="key"/>, with Shift when asked. True when a listener stopped it.</summary>
        public static bool Key(Element target, string key, bool shift)
        {
            return !Send(target, new DomNewKeyEvent("keydown", new DomEventInit { Key = key, ShiftKey = shift, Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a keydown of <paramref name="key"/> with Ctrl, and Shift when asked. True when a listener stopped it.</summary>
        public static bool Ctrl(Element target, string key, bool shift)
        {
            return !Send(target, new DomNewKeyEvent("keydown", new DomEventInit { Key = key, CtrlKey = true, ShiftKey = shift, Bubbles = true, Cancelable = true }));
        }

        /// <summary>Puts the browser's caret at a point and tells the page now, as a click does a moment later.</summary>
        public static void Caret(Node node, int offset)
        {
            Move(node, offset);
            SelectionChange();
        }

        /// <summary>Puts the browser's caret at a point and tells the page nothing yet, as a click does before its selectionchange.</summary>
        public static void Move(Node node, int offset)
        {
            DomWindow.GetSelection().SetBaseAndExtent(node, offset, node, offset);
        }

        /// <summary>Sets the browser's selection from one point to another and tells the page nothing yet, as a drag or Shift+click does before its selectionchange.</summary>
        public static void Span(Node anchor, int anchorOffset, Node focus, int focusOffset)
        {
            DomWindow.GetSelection().SetBaseAndExtent(anchor, anchorOffset, focus, focusOffset);
        }

        /// <summary>Tells the page of a selectionchange without moving anything, as the browser does after the editor shows a selection.</summary>
        public static void SelectionChange()
        {
            Send(Window.Instance.Document, new DomNewEvent("selectionchange"));
        }

        /// <summary>The node name of the last child of an element's open shadow root, or "" without one.</summary>
        public static string ShadowLast(Element host)
        {
            var root = ((DomElement)(object)host).ShadowRoot;
            return root != null && root.LastChild != null ? root.LastChild.NodeName : "";
        }

        /// <summary>The text of an element's open shadow root, or "" without one.</summary>
        public static string ShadowText(Element host)
        {
            var root = ((DomElement)(object)host).ShadowRoot;
            return root != null ? root.TextContent : "";
        }

        /// <summary>
        /// Sends a "copy" or "cut" ClipboardEvent with a clipboard of its own, as Ctrl+C and Ctrl+X
        /// do; the desktop clipboard is not touched. Gives "stopped" or "native" (a listener left
        /// it to the browser), then what the event's clipboard holds as html and as plain text,
        /// joined by "|".
        /// </summary>
        public static string Clip(Element target, string type)
        {
            var e = new DomNewClipboardEvent(type, new DomEventInit { ClipboardData = new DomDataTransfer(), Bubbles = true, Cancelable = true });
            var kept = Send(target, e);
            return (kept ? "native" : "stopped") + "|" + e.ClipboardData.GetData("text/html") + "|" + e.ClipboardData.GetData("text/plain");
        }

        /// <summary>Sends a "paste" ClipboardEvent whose clipboard holds this plain text. True when a listener stopped it.</summary>
        public static bool Paste(Element target, string text)
        {
            var data = new DomDataTransfer();
            data.SetData("text/plain", text);
            return !SendPaste(target, data);
        }

        /// <summary>Sends a "paste" ClipboardEvent whose clipboard holds this html and this plain text, as a copy from the editor leaves it. True when a listener stopped it.</summary>
        public static bool PasteHtml(Element target, string html, string text)
        {
            var data = new DomDataTransfer();
            data.SetData("text/html", html);
            data.SetData("text/plain", text);
            return !SendPaste(target, data);
        }

        /// <summary>Sends a "paste" ClipboardEvent whose clipboard holds this picture file, and this html when it is not null. True when a listener stopped it.</summary>
        public static bool PastePicture(Element target, File file, string html)
        {
            var data = new DomDataTransfer();
            data.Items.Add(file);
            if (html != null) data.SetData("text/html", html);
            return !SendPaste(target, data);
        }

        /// <summary>The canvas as a PNG file of this name, given to done.</summary>
        public static void PngFile(CanvasElement canvas, string name, Action<File> done)
        {
            ((DomCanvas)(object)canvas).ToBlob(blob => done(MakeFile(blob, name, "image/png")), "image/png");
        }

        /// <summary>A file of this name and type whose bytes are this text, such as a .png that is no picture.</summary>
        public static File TextFile(string name, string type, string text)
        {
            return MakeFile(text, name, type);
        }

        /// <summary>The bytes of a w by h picture, four to a pixel (red, green, blue, alpha); write them, then draw them with <see cref="Draw"/>.</summary>
        public static object Pixels(CanvasElement canvas)
        {
            return ((CanvasContext2D)canvas.GetContext("2d")).CreateImageData(canvas.Width, canvas.Height);
        }

        public static NativeArray<int> Bytes(object pixels)
        {
            return ((ImageData)pixels).Data.ToSpecific<int>();
        }

        public static void Draw(CanvasElement canvas, object pixels)
        {
            ((CanvasContext2D)canvas.GetContext("2d")).PutImageData((ImageData)pixels, 0, 0);
        }

        /// <summary>Sends the "input" an IME's provisional text makes: insertCompositionText, inside a composition.</summary>
        public static void ComposingInput(Element target, string data)
        {
            Send(target, new DomNewInputEvent("input", new DomEventInit { InputType = "insertCompositionText", Data = data, IsComposing = true, Bubbles = true }));
        }

        /// <summary>
        /// Presses an arrow key as the browser plays it: the keydown goes through the page's
        /// handlers, and unless one stopped it the caret lands at the point given, where the
        /// browser puts it, then the page hears the selectionchange. The landing is given, not
        /// computed: a synthetic keydown moves nothing, and Selection.modify does not step over a
        /// contenteditable=false island in headless Chromium. True when a listener stopped the key.
        /// </summary>
        public static bool Arrow(Element target, string key, Node node, int offset)
        {
            var stopped = ArrowLate(target, key, node, offset);
            SelectionChange();
            return stopped;
        }

        /// <summary>
        /// Presses an arrow key as <see cref="Arrow"/> does, but the page hears no selectionchange yet: the next key
        /// comes first, as input can run ahead of that task. True when a listener stopped the key.
        /// </summary>
        public static bool ArrowLate(Element target, string key, Node node, int offset)
        {
            var kept = Send(target, new DomNewKeyEvent("keydown", new DomEventInit { Key = key, Bubbles = true, Cancelable = true }));
            if (kept) Move(node, offset);
            return !kept;
        }

        /// <summary>Sends a keydown with Ctrl held, as Ctrl+Z. True when a listener stopped it.</summary>
        public static bool KeyCtrl(Element target, string key)
        {
            return !Send(target, new DomNewKeyEvent("keydown", new DomEventInit { Key = key, CtrlKey = true, Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a keydown with Alt held, as Alt+F10. True when a listener stopped it.</summary>
        public static bool KeyAlt(Element target, string key)
        {
            return !Send(target, new DomNewKeyEvent("keydown", new DomEventInit { Key = key, AltKey = true, Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a PointerEvent of the main button, pointer 1, at a point of the window.</summary>
        public static void Pointer(Element target, string type, double x, double y)
        {
            Send(target, new DomNewPointerEvent(type, new DomEventInit { PointerId = 1, Button = 0, ClientX = x, ClientY = y, Bubbles = true, Cancelable = true }));
        }

        /// <summary>Sends a CompositionEvent, as "compositionstart" or "compositionend" of an IME.</summary>
        public static void Compose(Element target, string type, string data)
        {
            Send(target, new DomNewCompositionEvent(type, new DomEventInit { Data = data, Bubbles = true }));
        }

        /// <summary>
        /// Sends a CompositionEvent as <see cref="Compose"/> does, but an error a listener throws is
        /// heard, not reported to the page (QUnit would fail the test on it): gives its message, or "".
        /// </summary>
        public static string ComposeQuiet(Element target, string type, string data)
        {
            var was = DomWindow.Onerror;
            var heard = "";
            DomWindow.Onerror = message =>
            {
                heard = "" + message;
                return true;
            };
            Compose(target, type, data);
            DomWindow.Onerror = was;
            return heard;
        }

        /// <summary>Sends a blur, as the browser does when the element loses the focus.</summary>
        public static void Blur(Element target)
        {
            Send(target, new DomNewFocusEvent("blur"));
        }

        /// <summary>
        /// Sends a keydown of <paramref name="key"/>, inside an IME composition when asked
        /// (isComposing), and listens on the document meanwhile. Gives "stopped" or "native" (a
        /// listener stopped it, or not), then "|", then "bubbled" when it reached the document or
        /// "kept" when a listener kept it from there.
        /// </summary>
        public static string KeyHeard(Element target, string key, bool composing)
        {
            var heard = false;
            Action<object> hear = evt => heard = true;
            var document = (DomEventTarget)(object)Window.Instance.Document;
            document.AddEventListener("keydown", hear);
            var kept = Send(target, new DomNewKeyEvent("keydown", new DomEventInit { Key = key, IsComposing = composing, Bubbles = true, Cancelable = true }));
            document.RemoveEventListener("keydown", hear);
            return (kept ? "native" : "stopped") + "|" + (heard ? "bubbled" : "kept");
        }

        /// <summary>Sends a MouseEvent, as "dblclick".</summary>
        public static void Mouse(Element target, string type)
        {
            Send(target, new DomNewMouseEvent(type, new DomEventInit { Bubbles = true, Cancelable = true }));
        }

        // Dispatches the event at the target: false when a listener stopped it (preventDefault).
        private static bool Send(object target, object evt)
        {
            return ((DomEventTarget)target).DispatchEvent(evt);
        }

        private static bool SendPaste(Element target, DomDataTransfer data)
        {
            return Send(target, new DomNewClipboardEvent("paste", new DomEventInit { ClipboardData = data, Bubbles = true, Cancelable = true }));
        }

        // A File of these parts (a Blob or a string), as the browser's File constructor makes one.
        private static File MakeFile(object part, string name, string type)
        {
            var parts = new NativeArray(0);
            parts.Push(part);
            return (File)(object)new DomFile(parts, name, new DomFileInit { Type = type });
        }
    }
}
