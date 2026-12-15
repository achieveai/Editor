namespace Editor.Control
{
    using System;
    using System.Collections.Generic;
    using System.Web;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Commands;
    using Editor.Core.Specs;

    /// <summary>
    /// The toolbar's fit to its width, and its menus. While the full toolbar is wider than the bar, the steps
    /// run in order, each only when the last left it too wide: the styles gallery to 3 tiles (its least), Insert's
    /// and Clipboard's names off, then the least-used commands into their group's ⋯ (a ⋯ sits in its group's last
    /// row or column, so a step that frees no width is no step). Still too wide, the bar is the mini toolbar: one
    /// row of the everyday commands, inserts under + and every other command under ⋯. Spare width shows more styles.
    /// </summary>
    public sealed partial class EditorToolbar
    {
        private readonly List<Step> steps = new List<Step>();
        private readonly Action resized;
        private object observer;
        private bool preferMini;
        private bool autoMini;
        private bool layoutPending;
        private double width = -1;
        private int tileCount;
        private int styleRow;

        // One shrink step: the gallery to this many tiles, a group's names off, or commands into their group's ⋯.
        private sealed class Step
        {
            public int Tiles;
            public Element Bare;
            public readonly List<Element> Gone = new List<Element>();
        }

        // The symbol grid, ten a row: Greek, operators and relations, sets and logic, arrows, then marks and money.
        private static readonly string[] Symbols =
        {
            "α", "β", "γ", "δ", "ε", "θ", "λ", "μ", "π", "σ",
            "τ", "φ", "ψ", "ω", "Γ", "Δ", "Θ", "Π", "Σ", "Ω",
            "±", "×", "÷", "≠", "≈", "≤", "≥", "∞", "√", "°",
            "∑", "∏", "∫", "∂", "∇", "∈", "∉", "⊂", "⊆", "∅",
            "∪", "∩", "∀", "∃", "¬", "∧", "∨", "→", "←", "↔",
            "⇒", "⇔", "↑", "↓", "©", "®", "™", "€", "£", "…",
        };

        // The table picker's size, as Word's: 10 columns by 8 rows.
        private const int GridCols = 10;
        private const int GridRows = 8;

        private void BuildSteps()
        {
            this.AddStep(3, null);
            this.AddStep(0, this.groups[5]);
            this.AddStep(0, this.groups[1]);
            this.AddStep(0, null, this.marks[7], this.clear);
            if (this.inserts) this.AddStep(0, null, this.equation, this.chemistry, this.image, this.line, this.symbol);
            if (this.equationOnly) this.AddStep(0, null, this.equation, this.line);
            this.AddStep(0, null, this.cut, this.copy);
            this.AddStep(0, null, this.marks[3], this.marks[4], this.marks[5]);
        }

        private void AddStep(int tiles, Element bare, params Element[] gone)
        {
            var step = new Step();
            step.Tiles = tiles;
            step.Bare = bare;
            for (var i = 0; i < gone.Length; i++) step.Gone.Add(gone[i]);
            this.steps.Add(step);
        }

        private void LayoutSoon()
        {
            if (this.layoutPending) return;
            this.layoutPending = true;
            Globals.SetTimeout(() =>
            {
                this.layoutPending = false;
                if (this.mounted && DomShims.Width(this.bar) != this.width) this.Layout();
            }, 0);
        }

        // Lays the bar out for its width: the full toolbar, after as many steps as it needs, or the mini one.
        private void Layout()
        {
            if (!this.mounted) return;
            this.menu.Close(false);
            this.width = DomShims.Width(this.bar);
            for (var i = 0; i < this.buttons.Count; i++) this.buttons[i].ClassList.Remove("ed-gone");
            for (var i = 0; i < this.groups.Count; i++) this.groups[i].ClassList.Remove("ed-bare");
            this.tileCount = Math.Min(4, this.tiles.Count);
            this.SetMini(false);
            this.autoMini = false;
            this.Draw();
            if (this.width > 0 && !this.preferMini)
            {
                var applied = 0;
                while (applied < this.steps.Count && DomShims.Overflows(this.bar)) this.Apply(this.steps[applied++]);
                while (applied == 0 && this.tileCount < this.tiles.Count)
                {
                    this.tileCount++;
                    this.Draw();
                    if (!DomShims.Overflows(this.bar)) continue;
                    this.tileCount--;
                    this.Draw();
                    break;
                }

                this.autoMini = DomShims.Overflows(this.bar);
            }

            this.SetMini(this.preferMini || this.autoMini);
        }

        private void Apply(Step step)
        {
            if (step.Tiles > 0) this.tileCount = Math.Min(step.Tiles, this.tileCount);
            if (step.Bare != null) step.Bare.ClassList.Add("ed-bare");
            for (var i = 0; i < step.Gone.Count; i++) step.Gone[i].ClassList.Add("ed-gone");
            this.Draw();
        }

        private void SetMini(bool mini)
        {
            this.bar.ClassList.Remove(mini ? "ed-full" : "ed-mini");
            this.bar.ClassList.Add(mini ? "ed-mini" : "ed-full");
            this.mode.InnerHTML = "";
            ToolbarIcons.Put(this.mode, mini ? ToolbarIcons.Down : ToolbarIcons.Up, 16);
            var title = mini ? "Show the full toolbar" : "Show the one-row toolbar";
            this.mode.SetAttribute("title", title);
            this.mode.SetAttribute("aria-label", title);

            // Too narrow for the full toolbar, there is nothing to switch to.
            if (this.autoMini) this.mode.SetAttribute("hidden", "hidden");
            else this.mode.RemoveAttribute("hidden");
        }

        private void ToggleMode()
        {
            this.preferMini = !this.preferMini;
            this.Layout();
            this.mode.Focus();
        }

        // The gallery's tiles of the current row, and each group's ⋯ while it holds a command.
        private void Draw()
        {
            var rows = (this.tiles.Count + this.tileCount - 1) / this.tileCount;
            this.styleRow = (this.styleRow % rows + rows) % rows;
            // The last row ends at the last style, so it shows as many tiles as the others.
            var from = Math.Min(this.styleRow * this.tileCount, this.tiles.Count - this.tileCount);
            for (var i = 0; i < this.tiles.Count; i++)
            {
                if (i >= from && i < from + this.tileCount) this.tiles[i].ClassList.Remove("ed-off");
                else this.tiles[i].ClassList.Add("ed-off");
            }

            Flag(this.styleUp, "aria-disabled", rows < 2);
            Flag(this.styleDown, "aria-disabled", rows < 2);
            for (var g = 0; g < this.groups.Count; g++)
            {
                var dots = this.groups[g].QuerySelector(".ed-dots");
                if (dots == null) continue;
                if (this.Gone(this.groups[g]).Count > 0) dots.RemoveAttribute("hidden");
                else dots.SetAttribute("hidden", "hidden");
            }
        }

        private void StepStyles(int by)
        {
            this.styleRow += by;
            this.Draw();
        }

        // The group's commands a step moved into its ⋯, in their order.
        private List<Element> Gone(Element group)
        {
            var gone = new List<Element>();
            for (var i = 0; i < this.buttons.Count; i++)
            {
                var button = this.buttons[i];
                if (button.ClassList.Contains("ed-gone") && group.Contains(button)) gone.Add(button);
            }

            return gone;
        }

        private void OpenGroup(Element dots)
        {
            if (this.Toggled(dots)) return;
            var group = dots.Closest(".ed-grp");
            var menu = this.menu.Start(dots, "toolbar-menu", "ed-menu-list");
            var gone = this.Gone(group);
            for (var i = 0; i < gone.Count; i++) this.Entry(menu, gone[i], this.Under(dots, menu, gone[i]));
            this.menu.Show();
        }

        // The mini toolbar's ⋯: every command its row does not show, but the inserts, a line between groups.
        private void OpenMore(Element more)
        {
            if (this.Toggled(more)) return;
            var menu = this.menu.Start(more, "toolbar-menu", "ed-menu-list");
            Element last = null;
            for (var i = 0; i < this.buttons.Count; i++)
            {
                var button = this.buttons[i];
                var list = button.ClassList;
                if (!list.Contains("ed-cmd") || list.Contains("ed-m") || list.Contains("ed-ins")) continue;
                var group = button.Closest(".ed-grp");
                if (last != null && group != last) Add(menu, "div", null, null).ClassName = "ed-menu-sep";
                last = group;
                this.Entry(menu, button, this.Under(more, menu, button));
            }

            this.menu.Show();
        }

        // Paste's menu once Cut and Copy have gone into it.
        private void OpenPaste()
        {
            if (this.Toggled(this.paste)) return;
            var menu = this.menu.Start(this.paste, "toolbar-menu", "ed-menu-list");
            this.Entry(menu, this.paste, this.PasteClipboard);
            this.Entry(menu, this.cut, null);
            this.Entry(menu, this.copy, null);
            this.menu.Show();
        }

        private void OpenInserts(Element insert)
        {
            if (this.Toggled(insert)) return;
            var menu = this.menu.Start(insert, "toolbar-menu", "ed-menu-list");
            // Edit mode's toolbar (equation only) has no table, image, chemistry or symbol.
            if (this.table != null) this.Entry(menu, this.table, this.Under(insert, menu, this.table));
            this.Entry(menu, this.equation, null);
            if (this.image != null) this.Entry(menu, this.image, null);
            if (this.chemistry != null) this.Entry(menu, this.chemistry, null);
            this.Entry(menu, this.line, null);
            if (this.symbol != null) this.Entry(menu, this.symbol, this.Under(insert, menu, this.symbol));
            this.menu.Show();
        }

        // Word's table picker: a grid of GridCols by GridRows cells under its opener. Pointing at a cell, or moving to it
        // with the arrows, marks the cells up to it and names the size; a click or Enter inserts that table.
        private void OpenTableGrid(Element opener)
        {
            if (this.Toggled(opener)) return;
            var menu = this.menu.Start(opener, "toolbar-table-menu", "ed-menu-grid");
            this.menu.Columns = GridCols;
            var label = Add(menu, "div", "toolbar-table-size", "Insert table");
            label.ClassName = "ed-grid-label";
            var grid = Add(menu, "div", null, null);
            grid.ClassName = "ed-grid";
            for (var r = 1; r <= GridRows; r++)
            {
                for (var c = 1; c <= GridCols; c++) this.GridCell(grid, r, c);
            }

            Action<Element, ElementEvent> mark = (element, evt) => Mark(grid, label, ((Element)evt.Target).Closest("[data-rows]"));
            grid.Bind("mouseover", mark);
            grid.Bind("focusin", mark);
            this.menu.Show();
        }

        // A menu's line for a command that opens a menu of its own (Table, Symbol, Numbering, Bullet Library, Multilevel List): that menu
        // opens under the opener of this one, which shows, as the command's own button is folded away. Null for any
        // other command (its line runs the button).
        private Action Under(Element opener, Element menu, Element source)
        {
            if (source == this.table) return () => this.Later(opener, menu, this.OpenTableGrid);
            if (source == this.symbol) return () => this.Later(opener, menu, this.OpenSymbols);
            if (source == this.list) return () => this.Later(opener, menu, this.OpenNumbering);
            if (source == this.bulletMenu) return () => this.Later(opener, menu, this.OpenBullets);
            if (source == this.multilevel) return () => this.Later(opener, menu, this.OpenMultilevel);
            return null;
        }

        // It opens once this menu has closed (the click that chose it would close it), under the opener, with the focus
        // in it when the menu had the focus (a key chose it). An opener a layout folded away or an unmount took by then
        // opens nothing.
        private void Later(Element opener, Element menu, Action<Element> open)
        {
            var keyed = menu.Contains(Window.Instance.Document.ActiveElement);
            Globals.SetTimeout(() =>
            {
                if (!this.mounted || !this.bar.Contains(opener) || DomShims.Width(opener) <= 0) return;
                if (keyed) opener.Focus();
                open(opener);
            }, 0);
        }

        // Word's Symbol menu: the symbols people type most and a keyboard has not, a grid of GridCols per row. Arrows
        // walk it as the table grid's; a click or Enter types the symbol at the caret, as a key would.
        private void OpenSymbols(Element opener)
        {
            if (this.Toggled(opener)) return;
            var menu = this.menu.Start(opener, "toolbar-symbol-menu", "ed-menu-grid");
            this.menu.Columns = GridCols;
            var grid = Add(menu, "div", null, null);
            grid.ClassName = "ed-sym";
            foreach (var symbol in Symbols) this.SymbolCell(grid, symbol);
            this.menu.Show();
        }

        // One symbol of the grid. Its own method for the closure (achieveai/NScript#176).
        private void SymbolCell(Element grid, string symbol)
        {
            var cell = this.menu.Item(grid, "toolbar-symbol-cell", () => this.Run(Commands.Type(symbol)));
            cell.ClassList.Add("ed-sym-cell");
            cell.TextContent = symbol;
            cell.SetAttribute("title", symbol);
            cell.SetAttribute("aria-label", symbol);
        }

        // One cell of the grid: a table of rows by cols. Its own method for the closure (achieveai/NScript#176).
        private void GridCell(Element grid, int rows, int cols)
        {
            var cell = this.menu.Item(grid, "toolbar-table-cell", () => this.Run(Commands.Table(rows, cols)));
            cell.ClassList.Add("ed-grid-cell");
            cell.SetAttribute("data-rows", rows.ToString());
            cell.SetAttribute("data-cols", cols.ToString());
            cell.SetAttribute("aria-label", cols + " × " + rows + " table");
        }

        // Marks the cells up to the one at (rows and columns from the top left) and names its size in the label.
        private static void Mark(Element grid, Element label, Element at)
        {
            if (at == null) return;
            var cells = grid.QuerySelectorAll("[data-rows]");
            var hit = -1;
            for (var k = 0; k < cells.Length; k++) if (cells[k].As<Element>() == at) hit = k;
            if (hit < 0) return;

            var row = 0;
            var col = hit;
            while (col >= GridCols)
            {
                col -= GridCols;
                row++;
            }

            var i = 0;
            for (var r = 0; r < GridRows; r++)
            {
                for (var c = 0; c < GridCols; c++)
                {
                    var cell = cells[i++].As<Element>();
                    if (r <= row && c <= col) cell.ClassList.Add("ed-on");
                    else cell.ClassList.Remove("ed-on");
                }
            }

            label.TextContent = (col + 1) + " × " + (row + 1) + " table";
        }

        // Every style as a tile, in a card under the gallery's ⋯.
        private void OpenStyles(Element all)
        {
            if (this.Toggled(all)) return;
            var menu = this.menu.Start(all, "toolbar-styles-menu", "ed-menu-tiles");
            for (var i = 0; i < this.tiles.Count; i++)
            {
                var item = this.Entry(menu, this.tiles[i], null);
                item.ClassName = this.tiles[i].ClassName.Replace(" ed-off", "") + " ed-menu-item";
                Flag(item, "aria-checked", this.tiles[i].GetAttribute("aria-pressed") == "true");
            }

            this.menu.Show();
        }

        // Word's Numbering Library: a tile per numbering, None first, each showing its first three markers beside
        // lines of text. Four tiles a row; the arrows walk them as a grid.
        private void OpenNumbering(Element opener)
        {
            if (this.Toggled(opener)) return;
            var menu = this.menu.Start(opener, "toolbar-list-menu", "ed-menu-lib");
            Add(menu, "div", null, "Numbering Library").ClassName = "ed-lib-title";
            var grid = Add(menu, "div", null, null);
            grid.ClassName = "ed-lib ed-lib-num";
            this.menu.Columns = 4;
            this.ListItem(grid, 0);
            for (var i = 2; i < ListValues.Length; i++) this.ListItem(grid, i);
            this.menu.Show();
        }

        // Word's Bullet Library: None, then a tile per bullet style showing its glyph. The arrows walk the row.
        private void OpenBullets(Element opener)
        {
            if (this.Toggled(opener)) return;
            var menu = this.menu.Start(opener, "toolbar-bullets-menu-list", "ed-menu-lib");
            Add(menu, "div", null, "Bullet Library").ClassName = "ed-lib-title";
            var grid = Add(menu, "div", null, null);
            grid.ClassName = "ed-lib ed-lib-bullet";
            this.menu.Columns = SpecTable.Bullets.Length + 1;
            this.BulletItem(grid, "", "None");
            for (var i = 0; i < SpecTable.Bullets.Length; i++) this.BulletItem(grid, SpecTable.Bullets[i], SpecTable.BulletGlyphs[i]);
            this.menu.Show();
        }

        // Word's Multilevel List Library: None, then a tile per outline (SpecTable.Outlines), each showing its first three
        // levels' markers, a level deeper each line. Four tiles a row; the arrows walk them as a grid.
        private void OpenMultilevel(Element opener)
        {
            if (this.Toggled(opener)) return;
            var menu = this.menu.Start(opener, "toolbar-multilevel-menu", "ed-menu-lib");
            Add(menu, "div", null, "Multilevel List Library").ClassName = "ed-lib-title";
            var grid = Add(menu, "div", null, null);
            grid.ClassName = "ed-lib ed-lib-outline";
            this.menu.Columns = 4;
            this.OutlineItem(grid, -1);
            for (var i = 0; i < SpecTable.Outlines.Length; i++) this.OutlineItem(grid, i);
            this.menu.Show();
        }

        // Outline i's tile (-1 for None); checked when the list at the caret follows it. Its own method for the closure.
        private void OutlineItem(Element grid, int i)
        {
            var value = OutlineValue(i);
            var item = this.menu.Item(grid, "toolbar-multilevel-item", () => this.Run(Commands.Outline(i)));
            item.SetAttribute("data-value", value);
            item.SetAttribute("role", "menuitemradio");
            item.ClassList.Add("ed-lib-tile");
            Flag(item, "aria-checked", this.multilevel.GetAttribute("data-value") == value);
            if (i < 0)
            {
                item.SetAttribute("aria-label", "None");
                Add(item, "span", null, "None").ClassName = "ed-lib-none";
                return;
            }

            var label = "";
            for (var level = 1; level <= 3; level++)
            {
                var marker = Marker(SpecTable.OutlineAt(i, level), level);
                label += (level > 1 ? " " : "") + marker;
                var line = Add(item, "span", null, null);
                line.ClassName = "ed-lib-line";
                line.Style.SetProperty("padding-left", ((level - 1) * 10) + "px");
                Add(line, "span", null, marker).ClassName = "ed-lib-mark";
                Add(line, "span", null, null).ClassName = "ed-lib-bar";
            }

            item.SetAttribute("aria-label", label);
        }

        // Outline i's values, a level each, as its tile's data-value ("number a. i."); "" for none (below 0).
        private static string OutlineValue(int i)
        {
            return i < 0 ? "" : SpecTable.OutlineName(i);
        }

        // The first marker list value draws at a level: a bullet's glyph (Word's default by level), legal's 1.1., else
        // the counter's first value and the suffix.
        private static string Marker(string value, int level)
        {
            if (value == SpecTable.Legal)
            {
                var text = "1";
                for (var k = 1; k < level; k++) text += ".1";
                return text + ".";
            }

            if (value == "bullet") return level % 3 == 1 ? "•" : level % 3 == 2 ? "◦" : "▪";
            for (var k = 0; k < SpecTable.Bullets.Length; k++) if (SpecTable.Bullets[k] == value) return SpecTable.BulletGlyphs[k];
            return SpecTable.CounterOf(value) + SpecTable.SuffixOf(value);
        }

        // A bullet style's tile; checked when the selection has it. Its own method for the closure.
        private void BulletItem(Element grid, string value, string glyph)
        {
            var item = this.menu.Item(grid, "toolbar-bullet-item", () => this.Run(Commands.ListStyle(value.Length == 0 ? null : value)));
            item.SetAttribute("data-value", value);
            item.SetAttribute("role", "menuitemradio");
            item.SetAttribute("aria-label", value.Length == 0 ? "None" : value);
            item.ClassList.Add("ed-lib-tile");
            Flag(item, "aria-checked", this.list.GetAttribute("data-value") == value);
            Add(item, "span", null, glyph).ClassName = value.Length == 0 ? "ed-lib-none" : "ed-lib-glyph";
        }

        // A second press on the button whose menu is open closes it.
        private bool Toggled(Element opener)
        {
            if (this.menu.Opener != opener) return false;
            this.menu.Close(false);
            return true;
        }

        // List value i's tile in the Numbering Library: its first three markers, each beside a line of text, as
        // Word draws them; "None" alone for no list. Checked when the selection has it. Its own method for the closure.
        private void ListItem(Element grid, int i)
        {
            var value = ListValues[i];
            var item = this.menu.Item(grid, "toolbar-list-item", () => this.Run(Commands.ListStyle(value.Length == 0 ? null : value)));
            item.SetAttribute("data-value", value);
            item.SetAttribute("role", "menuitemradio");
            item.SetAttribute("aria-label", ListLabels[i]);
            item.ClassList.Add("ed-lib-tile");
            Flag(item, "aria-checked", this.list.GetAttribute("data-value") == value);
            if (value.Length == 0)
            {
                Add(item, "span", null, "None").ClassName = "ed-lib-none";
                return;
            }

            var markers = ListLabels[i].Split(' ');
            for (var k = 0; k < markers.Length; k++)
            {
                var line = Add(item, "span", null, null);
                line.ClassName = "ed-lib-line";
                Add(line, "span", null, markers[k]).ClassName = "ed-lib-mark";
                Add(line, "span", null, null).ClassName = "ed-lib-bar";
            }
        }

        // A menu's line for a toolbar button: its icon (or text label), its name and its key; it runs the button, or run.
        private Element Entry(Element menu, Element source, Action run)
        {
            var item = this.menu.Item(menu, "toolbar-menu-item", run ?? (Action)(() => this.Activate(source)));
            item.SetAttribute("data-for", source.GetAttribute("data-test"));
            var label = source.GetAttribute("data-label");
            if (label == null)
            {
                item.TextContent = source.TextContent;
                return item;
            }

            var icon = source.QuerySelector("svg");
            if (icon != null) item.AppendChild(icon.CloneNode(true));
            else
            {
                var glyph = Add(item, "span", null, source.TextContent);
                glyph.ClassName = "ed-menu-glyph " + (source.GetAttribute("data-look") ?? "");
            }

            Add(item, "span", null, label).ClassName = "ed-menu-label";
            var key = source.GetAttribute("data-key");
            if (key != null) Add(item, "span", null, key).ClassName = "ed-menu-key";
            return item;
        }
    }
}
