namespace Editor.Control.View
{
    using System.Web.Html;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// Draws an equation as KaTeX's MathML (EquationMath.Drawn), which Chromium draws with no KaTeX CSS, or KaTeX's own
    /// red error span for a source it cannot read. Without awb-richtext.js, the source as code. An empty source draws
    /// nothing: the page's CSS keeps the island a box that can be picked. A Display equation (its props carry
    /// SpecTable.Display only where the view marks it data-display) is math display="block": Chromium draws it in display
    /// style. The demo pages and the product share it.
    /// Two things Chromium's MathML leaves out are put in here. Its generic <c>math</c> font may have no MATH table
    /// (on Windows it does not), and then no bracket stretches to a matrix: the drawing names the math fonts first.
    /// It reads no columnalign or columnspacing: each table cell gets its column's alignment and the gap before it, so an
    /// aligned environment lines its = up with no gap beside them.
    /// </summary>
    public sealed class EquationRenderer : IIslandRenderer
    {
        // Fonts with a MATH table, the system's first, then the generic one.
        private const string Fonts = "\"Cambria Math\", \"STIX Two Math\", \"Latin Modern Math\", math";

        public void Draw(Element root, string source, Props props)
        {
            if (source.Length == 0) return;

            var math = EquationMath.Drawn(source);
            if (math == null)
            {
                math = Window.Instance.Document.CreateElement("code");
                math.TextContent = source;
            }

            if (math.TagName.ToLowerCase() == "math")
            {
                math.Style.SetProperty("font-family", Fonts);
                Columns(math);
            }

            if (props.Get(SpecTable.Display) != null && math.TagName.ToLowerCase() == "math") math.SetAttribute("display", "block");
            root.AppendChild(math);
        }

        // Each table's columnalign and columnspacing on its cells: a cell's alignment is its column's (the last listed
        // for the rest), and the gap before it the spacing after the column before.
        private static void Columns(Element math)
        {
            var tables = math.QuerySelectorAll("mtable");
            for (var t = 0; t < tables.Length; t++)
            {
                var table = tables[t].As<Element>();
                var aligns = (table.GetAttribute("columnalign") ?? "").Split(' ');
                var spacing = table.GetAttribute("columnspacing");
                var gaps = (spacing ?? "").Split(' ');
                for (var r = 0; r < table.Children.Length; r++)
                {
                    var row = table.Children[r].As<Element>();
                    for (var k = 0; k < row.Children.Length; k++)
                    {
                        var cell = row.Children[k].As<Element>();
                        var align = aligns[k < aligns.Length ? k : aligns.Length - 1];
                        if (align.Length > 0) cell.Style.SetProperty("text-align", align);
                        if (spacing == null) continue;

                        // Between columns only: the table's outer padding stays, so brackets keep their room.
                        if (k > 0) cell.Style.SetProperty("padding-left", gaps[k - 1 < gaps.Length ? k - 1 : gaps.Length - 1]);
                        if (k < row.Children.Length - 1) cell.Style.SetProperty("padding-right", "0");
                    }
                }
            }
        }
    }
}
