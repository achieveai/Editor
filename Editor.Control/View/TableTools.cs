namespace Editor.Control.View
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.Input;
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// The tools around a table, outside its island so the patch law never sees them: they float
    /// over the page (position: fixed) beside the table under the pointer, or the one with the caret.
    /// Above the table a bar per column, left of it a bar per row: a click opens that column's or
    /// row's menu (insert, delete, accept or keep a struck one, and its size: auto, fixed px, or a
    /// star share of what the fixed ones leave). Further out a + at each border between columns
    /// and between rows inserts one there, and the + at the outer edges prepend and append. A
    /// handle on each column's right border and each row's bottom border resizes it by dragging
    /// (a double-click makes it auto again); between two star ones the drag moves share from one
    /// to the other. A button in the caret's cell opens merge and split, and one at the table's
    /// corner its design (style and Word's options, TableStyle) and height. Each action is one command, one undo step.
    /// The keys reach every action but the drag (a part's menu sizes it): Alt+F10 in a cell, or
    /// on a picked table, moves the focus to the cell's button (the corner's for a picked table).
    /// Arrows go along the column lane (left to right: +, bar, +, ... +) and the row lane (top to
    /// bottom); Up and Left from the cell's button reach its column's and row's bars, Down from
    /// the column lane and Right from the row lane reach the cell's button, and Left or Up at a
    /// lane's start reach the corner. Home and End go to a lane's ends. Enter or Space runs a +
    /// or opens a menu, where Up and Down move, Enter or Space runs an item and Esc goes back to
    /// the tool that opened it; after a command the focus stays on that tool (or the one now in
    /// its place). Esc in the tools puts the caret back in its cell, or picks the table.
    /// </summary>
    public sealed class TableTools
    {
        // The lanes outside the table: the bars, then the + buttons.
        private const double Bar = 10;
        private const double Lane = 30;
        private const double Smallest = 24;

        private readonly Element surface;
        private readonly EditorView view;
        private readonly Session session;
        private readonly InputRouter router;
        private readonly Element layer;
        private readonly Element menu;
        private readonly Action<Touched> changed;
        private readonly Action<ElementEvent> moved;
        private readonly Action<ElementEvent> scrolled;
        private readonly Action<ElementEvent> selected;
        private readonly Action<ElementEvent> pressed;
        private readonly Action<Window> resized;
        private readonly Action<Element, ElementEvent> down;
        private readonly Action<Element, ElementEvent> move;
        private readonly Action<Element, ElementEvent> up;
        private readonly Action<Element, ElementEvent> cancel;
        private readonly Action<Element, ElementEvent> doubled;
        private readonly Action<Element, ElementEvent> clicked;
        private readonly Action<Element, ElementEvent> menuClicked;
        private readonly Action<Element, ElementEvent> menuKeys;
        private readonly Action<Element, ElementEvent> menuChanged;
        private readonly Action<Element, ElementEvent> hostKeys;
        private readonly Action<Element, ElementEvent> toolKeys;
        private readonly Action<ElementEvent> focused;

        // The table the tools show for, the one under the pointer, and the open menu's: its table,
        // what it is for ("col", "row", "cell" or "table") and that part's id ("row/col" for a cell).
        private string table;
        private string hover;
        private string menuTable;
        private string menuKind;
        private string menuId;

        // The look (TableStyle.Text, "" for the default) Table design's tiles and ticks show, so a change by another seat
        // redraws them (Restyle).
        private string menuLook;

        // A drag of a resize handle: its kind, part, start, and the guide line it moves.
        private string dragKind;
        private string dragId;
        private int dragPointer;
        private double dragStart;
        private double dragNow;
        private Element guide;

        // The table's borders on the page, from the last draw.
        private double[] xs;
        private double[] ys;
        private TableGrid grid;
        private bool soon;

        // The keys' mode (Alt+F10): the table whose tools hold the focus; the tool that keeps it,
        // by its key (ToolKey), lane ("col", "row", "cell" or "corner") and place in its lane; and
        // the cell Esc goes back to, with the selection it had. While one of the tools' commands
        // runs, the view may take the focus to a cell: that does not end the mode.
        private string keyTable;
        private string keyTool;
        private string keyLane;
        private int keyIndex;
        private string keyRow;
        private string keyCol;
        private Sel keySel;
        private bool running;

        /// <summary>The tools run their commands through the router, so a refusal's note is told as a key's is.</summary>
        public TableTools(Element surface, EditorView view, Session session, InputRouter router)
        {
            this.surface = surface;
            this.view = view;
            this.session = session;
            this.router = router;
            var document = Window.Instance.Document;
            this.layer = document.CreateElement("div");
            this.layer.SetAttribute("data-test", "table-tools");
            this.layer.ClassName = "ed-tt";
            this.layer.SetAttribute("role", "toolbar");
            this.layer.SetAttribute("aria-label", "Table tools (Alt+F10)");
            this.menu = document.CreateElement("div");
            this.menu.SetAttribute("data-test", "table-menu-panel");
            this.menu.SetAttribute("role", "menu");
            this.menu.ClassName = "ed-tt-menu";
            this.menu.SetAttribute("hidden", "");
            var parent = surface.ParentNode.As<Element>();
            parent.AppendChild(this.layer);
            parent.AppendChild(this.menu);

            // At once on a change: the view has redrawn (it listens first), and a click right after finds the new tools.
            this.changed = touched => this.Refresh();
            this.moved = this.OnPointerMove;
            this.scrolled = evt => this.RefreshSoon();
            this.selected = evt => this.RefreshSoon();
            this.pressed = this.OnPressAnywhere;
            this.resized = window => this.RefreshSoon();
            this.down = this.OnDown;
            this.move = this.OnMove;
            this.up = this.OnUp;
            this.cancel = this.OnCancel;
            this.doubled = this.OnDouble;
            this.clicked = this.OnClick;
            this.menuClicked = this.OnMenuClick;
            this.menuKeys = this.OnMenuKeys;
            this.menuChanged = (element, evt) => this.ApplyTyped();
            this.hostKeys = this.OnHostKeys;
            this.toolKeys = this.OnToolKeys;
            this.focused = this.OnFocusIn;

            session.Changed += this.changed;
            document.AddEventListener("pointermove", this.moved);
            document.AddEventListener("scroll", this.scrolled, true);
            document.AddEventListener("selectionchange", this.selected);
            document.AddEventListener("pointerdown", this.pressed, true);
            Window.Instance.OnResize += this.resized;
            this.layer.Bind("pointerdown", this.down);
            this.layer.Bind("pointermove", this.move);
            this.layer.Bind("pointerup", this.up);
            this.layer.Bind("pointercancel", this.cancel);
            this.layer.Bind("dblclick", this.doubled);
            this.layer.Bind("click", this.clicked);
            this.menu.Bind("click", this.menuClicked);
            this.menu.Bind("keydown", this.menuKeys);
            this.menu.Bind("change", this.menuChanged);
            surface.Bind("keydown", this.hostKeys);
            this.layer.Bind("keydown", this.toolKeys);
            document.AddEventListener("focusin", this.focused);
            this.Refresh();
        }

        public void Detach()
        {
            var document = Window.Instance.Document;
            this.EndKeys();
            this.session.Changed -= this.changed;
            document.RemoveEventListener("pointermove", this.moved);
            document.RemoveEventListener("scroll", this.scrolled, true);
            document.RemoveEventListener("selectionchange", this.selected);
            document.RemoveEventListener("pointerdown", this.pressed, true);
            Window.Instance.OnResize -= this.resized;
            this.layer.UnBind("pointerdown", this.down);
            this.layer.UnBind("pointermove", this.move);
            this.layer.UnBind("pointerup", this.up);
            this.layer.UnBind("pointercancel", this.cancel);
            this.layer.UnBind("dblclick", this.doubled);
            this.layer.UnBind("click", this.clicked);
            this.menu.UnBind("click", this.menuClicked);
            this.menu.UnBind("keydown", this.menuKeys);
            this.menu.UnBind("change", this.menuChanged);
            this.surface.UnBind("keydown", this.hostKeys);
            this.layer.UnBind("keydown", this.toolKeys);
            document.RemoveEventListener("focusin", this.focused);
            if (this.layer.ParentNode != null) this.layer.ParentNode.RemoveChild(this.layer);
            if (this.menu.ParentNode != null) this.menu.ParentNode.RemoveChild(this.menu);
        }

        // Once per burst, after it: a redraw, a scroll or a caret move.
        private void RefreshSoon()
        {
            if (this.soon) return;
            this.soon = true;
            System.Web.Globals.SetTimeout(() =>
            {
                this.soon = false;
                this.Refresh();
            }, 0);
        }

        // The table under the pointer, kept while the pointer is near it, so it can reach the tools.
        private void OnPointerMove(ElementEvent evt)
        {
            if (this.dragKind != null) return;
            var target = evt.Target;
            var island = target == null || !this.InSurface(target) ? null : target.Closest("[data-test=object][data-type=\"" + TableGrid.Type + "\"]");
            var now = island != null ? island.GetAttribute("data-id") : this.Near((double)evt.ClientX, (double)evt.ClientY) || this.layer.Contains(target) ? this.hover : null;
            if (now == this.hover) return;
            this.hover = now;
            this.Refresh();
        }

        // True when the point is within the tools' reach of the table they show.
        private bool Near(double x, double y)
        {
            if (this.xs == null || this.table == null || this.table != this.hover) return false;
            var reach = Lane + 12;
            return x >= this.xs[0] - reach && x <= this.xs[this.xs.Length - 1] + reach && y >= this.ys[0] - reach && y <= this.ys[this.ys.Length - 1] + reach;
        }

        private bool InSurface(Element element)
        {
            for (Node up = element; up != null; up = up.ParentNode) if (up == this.surface) return true;
            return false;
        }

        // A press outside the tools closes the menu and ends the keys' mode.
        private void OnPressAnywhere(ElementEvent evt)
        {
            if (this.menu.Contains(evt.Target) || this.layer.Contains(evt.Target)) return;
            if (this.keyTable != null)
            {
                this.EndKeys();
                this.RefreshSoon();
            }

            if (this.menuKind != null) this.CloseMenu();
        }

        // The focus gone elsewhere, by Tab or a click, ends the keys' mode and closes its menu;
        // not a command's own redraw.
        private void OnFocusIn(ElementEvent evt)
        {
            if (this.keyTable == null || this.running || this.layer.Contains(evt.Target) || this.menu.Contains(evt.Target)) return;
            this.EndKeys();
            this.CloseMenu();
            this.RefreshSoon();
        }

        private void EndKeys()
        {
            this.keyTable = null;
            this.keyTool = null;
            this.keyRow = null;
            this.keyCol = null;
            this.keySel = null;
        }

        // Alt+F10 in a cell, or on a picked table, takes the focus to the table's tools. The cell is where the caret is
        // once the browser's selection is read in (Sync), not the key's target: InputRouter hears the key first and
        // settles an ArrowUp or ArrowDown whose selectionchange has not come yet, which can move the caret out of the
        // cell the focus still names (as CellInput); and Sync clamps a selection whose selectionchange has not come yet
        // either, from one cell into another to a caret at its anchor, from the body into a cell to the body, which
        // opens no tools (PR #249 review).
        private void OnHostKeys(Element element, ElementEvent evt)
        {
            if (evt.Key != "F10" || !evt.AltKey || evt.CtrlKey || evt.MetaKey || evt.ShiftKey) return;
            this.router.Sync();
            var focus = DomShims.Selection().FocusNode;
            var cell = focus == null ? null : this.view.CellOf(focus);
            var island = cell != null ? cell.Closest("[data-test=object]") : this.surface.QuerySelector("[data-test=object][data-type=\"" + TableGrid.Type + "\"][data-picked]");
            if (island == null) return;

            evt.PreventDefault();
            this.CloseMenu();
            this.keyTable = island.GetAttribute("data-id");
            this.keyRow = cell == null ? null : cell.GetAttribute("data-row");
            this.keyCol = cell == null ? null : cell.GetAttribute("data-col");
            this.keySel = cell != null && this.session.Selection.Path == this.view.CellPath(cell) ? this.session.Selection : null;
            this.keyTool = cell != null ? "table-cell-menu" : "table-menu";
            this.keyLane = cell != null ? "cell" : "corner";
            this.keyIndex = 0;
            this.Refresh();

            // A table with no row has no tools to go to.
            if (!this.layer.Contains(Window.Instance.Document.ActiveElement)) this.EndKeys();
        }

        // The arrows, Home and End move between the tools; Enter and Space run one; Esc goes back,
        // and never leaves the tools (they sit beside the editor's host, as the menu does).
        private void OnToolKeys(Element element, ElementEvent evt)
        {
            if (evt.Key == "Escape") evt.StopPropagation();
            var target = evt.Target;
            if (target.TagName != "BUTTON" || evt.CtrlKey || evt.MetaKey || evt.AltKey) return;
            if (evt.Key == "Enter" || evt.Key == " ")
            {
                evt.PreventDefault();
                this.Activate(target);
                return;
            }

            if (evt.Key == "Escape")
            {
                evt.PreventDefault();
                this.LeaveTools();
                return;
            }

            var next = this.Next(target, evt.Key);
            if (next == null) return;
            evt.PreventDefault();
            this.FocusTool(next);
        }

        // The tool an arrow, Home or End goes to from a tool, or null to stay.
        private Element Next(Element tool, string key)
        {
            var cols = this.LaneOf("col");
            var rows = this.LaneOf("row");
            var corner = this.layer.QuerySelector("[data-test=table-menu]");
            var cell = this.layer.QuerySelector("[data-test=table-cell-menu]");
            var c = cols.IndexOf(tool);
            var r = rows.IndexOf(tool);
            if (key == "ArrowRight") return c >= 0 ? At(cols, c + 1) : r >= 0 ? cell : tool == corner ? At(cols, 0) : null;
            if (key == "ArrowDown") return r >= 0 ? At(rows, r + 1) : c >= 0 ? cell : tool == corner ? At(rows, 0) : null;
            if (key == "ArrowLeft") return c > 0 ? cols[c - 1] : c == 0 ? corner : tool == cell ? this.BarOf("row", cell.GetAttribute("data-row")) : null;
            if (key == "ArrowUp") return r > 0 ? rows[r - 1] : r == 0 ? corner : tool == cell ? this.BarOf("col", cell.GetAttribute("data-col")) : null;
            if (key == "Home") return c >= 0 ? At(cols, 0) : r >= 0 ? At(rows, 0) : null;
            if (key == "End") return c >= 0 ? At(cols, cols.Count - 1) : r >= 0 ? At(rows, rows.Count - 1) : null;
            return null;
        }

        private static Element At(List<Element> lane, int index)
        {
            return index >= 0 && index < lane.Count ? lane[index] : null;
        }

        private Element BarOf(string kind, string id)
        {
            return DomShims.Find(this.layer, "[data-test=table-" + kind + "-menu]", "data-" + kind, id);
        }

        // A lane's tools in arrow order: the + before each part, its bar, and the + after the last.
        private List<Element> LaneOf(string kind)
        {
            var lane = new List<Element>();
            if (this.grid == null) return lane;
            var parts = kind == "col" ? this.grid.Cols : this.grid.Rows;
            for (var i = 0; i <= parts.Count; i++)
            {
                var add = this.layer.QuerySelector("[data-test=table-add-" + kind + "][data-at=\"" + i + "\"]");
                if (add != null) lane.Add(add);
                var bar = i < parts.Count ? this.BarOf(kind, parts[i]) : null;
                if (bar != null) lane.Add(bar);
            }

            return lane;
        }

        // What names a tool across redraws: its data-test and its part or place.
        private static string ToolKey(Element tool)
        {
            var test = tool.GetAttribute("data-test");
            if (test == "table-col-menu") return test + "|" + tool.GetAttribute("data-col");
            if (test == "table-row-menu") return test + "|" + tool.GetAttribute("data-row");
            if (test == "table-add-col" || test == "table-add-row") return test + "|" + tool.GetAttribute("data-at");
            return test;
        }

        // Focuses a tool and keeps it as the one to come back to.
        private void FocusTool(Element tool)
        {
            this.keyTool = ToolKey(tool);
            var c = this.LaneOf("col").IndexOf(tool);
            var r = this.LaneOf("row").IndexOf(tool);
            this.keyLane = c >= 0 ? "col" : r >= 0 ? "row" : tool.GetAttribute("data-test") == "table-cell-menu" ? "cell" : "corner";
            this.keyIndex = c >= 0 ? c : r >= 0 ? r : 0;
            DomShims.FocusStill(tool);
        }

        // The focus back on the kept tool after a redraw; gone (its row deleted), the one now at
        // its place in its lane, else the corner.
        private void FocusKeyTool()
        {
            Element tool = null;
            var buttons = this.layer.QuerySelectorAll("button");
            for (var i = 0; i < buttons.Length && tool == null; i++) if (ToolKey(buttons[i].As<Element>()) == this.keyTool) tool = buttons[i].As<Element>();
            if (tool == null && (this.keyLane == "col" || this.keyLane == "row"))
            {
                var lane = this.LaneOf(this.keyLane);
                tool = lane.Count == 0 ? null : lane[Math.Min(this.keyIndex, lane.Count - 1)];
            }

            if (tool == null) tool = this.layer.QuerySelector("[data-test=table-menu]");
            if (tool != null) this.FocusTool(tool);
        }

        // Esc in the tools: the caret back where it was in its cell, else the table picked.
        private void LeaveTools()
        {
            var cell = this.KeyCell();
            var sel = this.keySel;
            var table = this.keyTable;
            var row = this.keyRow;
            var col = this.keyCol;
            this.EndKeys();
            this.CloseMenu();
            if (cell != null)
            {
                DomShims.FocusStill(cell);
                if (sel != null && this.view.HostFor(sel.Path) == cell)
                {
                    this.session.Select(sel);
                    this.view.ShowSelection();
                }
                else
                {
                    this.view.ShowCell(this.TablePath(table), row, col, 0);
                }
            }
            else
            {
                var island = this.Island(table);
                if (island != null) this.view.Pick(island);
                else DomShims.FocusStill(this.surface);
            }

            this.Refresh();
        }

        // The cell the keys' mode came from, while it is drawn.
        private Element KeyCell()
        {
            var island = this.keyRow == null ? null : this.Island(this.keyTable);
            return island == null ? null : DomShims.Find(island, "[data-test=cell]", "data-row", this.keyRow, "data-col", this.keyCol);
        }

        // The tools' commands: a redraw that takes the focus to a cell does not end the keys' mode.
        private void Run(Command command)
        {
            this.running = true;
            try
            {
                this.router.Run(command);
            }
            finally
            {
                this.running = false;
            }
        }

        // The table the tools are for: the open menu's, else the keys' mode's, else the one under
        // the pointer, else the caret's, else a picked one.
        private string Active()
        {
            if (this.menuKind != null) return this.menuTable;
            if (this.dragKind != null) return this.table;
            if (this.keyTable != null) return this.keyTable;
            if (this.hover != null) return this.hover;
            var cell = this.CaretCell();
            if (cell != null) return cell.Closest("[data-test=object]").GetAttribute("data-id");
            var picked = this.surface.QuerySelector("[data-test=object][data-type=\"" + TableGrid.Type + "\"][data-picked]");
            return picked == null ? null : picked.GetAttribute("data-id");
        }

        private Element CaretCell()
        {
            var selection = DomShims.Selection();
            return selection.FocusNode == null ? null : this.view.CellOf(selection.FocusNode);
        }

        private Element Island(string id)
        {
            return DomShims.Find(this.surface, "[data-test=object]", "data-id", id);
        }

        // The flow of the table with this id, in the body or in a cell; the body's child when it is not drawn.
        private string TablePath(string id)
        {
            return this.Holder(id) + "/" + id;
        }

        // The path of the flow the table with this id stands in: the body or a cell.
        private string Holder(string id)
        {
            var island = this.Island(id);
            return island == null ? this.view.Path : this.view.HolderPath(island);
        }

        // Draws the tools for the active table, or none.
        private void Refresh()
        {
            if (this.dragKind != null) return;
            this.layer.InnerHTML = "";
            this.table = this.Active();
            var island = this.Island(this.table);
            var element = island == null ? null : island.QuerySelector("[data-test=table]");
            this.grid = element == null ? null : TableGrid.Of(this.session.Doc, this.TablePath(this.table), this.session.Specs);
            if (this.grid == null || this.grid.Rows.Count == 0 || this.grid.Cols.Count == 0)
            {
                this.xs = null;
                this.CloseMenu();
                if (this.keyTable != null)
                {
                    // The table went (another seat deleted it): the focus goes back to the editor.
                    this.EndKeys();
                    DomShims.FocusStill(this.surface);
                }

                return;
            }

            this.Measure(element);
            var cols = this.grid.Cols.Count;
            var rows = this.grid.Rows.Count;
            var left = this.xs[0];
            var top = this.ys[0];
            for (var c = 0; c < cols; c++)
            {
                var bar = this.Add("button", "ed-tt-bar ed-tt-col", "table-col-menu", this.xs[c] + 1, top - Bar - 2, this.xs[c + 1] - this.xs[c] - 2, Bar);
                bar.SetAttribute("data-col", this.grid.Cols[c]);
                bar.SetAttribute("title", "Column: insert, delete, width");
                bar.SetAttribute("aria-label", "Column " + (c + 1) + " menu");
                bar.SetAttribute("aria-haspopup", "menu");
                if (this.grid.Struck.IndexOf(this.grid.Cols[c]) >= 0) bar.SetAttribute("data-struck", "true");
                var size = this.Add("div", "ed-tt-resize ed-tt-col-resize", "table-col-resize", this.xs[c + 1] - 4, top, 8, this.ys[rows] - top);
                size.SetAttribute("data-col", this.grid.Cols[c]);
                size.SetAttribute("title", "Drag to resize; double-click for auto");
            }

            for (var r = 0; r < rows; r++)
            {
                var bar = this.Add("button", "ed-tt-bar ed-tt-row", "table-row-menu", left - Bar - 2, this.ys[r] + 1, Bar, this.ys[r + 1] - this.ys[r] - 2);
                bar.SetAttribute("data-row", this.grid.Rows[r]);
                bar.SetAttribute("title", "Row: insert, delete, height");
                bar.SetAttribute("aria-label", "Row " + (r + 1) + " menu");
                bar.SetAttribute("aria-haspopup", "menu");
                if (this.grid.Struck.IndexOf(this.grid.Rows[r]) >= 0) bar.SetAttribute("data-struck", "true");
                var size = this.Add("div", "ed-tt-resize ed-tt-row-resize", "table-row-resize", left, this.ys[r + 1] - 4, this.xs[cols] - left, 8);
                size.SetAttribute("data-row", this.grid.Rows[r]);
                size.SetAttribute("title", "Drag to resize; double-click for auto");
            }

            for (var c = 0; c <= cols; c++)
            {
                var add = this.Add("button", "ed-tt-add", "table-add-col", this.xs[c] - 8, top - Lane, 16, 16);
                add.SetAttribute("data-at", c.ToString());
                add.TextContent = "+";
                add.SetAttribute("title", c == 0 ? "Add a column at the start" : c == cols ? "Add a column at the end" : "Add a column here");
                add.SetAttribute("aria-label", add.GetAttribute("title"));
            }

            for (var r = 0; r <= rows; r++)
            {
                var add = this.Add("button", "ed-tt-add", "table-add-row", left - Lane, this.ys[r] - 8, 16, 16);
                add.SetAttribute("data-at", r.ToString());
                add.TextContent = "+";
                add.SetAttribute("title", r == 0 ? "Add a row at the top" : r == rows ? "Add a row at the bottom" : "Add a row here");
                add.SetAttribute("aria-label", add.GetAttribute("title"));
            }

            var corner = this.Add("button", "ed-tt-corner", "table-menu", left - Lane - 2, top - Lane - 2, 20, 20);
            corner.TextContent = "▦";
            corner.SetAttribute("title", "Table design: style, options and height");
            corner.SetAttribute("aria-label", "Table design");
            corner.SetAttribute("aria-haspopup", "dialog");

            var cell = this.keyTable != null ? this.KeyCell() : this.CaretCell();
            if (cell != null && cell.Closest("[data-test=object]") == island)
            {
                var at = DomShims.Rect(cell);
                var more = this.Add("button", "ed-tt-cell", "table-cell-menu", at.Right - 18, at.Top + 2, 16, 16);
                more.SetAttribute("data-row", cell.GetAttribute("data-row"));
                more.SetAttribute("data-col", cell.GetAttribute("data-col"));
                more.TextContent = "▾";
                more.SetAttribute("title", "Merge or split this cell");
                more.SetAttribute("aria-haspopup", "menu");
            }

            this.Restyle();
            if (this.menuKind != null) this.PlaceMenu();
            this.Expanded();

            // The redraw took the focused tool away: the focus goes to the one drawn in its place.
            if (this.keyTable != null && this.keyTable == this.table && !this.menu.Contains(Window.Instance.Document.ActiveElement)) this.FocusKeyTool();
        }

        // The table's column and row borders on the page: from its cells, as a merge may cover a
        // column's every cell (then its border is the one before it).
        private void Measure(Element element)
        {
            var cols = this.grid.Cols.Count;
            var rows = this.grid.Rows.Count;
            var box = DomShims.Rect(element);
            this.xs = new double[cols + 1];
            this.ys = new double[rows + 1];
            var xKnown = new bool[cols + 1];
            var yKnown = new bool[rows + 1];
            this.xs[0] = box.Left;
            this.xs[cols] = box.Right;
            this.ys[0] = box.Top;
            this.ys[rows] = box.Bottom;
            xKnown[0] = xKnown[cols] = yKnown[0] = yKnown[rows] = true;
            var cells = element.QuerySelectorAll("[data-test=cell]");
            for (var i = 0; i < cells.Length; i++)
            {
                var cell = cells[i].As<Element>();
                var c = this.grid.Cols.IndexOf(cell.GetAttribute("data-col"));
                var r = this.grid.Rows.IndexOf(cell.GetAttribute("data-row"));
                if (c < 0 || r < 0) continue;
                var at = DomShims.Rect(cell);
                var c2 = c + this.grid.Right(r, c);
                var r2 = r + this.grid.Down(r, c);
                if (!xKnown[c]) { this.xs[c] = at.Left; xKnown[c] = true; }
                if (c2 <= cols && !xKnown[c2]) { this.xs[c2] = at.Right; xKnown[c2] = true; }
                if (!yKnown[r]) { this.ys[r] = at.Top; yKnown[r] = true; }
                if (r2 <= rows && !yKnown[r2]) { this.ys[r2] = at.Bottom; yKnown[r2] = true; }
            }

            for (var c = 1; c < cols; c++) if (!xKnown[c]) this.xs[c] = this.xs[c - 1];
            for (var r = 1; r < rows; r++) if (!yKnown[r]) this.ys[r] = this.ys[r - 1];
        }

        private Element Add(string tag, string classes, string test, double left, double top, double width, double height)
        {
            var element = Window.Instance.Document.CreateElement(tag);
            element.ClassName = classes;
            element.SetAttribute("data-test", test);
            if (tag == "button")
            {
                element.SetAttribute("type", "button");
                element.SetAttribute("tabindex", "-1");
            }

            Place(element, left, top, width, height);
            this.layer.AppendChild(element);
            return element;
        }

        // Fixed in the window, by its own style, so the tools stand where they are put on any page.
        private static void Place(Element element, double left, double top, double width, double height)
        {
            element.Style.Position = "fixed";
            element.Style.BoxSizing = "border-box";
            element.Style.Left = Math.Round(left) + "px";
            element.Style.Top = Math.Round(top) + "px";
            element.Style.Width = Math.Round(Math.Max(width, 1)) + "px";
            element.Style.Height = Math.Round(Math.Max(height, 1)) + "px";
        }

        // A press on a resize handle starts its drag; one on a button keeps the caret where it is.
        private void OnDown(Element element, ElementEvent evt)
        {
            var target = evt.Target;
            var test = target.GetAttribute("data-test");
            if (test != "table-col-resize" && test != "table-row-resize")
            {
                if (target.TagName == "BUTTON") evt.PreventDefault();
                return;
            }

            if (evt.Button != 0) return;
            evt.PreventDefault();
            try
            {
                target.SetPointerCapture(evt.PointerId);
            }
            catch (Exception)
            {
                // A pointer the browser does not know (a script's event) cannot be captured; its events still come.
            }

            this.dragKind = test == "table-col-resize" ? "col" : "row";
            this.dragId = target.GetAttribute(this.dragKind == "col" ? "data-col" : "data-row");
            this.dragPointer = evt.PointerId;
            this.dragStart = this.dragKind == "col" ? (double)evt.ClientX : (double)evt.ClientY;
            this.dragNow = this.dragStart;
            this.guide = Window.Instance.Document.CreateElement("div");
            this.guide.ClassName = "ed-tt-guide";
            this.guide.SetAttribute("data-test", "table-resize-guide");
            this.layer.AppendChild(this.guide);
            this.MoveGuide();
        }

        private void OnMove(Element element, ElementEvent evt)
        {
            if (this.dragKind == null || evt.PointerId != this.dragPointer) return;
            this.dragNow = this.dragKind == "col" ? (double)evt.ClientX : (double)evt.ClientY;
            this.MoveGuide();
        }

        // The guide line where the border would go, kept at least Smallest px past the part's start.
        private void MoveGuide()
        {
            var index = this.DragIndex();
            if (this.dragKind == "col")
            {
                var x = Math.Max(this.xs[index] + Smallest, this.xs[index + 1] + this.dragNow - this.dragStart);
                Place(this.guide, x - 1, this.ys[0] - 4, 2, this.ys[this.ys.Length - 1] - this.ys[0] + 8);
            }
            else
            {
                var y = Math.Max(this.ys[index] + Smallest, this.ys[index + 1] + this.dragNow - this.dragStart);
                Place(this.guide, this.xs[0] - 4, y - 1, this.xs[this.xs.Length - 1] - this.xs[0] + 8, 2);
            }
        }

        private int DragIndex()
        {
            return this.dragKind == "col" ? this.grid.Cols.IndexOf(this.dragId) : this.grid.Rows.IndexOf(this.dragId);
        }

        // A drag the browser took (a pan, a lost touch) ends with no size: the guide goes and the table stays.
        private void OnCancel(Element element, ElementEvent evt)
        {
            if (this.dragKind == null || evt.PointerId != this.dragPointer) return;
            this.dragKind = null;
            this.guide = null;
            this.Refresh();
        }

        // The drag ends in one size: px; or, between two star parts, the two shares split anew.
        private void OnUp(Element element, ElementEvent evt)
        {
            if (this.dragKind == null || evt.PointerId != this.dragPointer) return;
            var kind = this.dragKind;
            var id = this.dragId;
            var index = this.DragIndex();
            var edges = kind == "col" ? this.xs : this.ys;
            var sizes = kind == "col" ? this.grid.ColSizes : this.grid.RowSizes;
            var parts = kind == "col" ? this.grid.Cols : this.grid.Rows;
            var moved = this.dragNow - this.dragStart;
            this.dragKind = null;
            this.guide = null;
            if (Math.Abs(moved) < 2 || index < 0)
            {
                this.Refresh();
                return;
            }

            var was = edges[index + 1] - edges[index];
            var now = Math.Max(Smallest, was + moved);
            var size = sizes[index];
            var next = index + 1 < parts.Count ? sizes[index + 1] : null;
            if (IsShare(size) && IsShare(next))
            {
                // The pair keeps its total share and its total width.
                var pair = was + (edges[index + 2] - edges[index + 1]);
                now = Math.Min(now, pair - Smallest);
                var total = TableGrid.Number(size) + TableGrid.Number(next);
                var mine = Share(total * now / pair);
                var theirs = mine == null ? null : Share(total - TableGrid.Number(mine));

                // A share the size rules refuse (more than six characters) keeps both sizes as they were.
                if (mine != null && theirs != null) this.Run(Both(Commands.Prop(this.TablePath(this.table), id, TableGrid.SizeKey, mine), Commands.Prop(this.TablePath(this.table), parts[index + 1], TableGrid.SizeKey, theirs)));
            }
            else
            {
                this.SetSize(id, Px(now));
            }

            this.Refresh();
        }

        // A double-click on a handle makes its part auto again.
        private void OnDouble(Element element, ElementEvent evt)
        {
            var test = evt.Target.GetAttribute("data-test");
            if (test == "table-col-resize") this.SetSize(evt.Target.GetAttribute("data-col"), null);
            if (test == "table-row-resize") this.SetSize(evt.Target.GetAttribute("data-row"), null);
        }

        // Two commands whose ops move nothing, such as two Props, as one: one undo step.
        private static Command Both(Command first, Command second)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var one = first(doc, sel, marks, specs, ids);
                var two = second(doc, sel, marks, specs, ids);
                var ops = new List<Op>(one.Ops);
                ops.AddRange(two.Ops);
                return new Edit(ops, sel, marks, one.Note ?? two.Note);
            };
        }

        private static bool IsShare(string size)
        {
            return size != null && size[size.Length - 1] == '*';
        }

        // A share with at most 2 decimals, at least 0.01; null when the size rules refuse it.
        private static string Share(double value)
        {
            var rounded = Math.Max(1, Math.Round(value * 100)) / 100;
            return TableGrid.Size(rounded + "*");
        }

        // A fixed size of a measured or dragged length, held to what a size may be (1 to 9999 px),
        // as the typed number is (TableGrid.Size): outside it, the size would read back as auto.
        private static string Px(double value)
        {
            return Math.Min(9999, Math.Max(1, Math.Round(value))) + "px";
        }

        private void SetSize(string id, string size)
        {
            this.Run(Commands.Prop(this.TablePath(this.table), id, TableGrid.SizeKey, size ?? ""));
        }

        private void OnClick(Element element, ElementEvent evt)
        {
            this.Activate(evt.Target);
        }

        // The + buttons insert; the bars and the other buttons open their menu.
        private void Activate(Element target)
        {
            var test = target.GetAttribute("data-test");
            var table = this.TablePath(this.table);
            if (test == "table-add-col" || test == "table-add-row")
            {
                var at = int.Parse(target.GetAttribute("data-at"));
                var parts = test == "table-add-col" ? this.grid.Cols : this.grid.Rows;
                var after = at > 0;
                var part = parts[after ? at - 1 : 0];
                this.Run(test == "table-add-col" ? Commands.AddColumn(table, part, after) : Commands.AddRow(table, part, after));
                this.CloseMenu();
                return;
            }

            if (test == "table-col-menu") this.OpenMenu("col", target.GetAttribute("data-col"));
            if (test == "table-row-menu") this.OpenMenu("row", target.GetAttribute("data-row"));
            if (test == "table-cell-menu") this.OpenMenu("cell", target.GetAttribute("data-row") + "/" + target.GetAttribute("data-col"));
            if (test == "table-menu") this.OpenMenu("table", this.table);
        }

        private void OpenMenu(string kind, string id)
        {
            if (this.menuKind == kind && this.menuId == id)
            {
                this.CloseMenu();
                return;
            }

            this.menuTable = this.table;
            this.menuKind = kind;
            this.menuId = id;
            this.menu.InnerHTML = "";
            this.menu.RemoveAttribute("hidden");

            // Table design holds tiles, ticks and a number, as Word's ribbon tab does: a dialog of plain controls, not a
            // menu. The column, row and cell popups are menus of commands.
            this.menu.SetAttribute("role", kind == "table" ? "dialog" : "menu");
            this.menu.SetAttribute("aria-label", kind == "table" ? "Table design" : kind == "col" ? "Column" : kind == "row" ? "Row" : "Cell");
            var struck = kind != "cell" && kind != "table" && this.grid.Struck.IndexOf(id) >= 0;
            if (kind == "col")
            {
                this.MenuItem("table-col-left", "Insert column left");
                this.MenuItem("table-col-right", "Insert column right");
                this.MenuItem("table-col-delete", "Delete column");
                if (struck) this.Settling();
                this.Sizing("Width", true);
            }
            else if (kind == "row")
            {
                this.MenuItem("table-row-above", "Insert row above");
                this.MenuItem("table-row-below", "Insert row below");
                this.MenuItem("table-row-delete", "Delete row");
                if (struck) this.Settling();
                this.Sizing("Height", true);
            }
            else if (kind == "cell")
            {
                this.MenuItem("table-merge-right", "Merge with the cell on the right");
                this.MenuItem("table-merge-down", "Merge with the cell below");
                this.MenuItem("table-split", "Split merged cell");
            }
            else
            {
                this.Styling();
                this.Sizing("Table height", false);
            }

            this.PlaceMenu();
            this.Expanded();
            var first = this.menu.QuerySelector("button");
            if (first != null) DomShims.FocusStill(first);
        }

        // The button that opens the open menu (a column's or row's bar, the cell's button, the corner); null for none.
        private Element Opener()
        {
            if (this.menuKind == null) return null;
            return this.menuKind == "col" || this.menuKind == "row" ? this.BarOf(this.menuKind, this.menuId)
                : this.layer.QuerySelector(this.menuKind == "cell" ? "[data-test=table-cell-menu]" : "[data-test=table-menu]");
        }

        // Each opener's aria-expanded: true only on the one whose menu is open.
        private void Expanded()
        {
            var open = this.Opener();
            var openers = this.layer.QuerySelectorAll("[aria-haspopup]");
            for (var i = 0; i < openers.Length; i++)
            {
                var opener = openers[i].As<Element>();
                opener.SetAttribute("aria-expanded", opener == open ? "true" : "false");
            }
        }

        private void MenuItem(string test, string label)
        {
            var button = Window.Instance.Document.CreateElement("button");
            button.SetAttribute("type", "button");
            button.SetAttribute("role", "menuitem");
            button.SetAttribute("data-test", test);
            button.ClassName = "ed-tt-item";
            button.TextContent = label;
            this.menu.AppendChild(button);
        }

        private void Settling()
        {
            this.MenuItem("table-accept", "Accept the deletion");
            this.MenuItem("table-keep", "Keep it");
        }

        // The table's design (Word's Table Design): a tile per style, each a small table drawn in
        // that style with the table's options, and Word's Table Style Options as ticks.
        private void Styling()
        {
            var document = Window.Instance.Document;
            var props = this.TableProps();
            var group = document.CreateElement("div");
            group.ClassName = "ed-tt-styles";
            group.SetAttribute("role", "group");
            group.SetAttribute("aria-label", "Table style");
            var title = document.CreateElement("span");
            title.ClassName = "ed-tt-size-label";
            title.TextContent = "Table style";
            group.AppendChild(title);
            for (var s = 0; s < TableStyle.Styles.Length; s++)
            {
                var style = TableStyle.Styles[s];
                var button = document.CreateElement("button");
                button.SetAttribute("type", "button");
                button.SetAttribute("data-test", "table-style-" + style);
                button.ClassName = "ed-tt-style";
                button.SetAttribute("title", TableStyle.Names[s]);
                button.SetAttribute("aria-pressed", TableStyle.StyleOf(props) == style ? "true" : "false");
                var value = TableStyle.StyleValue(style);
                button.AppendChild(Swatch(props.With(TableStyle.Key, value == "" ? null : value)));
                var name = document.CreateElement("span");
                name.TextContent = TableStyle.Names[s];
                button.AppendChild(name);
                group.AppendChild(button);
            }

            this.menu.AppendChild(group);
            var options = document.CreateElement("div");
            options.ClassName = "ed-tt-options";
            options.SetAttribute("role", "group");
            options.SetAttribute("aria-label", "Table style options");
            for (var o = 0; o < TableStyle.Options.Length; o++)
            {
                var button = document.CreateElement("button");
                button.SetAttribute("type", "button");
                button.SetAttribute("role", "checkbox");
                button.SetAttribute("data-test", "table-option-" + TableStyle.Words[o]);
                button.ClassName = "ed-tt-item ed-tt-check";
                button.SetAttribute("aria-checked", TableStyle.On(props, o) ? "true" : "false");
                button.TextContent = TableStyle.OptionNames[o];
                options.AppendChild(button);
            }

            this.menu.AppendChild(options);
            this.menuLook = TableStyle.Text(props) ?? "";
        }

        // The open Table design's tiles and ticks as the table is now, when another seat changed its style or options: in
        // place, so the focus and a height being typed stay, and a tick's toggle agrees with what it shows.
        private void Restyle()
        {
            if (this.menuKind != "table") return;
            var props = this.TableProps();
            var look = TableStyle.Text(props) ?? "";
            if (look == this.menuLook) return;
            this.menuLook = look;
            for (var s = 0; s < TableStyle.Styles.Length; s++)
            {
                var button = this.menu.QuerySelector("[data-test=table-style-" + TableStyle.Styles[s] + "]");
                if (button == null) continue;
                var value = TableStyle.StyleValue(TableStyle.Styles[s]);
                button.SetAttribute("aria-pressed", TableStyle.StyleOf(props) == TableStyle.Styles[s] ? "true" : "false");
                button.ReplaceChild(Swatch(props.With(TableStyle.Key, value == "" ? null : value)), button.FirstChild);
            }

            for (var o = 0; o < TableStyle.Options.Length; o++)
            {
                var button = this.menu.QuerySelector("[data-test=table-option-" + TableStyle.Words[o] + "]");
                if (button != null) button.SetAttribute("aria-checked", TableStyle.On(props, o) ? "true" : "false");
            }
        }

        // A small table of 4 rows and 3 columns in a table's look, for a style's tile.
        private static Element Swatch(Props props)
        {
            var document = Window.Instance.Document;
            var table = document.CreateElement("table");
            table.ClassName = "ed-tt-swatch";
            table.SetAttribute("aria-hidden", "true");
            for (var r = 0; r < 4; r++)
            {
                var row = document.CreateElement("tr");
                for (var c = 0; c < 3; c++)
                {
                    var cell = document.CreateElement("td");
                    cell.SetAttribute("style", TableStyle.Cell(props, r, c, 4, false));
                    row.AppendChild(cell);
                }

                table.AppendChild(row);
            }

            return table;
        }

        // The props of the menu's table, as its holder's flow holds them.
        private Props TableProps()
        {
            var island = this.Find(this.Holder(this.menuTable), this.menuTable);
            return island == null ? Props.Empty : island.Props;
        }

        // The size controls: Auto, Fixed (px) and, for a column or row, Star (a share), with the number.
        private void Sizing(string label, bool share)
        {
            var document = Window.Instance.Document;
            var group = document.CreateElement("div");
            group.ClassName = "ed-tt-size";
            group.SetAttribute("role", "group");
            group.SetAttribute("aria-label", label);
            var title = document.CreateElement("span");
            title.ClassName = "ed-tt-size-label";
            title.TextContent = label;
            group.AppendChild(title);
            var size = this.CurrentSize();
            var kinds = share ? new[] { "auto", "px", "star" } : new[] { "auto", "px" };
            var names = share ? new[] { "Auto", "Fixed", "Star" } : new[] { "Auto", "Fixed" };
            for (var k = 0; k < kinds.Length; k++)
            {
                var button = document.CreateElement("button");
                button.SetAttribute("type", "button");
                button.SetAttribute("data-test", "table-size-" + kinds[k]);
                button.ClassName = "ed-tt-kind";
                button.TextContent = names[k];
                button.SetAttribute("aria-pressed", Kind(size) == kinds[k] ? "true" : "false");
                group.AppendChild(button);
            }

            var input = document.CreateElement("input");
            input.SetAttribute("data-test", "table-size-value");
            input.SetAttribute("aria-label", label + (Kind(size) == "star" ? " share" : " in px"));
            input.ClassName = "ed-tt-number";
            input.SetAttribute("inputmode", "decimal");
            ((InputElement)input).Value = size == null ? this.Measured().ToString() : TableGrid.Number(size).ToString();
            group.AppendChild(input);
            var unit = document.CreateElement("span");
            unit.ClassName = "ed-tt-unit";
            unit.TextContent = Kind(size) == "star" ? "*" : "px";
            group.AppendChild(unit);
            this.menu.AppendChild(group);
        }

        private static string Kind(string size)
        {
            return size == null ? "auto" : IsShare(size) ? "star" : "px";
        }

        // The menu's part's size; the table's height for the table menu.
        private string CurrentSize()
        {
            if (this.menuKind == "table")
            {
                var island = this.Find(this.Holder(this.menuTable), this.menuTable);
                return island == null ? null : TableGrid.Size(island.Props.Get(TableGrid.HeightKey));
            }

            var index = this.menuKind == "col" ? this.grid.Cols.IndexOf(this.menuId) : this.grid.Rows.IndexOf(this.menuId);
            if (index < 0) return null;
            return this.menuKind == "col" ? this.grid.ColSizes[index] : this.grid.RowSizes[index];
        }

        // The menu's part's size on the page now, in whole px.
        private double Measured()
        {
            if (this.xs == null) return 100;
            if (this.menuKind == "table") return Math.Round(this.ys[this.ys.Length - 1] - this.ys[0]);
            var index = this.menuKind == "col" ? this.grid.Cols.IndexOf(this.menuId) : this.grid.Rows.IndexOf(this.menuId);
            var edges = this.menuKind == "col" ? this.xs : this.ys;
            return index < 0 ? 100 : Math.Round(edges[index + 1] - edges[index]);
        }

        private Item Find(string path, string id)
        {
            var flow = this.session.Doc.Open(path);
            for (var i = 0; i < flow.Items.Count; i++) if (flow.Items[i].Id == id) return flow.Items[i];
            return null;
        }

        private void OnMenuClick(Element element, ElementEvent evt)
        {
            var target = evt.Target.Closest("button");
            if (target != null) this.Choose(target);
        }

        private void Choose(Element target)
        {
            var test = target.GetAttribute("data-test");
            var table = this.TablePath(this.menuTable);
            var id = this.menuId;
            Command command = null;
            if (test == "table-col-left") command = Commands.AddColumn(table, id, false);
            if (test == "table-col-right") command = Commands.AddColumn(table, id, true);
            if (test == "table-col-delete") command = Commands.DeleteColumn(table, id);
            if (test == "table-row-above") command = Commands.AddRow(table, id, false);
            if (test == "table-row-below") command = Commands.AddRow(table, id, true);
            if (test == "table-row-delete") command = Commands.DeleteRow(table, id);
            if (test == "table-accept" || test == "table-keep") command = Commands.Settle(table, id, test == "table-accept");
            if (this.menuKind == "cell")
            {
                var slash = id.IndexOf('/');
                var row = id.Substring(0, slash);
                var col = id.Substring(slash + 1);
                if (test == "table-merge-right") command = Commands.Merge(table, row, col, false);
                if (test == "table-merge-down") command = Commands.Merge(table, row, col, true);
                if (test == "table-split") command = Commands.Split(table, row, col);
            }

            // The table is picked after, so the keys go back to the editor; in the keys' mode the
            // focus goes back to the tool that opened the menu, or the one now in its place.
            if (command != null)
            {
                var picked = this.menuTable;
                this.Run(command);
                this.CloseMenu();
                if (this.keyTable != null)
                {
                    this.FocusKeyTool();
                    return;
                }

                var island = this.Island(picked);
                if (island != null) this.view.Pick(island);
                return;
            }

            // A style or an option keeps the menu open, so the next can be tried.
            var path = this.Holder(this.menuTable);
            for (var s = 0; s < TableStyle.Styles.Length; s++) if (test == "table-style-" + TableStyle.Styles[s]) this.Apply(path, TableStyle.Key, TableStyle.StyleValue(TableStyle.Styles[s]));
            for (var o = 0; o < TableStyle.Options.Length; o++) if (test == "table-option-" + TableStyle.Words[o]) this.Apply(path, TableStyle.Options[o], TableStyle.OptionValue(o, !TableStyle.On(this.TableProps(), o)));
            if (test == "table-size-auto") this.Resize(null);
            if (test == "table-size-px") this.Resize(Kind(this.CurrentSize()) == "px" ? this.CurrentSize() : Px(this.Measured()));
            if (test == "table-size-star") this.Resize(Kind(this.CurrentSize()) == "star" ? this.CurrentSize() : "1*");
        }

        // Enter in the number applies it; Enter or Space on a button runs it; Up, Down, Home and
        // End move between the menu's controls. Esc closes the menu and goes back to the tool
        // that opened it in the keys' mode, else to the table. During an IME composition every key
        // is the IME's: Esc gives up the composition and the menu stays open. Esc never leaves the
        // menu: it sits beside the editor's host, so a page's own Esc (the file preview closes its
        // tab) would hear it.
        private void OnMenuKeys(Element element, ElementEvent evt)
        {
            if (evt.Key == "Escape") evt.StopPropagation();
            if (DomShims.Composing(evt)) return;
            var target = evt.Target;
            if (evt.Key == "Escape")
            {
                evt.PreventDefault();
                // Table design is a dialog: opened by a click, Esc puts the focus back on its corner button, in the
                // keys' mode as Alt+F10 would (PR #284 round 3); with no corner left, on the text.
                var design = this.keyTable == null && this.menuKind == "table" && this.Opener() != null ? this.menuTable ?? this.table : null;
                this.CloseMenu();
                if (design != null)
                {
                    this.keyTable = design;
                    this.keyTool = "table-menu";
                    this.keyLane = "corner";
                    this.keyIndex = 0;

                    // A caret in one of its cells is where a second Esc goes back to, as after Alt+F10 (PR #284 round 4).
                    var host = this.view.HostFor(this.session.Selection.Path);
                    var cell = host == null || host == this.surface ? null : host;
                    if (cell != null && cell.Closest("[data-test=object]") == this.Island(design))
                    {
                        this.keyRow = cell.GetAttribute("data-row");
                        this.keyCol = cell.GetAttribute("data-col");
                        this.keySel = this.session.Selection;
                    }
                }

                if (this.keyTable != null) this.FocusKeyTool();
                else DomShims.FocusStill(this.surface);
                return;
            }

            if (evt.Key == "Enter" && target.GetAttribute("data-test") == "table-size-value")
            {
                evt.PreventDefault();
                this.ApplyTyped();
                return;
            }

            if (evt.CtrlKey || evt.MetaKey || evt.AltKey) return;
            if ((evt.Key == "Enter" || evt.Key == " ") && target.TagName == "BUTTON")
            {
                evt.PreventDefault();
                this.Choose(target);
                return;
            }

            var step = evt.Key == "ArrowDown" ? 1 : evt.Key == "ArrowUp" ? -1 : 0;
            var edge = target.TagName != "INPUT" && (evt.Key == "Home" || evt.Key == "End");
            if (step == 0 && !edge) return;

            evt.PreventDefault();
            var items = this.menu.QuerySelectorAll("button, input");
            var at = 0;
            for (var i = 0; i < items.Length; i++) if (items[i].As<Element>() == target) at = i;
            var next = edge ? (evt.Key == "Home" ? 0 : items.Length - 1) : (at + step + items.Length) % items.Length;

            // A plain focus: the menu scrolls it into view when the window is shorter than the menu.
            items[next].As<Element>().Focus();
        }

        // The typed number, in the part's kind (auto becomes px). A number the size rules refuse says so.
        private void ApplyTyped()
        {
            var input = this.menu.QuerySelector("[data-test=table-size-value]");
            if (input == null) return;
            var text = Ordinal.Trim(((InputElement)input).Value);

            // A blank number is refused, as a bad one is: "" + "*" would read as the share 1*.
            var size = text.Length == 0 ? null : TableGrid.Size(text + (Kind(this.CurrentSize()) == "star" ? "*" : "px"));
            if (size == null)
            {
                this.session.Status = "A size is a whole number of px (1 to 9999) or a share above 0";
                if (this.router.Noted != null) this.router.Noted(this.session.Status);
                return;
            }

            if (size != this.CurrentSize()) this.Resize(size);
        }

        // Sets the menu's part's size, or the table's height, and redraws the menu for it.
        private void Resize(string size)
        {
            var key = this.menuKind == "table" ? TableGrid.HeightKey : TableGrid.SizeKey;
            var path = this.menuKind == "table" ? this.Holder(this.menuTable) : this.TablePath(this.menuTable);
            this.Apply(path, key, size ?? "");
        }

        // Sets a prop of the menu's part (in the flow at path; "" takes it off), and redraws the menu for it.
        private void Apply(string path, string key, string value)
        {
            // The control that had the focus has it again in the new menu.
            var active = Window.Instance.Document.ActiveElement;
            var focus = active != null && this.menu.Contains(active) ? active.GetAttribute("data-test") : null;
            var scrolled = this.menu.ScrollTop;
            this.Run(Commands.Prop(path, this.menuId, key, value));
            var kind = this.menuKind;
            var id = this.menuId;
            this.Refresh();
            this.menuKind = null;
            this.OpenMenu(kind, id);

            // A menu taller than the window scrolls: the new one where the old one was, and the control in view.
            this.menu.ScrollTop = scrolled;
            var again = focus == null ? null : this.menu.QuerySelector("[data-test=" + focus + "]");
            if (again != null) again.Focus();
        }

        private void CloseMenu()
        {
            if (this.menuKind == null) return;
            this.menuKind = null;
            this.menuId = null;
            this.menuTable = null;
            this.menu.InnerHTML = "";
            this.menu.SetAttribute("hidden", "");
            this.Expanded();
        }

        // Under its bar or button, kept in the window: CSS caps its height to the window's and it scrolls past that.
        private void PlaceMenu()
        {
            var anchor = this.Opener();
            if (anchor == null)
            {
                this.CloseMenu();
                return;
            }

            var at = DomShims.Rect(anchor);
            var own = DomShims.Rect(this.menu);
            var left = Math.Max(4, Math.Min(at.Left, Window.Instance.InnerWidth - own.Width - 4));
            var top = at.Bottom + own.Height + 4 > Window.Instance.InnerHeight ? Math.Max(4, at.Top - own.Height - 4) : at.Bottom + 4;
            this.menu.Style.Position = "fixed";
            this.menu.Style.Left = Math.Round(left) + "px";
            this.menu.Style.Top = Math.Round(top) + "px";
        }
    }
}
