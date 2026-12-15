namespace Editor.Control.View
{
    using System;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Formats;
    using Editor.Core.Model;

    /// <summary>
    /// The popover's Symbols or Templates panel (<see cref="Galleries"/>): a heading and a grid of buttons per group.
    /// A press keeps the focus, and so the caret, in the source box; a click hands its entry to the popover, which puts
    /// it at the caret. A key that runs a button (Enter, Space) says so, so the focus can stay on it for the next one. An equation template shows drawn, a symbol as itself, a SMILES template by name; each button's
    /// title names it and its source.
    /// </summary>
    internal static class IslandGallery
    {
        /// <summary>A panel of groups for the popover; <paramref name="put"/> gets each clicked entry, its group, and whether a key ran it.</summary>
        public static Element Build(string kind, GalleryGroup[] groups, IslandRenderers renderers, Action<GalleryEntry, GalleryGroup, bool> put)
        {
            var document = Window.Instance.Document;
            var panel = document.CreateElement("div");
            panel.SetAttribute("data-test", "island-gallery");
            panel.SetAttribute("data-kind", kind);
            panel.SetAttribute("class", "ed-gallery");
            for (var g = 0; g < groups.Length; g++)
            {
                var head = document.CreateElement("div");
                head.SetAttribute("class", "ed-gallery-head");
                head.TextContent = groups[g].Name;
                panel.AppendChild(head);
                var grid = document.CreateElement("div");
                grid.SetAttribute("class", "ed-gallery-grid" + (kind == "symbols" ? " ed-gallery-symbols" : groups[g].Rows ? " ed-gallery-rows" : ""));
                grid.SetAttribute("role", "group");
                grid.SetAttribute("aria-label", groups[g].Name);
                panel.AppendChild(grid);
                for (var e = 0; e < groups[g].Entries.Length; e++) Cell(grid, kind, groups[g], groups[g].Entries[e], renderers, put);
            }

            return panel;
        }

        // One button. Its own method for the closure (achieveai/NScript#176).
        private static void Cell(Element grid, string kind, GalleryGroup group, GalleryEntry entry, IslandRenderers renderers, Action<GalleryEntry, GalleryGroup, bool> put)
        {
            var document = Window.Instance.Document;
            var cell = document.CreateElement("button");
            cell.SetAttribute("type", "button");
            cell.SetAttribute("data-test", "island-gallery-item");
            cell.SetAttribute("data-name", entry.Name);
            cell.SetAttribute("class", "ed-gallery-item");
            var text = GalleryEntry.Plain(entry.Text);
            if (entry.Tex != null) cell.SetAttribute("data-tex", GalleryEntry.Plain(entry.Tex));
            var source = entry.Tex == null ? text : GalleryEntry.Plain(entry.Tex);
            cell.SetAttribute("title", kind == "symbols" ? text + "  " + source : entry.Name + ": " + source);
            cell.SetAttribute("aria-label", kind == "symbols" ? text + " " + source : entry.Name);
            if (kind == "symbols")
            {
                cell.TextContent = text;
            }
            else if (entry.Tex != null && renderers.Has(Markdown.Equation))
            {
                // A whole equation's row names it, as Word's Equation menu does.
                if (group.Rows)
                {
                    var name = document.CreateElement("span");
                    name.SetAttribute("class", "ed-gallery-name");
                    name.TextContent = entry.Name;
                    cell.AppendChild(name);
                }

                // Drawn inside a span: a button takes no shadow root.
                var drawn = document.CreateElement("span");
                cell.AppendChild(drawn);
                renderers.Paint(drawn, Markdown.Equation, source, Props.Empty);
            }
            else
            {
                cell.TextContent = entry.Name;
            }

            cell.Bind("mousedown", (element, evt) => evt.PreventDefault());
            // A click a key made keeps the focus on the button, so the key puts the entry again; a press, even on the
            // button a key left focused, gives the focus back to the box.
            cell.Bind("click", (element, evt) => put(entry, group, DomShims.ByKey(evt)));
            grid.AppendChild(cell);
        }
    }
}
