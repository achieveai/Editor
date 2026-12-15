namespace Editor.Control.Dom
{
    using System;
    using System.Threading;
    using System.Web.Html;
    using System.Web.Html.Graphics;

    /// <summary>What NScript's DOM bindings lack, through the typed views of <c>DomNative</c>: no JavaScript of our own.</summary>
    public static class DomShims
    {
        public static DomSelection Selection()
        {
            return DomWindow.GetSelection();
        }

        public static DomInputEvent Input(ElementEvent evt)
        {
            return (DomInputEvent)(object)evt;
        }

        /// <summary>True for a click a key made (Enter or Space on a button): a press counts at least one click.</summary>
        public static bool ByKey(ElementEvent evt)
        {
            return ((DomMouseEvent)(object)evt).Detail == 0;
        }

        public static DomClipboardEvent Clipboard(ElementEvent evt)
        {
            return (DomClipboardEvent)(object)evt;
        }

        public static DomTextArea TextArea(TextAreaElement el)
        {
            return (DomTextArea)(object)el;
        }

        /// <summary>Focuses the element where it is: a contenteditable focused by focus() scrolls to its caret.</summary>
        public static void FocusStill(Element el)
        {
            ((DomElement)(object)el).Focus(new DomFocusOptions { PreventScroll = true });
        }

        /// <summary>The element a focus or blur event's focus goes to, or comes from; null for none.</summary>
        public static Element RelatedTarget(ElementEvent evt)
        {
            return ((DomEvent)(object)evt).RelatedTarget;
        }

        /// <summary>The canvas as a data: URL of the type at the quality, a raw number: CanvasElement.GetDataUrl boxes it, and the canvas ignores a box.</summary>
        public static string DataUrl(CanvasElement el, string type, double quality)
        {
            return ((DomCanvas)(object)el).ToDataURL(type, quality);
        }

        /// <summary>The canvas's pixels, four bytes each (red, green, blue, alpha).</summary>
        public static NativeArray<int> Pixels(CanvasElement el)
        {
            return ((CanvasContext2D)el.GetContext("2d")).GetImageData(0, 0, el.Width, el.Height).Data.ToSpecific<int>();
        }

        public static DomRect Rect(Element el)
        {
            return ((DomElement)(object)el).GetBoundingClientRect();
        }

        /// <summary>True when the element's content is wider than the element, read now (NScript's own reads are batched).</summary>
        public static bool Overflows(Element el)
        {
            var element = (DomElement)(object)el;
            return element.ScrollWidth > element.ClientWidth + 1;
        }

        public static double Width(Element el)
        {
            return ((DomElement)(object)el).ClientWidth;
        }

        public static double ViewWidth()
        {
            return Window.Instance.InnerWidth;
        }

        /// <summary>Runs the browser's cut or copy, which fires that event on the focused editor; false when the browser refuses.</summary>
        public static bool Exec(string name)
        {
            return Window.Instance.Document.ExecCommand(name, false, null);
        }

        /// <summary>
        /// Reads the clipboard's html and plain text (either null when missing), then calls done; both null when
        /// the browser has no clipboard reading or the person refuses it.
        /// </summary>
        public static async void ReadClipboard(Action<string, string> done)
        {
            string html = null;
            string text = null;
            try
            {
                var items = await DomWindow.Navigator.Clipboard.Read();
                if (items.Length > 0)
                {
                    html = await ClipboardText(items[0], "text/html");
                    text = await ClipboardText(items[0], "text/plain");
                }
            }
            catch (Exception)
            {
                html = null;
                text = null;
            }

            done(html, text);
        }

        // A clipboard item's data of a type as text, or null when the item holds no such type.
        private static async Task<string> ClipboardText(DomClipboardItem item, string type)
        {
            var types = item.Types;
            for (var i = 0; i < types.Length; i++)
            {
                if (types[i] == type) return await (await item.Data(type)).Text();
            }

            return null;
        }

        /// <summary>Calls changed when the element's size changes; give what it returns to <see cref="Unobserve"/>.</summary>
        public static object ObserveSize(Element el, Action changed)
        {
            var observer = new DomResizeObserver(changed);
            observer.Observe(el);
            return observer;
        }

        public static void Unobserve(object observer)
        {
            if (observer != null) ((DomResizeObserver)observer).Disconnect();
        }

        /// <summary>True for a key pressed during an IME composition: the key is the IME's (Chromium also sends keyCode 229).</summary>
        public static bool Composing(ElementEvent evt)
        {
            return ((DomEvent)(object)evt).IsComposing || evt.KeyCode == 229;
        }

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
