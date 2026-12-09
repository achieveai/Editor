namespace Editor.Control.Input
{
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Control.View;
    using Editor.Core.Commands;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// The keys a table cell has that the body has not. A cell is typed, formatted and pasted in
    /// as the body is (<see cref="InputRouter"/>, through the view's hosts); here Tab and
    /// Shift+Tab move to the next and the previous cell in reading order, over cells a merge
    /// covers, and Tab in the last cell adds a row. Esc picks the table.
    /// </summary>
    public sealed class CellInput
    {
        private readonly Element surface;
        private readonly EditorView view;
        private readonly Session session;
        private readonly System.Action<Element, ElementEvent> keyDown;

        public CellInput(Element surface, EditorView view, Session session)
        {
            this.surface = surface;
            this.view = view;
            this.session = session;
            this.keyDown = this.OnKeyDown;
            surface.Bind("keydown", this.keyDown);
        }

        public void Detach()
        {
            this.surface.UnBind("keydown", this.keyDown);
        }

        // The cell is where the caret is now, not the key's target: InputRouter hears the key first, and it settles an
        // ArrowUp or ArrowDown whose selectionchange has not come yet, which can move the caret out of the cell the
        // focus still names. A Tab or an Esc then acts where the caret went.
        private void OnKeyDown(Element element, ElementEvent evt)
        {
            var focus = DomShims.Selection().FocusNode;
            var cell = focus == null ? null : this.view.CellOf(focus);
            if (cell == null || evt.KeyCode == 229) return;

            if (evt.Key == "Tab" && !evt.CtrlKey && !evt.MetaKey && !evt.AltKey)
            {
                evt.PreventDefault();
                this.Step(cell, evt.ShiftKey ? -1 : 1);
            }

            if (evt.Key == "Escape")
            {
                evt.PreventDefault();
                this.view.Pick(cell.Closest("[data-test=object]"));
            }
        }

        // Moves the caret by delta cells in reading order, over covered ones. Before the first it
        // stays; past the last, a row is added below the last one and the caret goes to its first cell.
        private void Step(Element cell, int delta)
        {
            var table = this.view.TablePath(cell);
            var id = cell.Closest("[data-test=object]").GetAttribute("data-id");
            var grid = TableGrid.Of(this.session.Doc, table, this.session.Specs);
            var width = grid.Cols.Count;
            var at = (grid.Rows.IndexOf(cell.GetAttribute("data-row")) * width) + grid.Cols.IndexOf(cell.GetAttribute("data-col")) + delta;
            while (at >= 0 && at < grid.Rows.Count * width && grid.Down(RowOf(at, width), at % width) == 0) at += delta;
            if (at < 0) return;
            if (at >= grid.Rows.Count * width)
            {
                this.session.Execute(Commands.AddRow(table, grid.Rows[grid.Rows.Count - 1], true));
                grid = TableGrid.Of(this.session.Doc, table, this.session.Specs);
            }

            var row = RowOf(at, width);
            this.session.EndStep();
            this.view.ShowCell(id, grid.Rows[row], grid.Cols[at - (row * width)], 0);
        }

        // The row of a cell at in reading order: a loop, as script has no integer division.
        private static int RowOf(int at, int width)
        {
            var row = 0;
            while ((row + 1) * width <= at) row++;
            return row;
        }
    }
}
