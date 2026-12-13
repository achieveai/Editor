namespace Editor.Control
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;

    /// <summary>
    /// The toolbar's one open menu: a list of buttons under the button that opened it. A press keeps the
    /// editor's selection, as on the toolbar. An item runs and closes the menu; Escape, a press outside or
    /// opening another closes it. Opened from the keyboard, the first item takes the focus; Up, Down, Home
    /// and End move it, and Escape gives it back to the opener.
    /// </summary>
    internal sealed class ToolbarMenu
    {
        private readonly EditorControl editor;
        private readonly List<Element> items = new List<Element>();
        private readonly List<Action> actions = new List<Action>();
        private readonly Action<Element, ElementEvent> press;
        private readonly Action<Element, ElementEvent> click;
        private readonly Action<Element, ElementEvent> key;
        private readonly Action<ElementEvent> outside;
        private Element menu;
        private Element opener;

        public ToolbarMenu(EditorControl editor)
        {
            this.editor = editor;
            this.press = (element, evt) => evt.PreventDefault();
            this.click = this.OnClick;
            this.key = this.OnKey;
            this.outside = this.OnOutside;
        }

        /// <summary>
        /// Items per row, for a grid (the table picker): Left and Right then move one item, Up and Down one row.
        /// <see cref="Start"/> sets it back to 1, a list.
        /// </summary>
        public int Columns = 1;

        /// <summary>The button whose menu is open; null when none is.</summary>
        public Element Opener { get { return this.opener; } }

        /// <summary>Starts a menu for this opener, closing any other; add items, then <see cref="Show"/> it.</summary>
        public Element Start(Element opener, string test, string kind)
        {
            this.Close(false);
            this.Columns = 1;
            this.opener = opener;
            this.menu = Window.Instance.Document.CreateElement("div");
            this.menu.SetAttribute("data-test", test);
            this.menu.SetAttribute("role", "menu");
            this.menu.ClassName = "ed-menu " + kind;
            this.menu.Bind("keydown", this.key);
            return this.menu;
        }

        /// <summary>An item that runs action, under parent (the menu, or a part of it).</summary>
        public Element Item(Element parent, string test, Action action)
        {
            var item = Window.Instance.Document.CreateElement("button");
            item.SetAttribute("type", "button");
            item.SetAttribute("role", "menuitem");
            item.SetAttribute("data-test", test);
            item.ClassName = "ed-menu-item";
            item.Bind("mousedown", this.press);
            item.Bind("click", this.click);
            parent.AppendChild(item);
            this.items.Add(item);
            this.actions.Add(action);
            return item;
        }

        /// <summary>Shows the menu under its opener, inside the window.</summary>
        public void Show()
        {
            var focused = Window.Instance.Document.ActiveElement == this.opener;
            Window.Instance.Document.Body.AppendChild(this.menu);
            this.opener.SetAttribute("aria-expanded", "true");
            var at = DomShims.Rect(this.opener);
            var width = DomShims.Rect(this.menu).Width;
            var left = Math.Max(4, Math.Min(at.Left, DomShims.ViewWidth() - width - 4));
            this.menu.Style.SetProperty("left", left + "px");
            this.menu.Style.SetProperty("top", (at.Bottom + 2) + "px");
            Window.Instance.Document.AddEventListener("mousedown", this.outside);
            if (focused && this.items.Count > 0) this.items[0].Focus();
        }

        /// <summary>Closes the open menu; the focus, if it was in the menu, goes to the editor or, from a key, the opener.</summary>
        public void Close(bool toOpener)
        {
            if (this.menu == null) return;
            var inside = this.menu.Contains(Window.Instance.Document.ActiveElement);
            for (var i = 0; i < this.items.Count; i++)
            {
                this.items[i].UnBind("mousedown", this.press);
                this.items[i].UnBind("click", this.click);
            }

            this.menu.UnBind("keydown", this.key);
            Window.Instance.Document.RemoveEventListener("mousedown", this.outside);
            if (this.menu.ParentNode != null) this.menu.ParentNode.RemoveChild(this.menu);
            this.opener.SetAttribute("aria-expanded", "false");
            var opener = this.opener;
            this.menu = null;
            this.opener = null;
            this.items.Clear();
            this.actions.Clear();
            if (!inside) return;
            if (toOpener) opener.Focus();
            else this.editor.Focus();
        }

        private void OnClick(Element element, ElementEvent evt)
        {
            var at = this.items.IndexOf(element);
            if (at < 0) return;
            var action = this.actions[at];
            action();
            this.Close(false);
        }

        private void OnOutside(ElementEvent evt)
        {
            var target = (Element)evt.Target;
            if (this.menu == null || this.menu.Contains(target) || this.opener.Contains(target)) return;
            this.Close(false);
        }

        private void OnKey(Element element, ElementEvent evt)
        {
            var key = evt.Key;
            if (key == "Escape")
            {
                evt.PreventDefault();
                evt.StopPropagation();
                this.Close(true);
                return;
            }

            var at = this.items.IndexOf(Window.Instance.Document.ActiveElement);
            var grid = this.Columns > 1;
            var moves = key == "ArrowDown" || key == "ArrowUp" || key == "Home" || key == "End" || (grid && (key == "ArrowLeft" || key == "ArrowRight"));
            if (!moves || this.items.Count == 0) return;
            var next = key == "ArrowDown" ? at + this.Columns : key == "ArrowUp" ? at - this.Columns : key == "ArrowRight" ? at + 1 : key == "ArrowLeft" ? at - 1 : key == "Home" ? 0 : this.items.Count - 1;
            if (at < 0) next = 0;
            evt.PreventDefault();
            this.items[(next + this.items.Count) % this.items.Count].Focus();
        }
    }
}
