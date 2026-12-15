namespace Editor.Control
{
    using System.Web.Html;

    /// <summary>
    /// The toolbar's icons: line drawings stroked 1 px in the text colour, on whole and half pixels so the
    /// lines stay sharp. Small ones are 16 × 16, the big buttons' 24 × 24. Constant markup only.
    /// </summary>
    internal static class ToolbarIcons
    {
        public const string Undo = "<path d=\"M5.5 3.5 2.5 6.5l3 3\"/><path d=\"M2.5 6.5h7a4 4 0 0 1 0 8H7\"/>";
        public const string Redo = "<path d=\"M10.5 3.5l3 3-3 3\"/><path d=\"M13.5 6.5h-7a4 4 0 0 0 0 8H9\"/>";
        public const string Cut = "<circle cx=\"4.5\" cy=\"12\" r=\"2\"/><circle cx=\"11.5\" cy=\"12\" r=\"2\"/><path d=\"M6 10.6 12 2M10 10.6 4 2\"/>";
        public const string Copy = "<rect x=\"5.5\" y=\"5\" width=\"8\" height=\"9.5\" rx=\"1\"/><path d=\"M3.5 11V2.5a1 1 0 0 1 1-1H10\"/>";
        public const string Paste = "<rect x=\"2.5\" y=\"2.5\" width=\"9\" height=\"12\" rx=\"1\"/><rect x=\"5\" y=\"1.2\" width=\"4\" height=\"2.6\" rx=\".6\" class=\"ed-ink-bg\"/><rect x=\"7.5\" y=\"7\" width=\"6.5\" height=\"7.5\" rx=\".8\" class=\"ed-ink-bg\"/>";
        public const string Sup = "<path d=\"M2 5l6 8M8 5l-6 8\"/><path d=\"M10.5 3.5a1.5 1.5 0 1 1 2.6 1L10.5 7h3\"/>";
        public const string Sub = "<path d=\"M2 3l6 8M8 3l-6 8\"/><path d=\"M10.5 10.5a1.5 1.5 0 1 1 2.6 1L10.5 14h3\"/>";
        public const string Highlight = "<path d=\"M9.5 2.5l4 4-5.5 5.5H4v-4z\"/><path d=\"M4 12l-2 2h4\"/><rect x=\"1.5\" y=\"14\" width=\"13\" height=\"1.6\" fill=\"#ffd400\" stroke=\"none\"/>";
        public const string Code = "<path d=\"M5.5 4 1.5 8l4 4M10.5 4l4 4-4 4\"/>";
        public const string Clear = "<path d=\"M3 3.5h8M7 3.5 5 12.5\"/><path d=\"M10 9.5l4 4M14 9.5l-4 4\"/>";
        public const string Bullets = "<circle cx=\"2.8\" cy=\"4\" r=\"1\" fill=\"currentColor\" stroke=\"none\"/><circle cx=\"2.8\" cy=\"8\" r=\"1\" fill=\"currentColor\" stroke=\"none\"/><circle cx=\"2.8\" cy=\"12\" r=\"1\" fill=\"currentColor\" stroke=\"none\"/><path d=\"M6 4h8M6 8h8M6 12h8\"/>";
        public const string Multilevel = "<circle cx=\"2.5\" cy=\"3.5\" r=\"1.1\" fill=\"currentColor\" stroke=\"none\"/><circle cx=\"5.5\" cy=\"8\" r=\"1\"/><rect x=\"7.6\" y=\"11.6\" width=\"1.8\" height=\"1.8\" fill=\"currentColor\" stroke=\"none\"/><path d=\"M5 3.5h9M8 8h6M11 12.5h3\"/>";
        public const string Numbering = "<path d=\"M6 4h8M6 8h8M6 12h8\"/><path d=\"M2 2.5 3 2v3.5M2 7.5c.5-.7 2-.6 1.8.4L2 10h2M2 11.8c.6-.5 1.9-.4 1.9.4 0 .5-.5.7-1 .7.6 0 1.1.3 1.1.8 0 .9-1.4 1-2 .4\" stroke-width=\".8\"/>";
        public const string Outdent = "<path d=\"M2 2.5h12M7 6.5h7M7 9.5h7M2 13.5h12\"/><path d=\"M4.5 6 2.5 8l2 2\"/>";
        public const string Indent = "<path d=\"M2 2.5h12M7 6.5h7M7 9.5h7M2 13.5h12\"/><path d=\"M2.5 6l2 2-2 2\"/>";
        public const string Quote = "<path fill=\"currentColor\" stroke=\"none\" d=\"M2 9.5C2 6.5 3.5 4.5 6.5 4v1.6C5 6 4.4 7 4.3 8H6.5v4.5H2zM9 9.5C9 6.5 10.5 4.5 13.5 4v1.6C12 6 11.4 7 11.3 8h2.2v4.5H9z\"/>";
        public const string Table = "<rect x=\"1.5\" y=\"2.5\" width=\"13\" height=\"11\" rx=\"1\"/><path d=\"M1.5 6.5h13M1.5 10.5h13M5.5 2.5v11M10.5 2.5v11\"/>";
        public const string Image = "<rect x=\"1.5\" y=\"2.5\" width=\"13\" height=\"11\" rx=\"1\"/><circle cx=\"5.2\" cy=\"6\" r=\"1.3\"/><path d=\"M2 12.5l4.2-4.2 3 3 2-2 3.3 3.2\"/>";
        public const string Equation = "<path d=\"M2 4.5c.6-1 1.4-1.3 2.4-1.3h9.6\"/><path d=\"M6 3.2v4.3c0 2.4-.7 4.3-2.3 5.3\"/><path d=\"M10.3 3.2v7.3c0 1.4.6 2 1.6 2 .8 0 1.4-.4 1.8-1\"/>";
        public const string Symbol = "<path d=\"M2.5 13H6v-1.4a4.6 4.6 0 1 1 4 0V13h3.5\"/>";
        public const string Rule = "<path d=\"M3 4.5h10M3 11.5h10\" stroke-opacity=\".4\"/><path d=\"M1.5 8h13\"/>";
        public const string Link = "<path d=\"M6.6 9.4a3 3 0 0 0 4.3 0l2.2-2.2a3 3 0 0 0-4.3-4.3l-1 1\"/><path d=\"M9.4 6.6a3 3 0 0 0-4.3 0L2.9 8.8a3 3 0 0 0 4.3 4.3l1-1\"/>";

        // Toluene's skeletal formula (Cc1ccccc1): a benzene ring, its three inner double bonds, and the methyl bond.
        public const string Chemistry = "<path d=\"M6.2 5 10.36 7.4 10.36 12.2 6.2 14.6 2.04 12.2 2.04 7.4Z\"/><path d=\"M6.51 6.57 8.84 7.91M8.84 11.69 6.51 13.03M3.24 11.14 3.24 8.46\"/><path d=\"M10.36 7.4 13.96 5.3\"/>";
        public const string More = "<g fill=\"currentColor\" stroke=\"none\"><circle cx=\"3\" cy=\"8\" r=\"1.3\"/><circle cx=\"8\" cy=\"8\" r=\"1.3\"/><circle cx=\"13\" cy=\"8\" r=\"1.3\"/></g>";
        public const string Plus = "<path d=\"M8 3v10M3 8h10\"/>";
        public const string Down = "<path d=\"M3.5 6l4.5 4.5L12.5 6\"/>";
        public const string Up = "<path d=\"M3.5 10l4.5-4.5 4.5 4.5\"/>";

        public const string BigTable = "<rect x=\"2.5\" y=\"3.5\" width=\"19\" height=\"17\" rx=\"1.5\"/><path d=\"M2.5 9.5h19M2.5 15.5h19M8.5 3.5v17M15.5 3.5v17\"/>";
        public const string BigImage = "<rect x=\"2.5\" y=\"4.5\" width=\"19\" height=\"15\" rx=\"1.5\"/><circle cx=\"8\" cy=\"9.5\" r=\"2\"/><path d=\"M3 18l5.5-5.5 4.5 4.5 3-3 5 5\"/>";
        public const string BigPaste = "<rect x=\"3.5\" y=\"3.5\" width=\"13\" height=\"17\" rx=\"1.5\"/><rect x=\"7.5\" y=\"2\" width=\"5\" height=\"3.5\" rx=\"1\" class=\"ed-ink-bg\"/><rect x=\"11.5\" y=\"10.5\" width=\"9\" height=\"11\" rx=\"1\" class=\"ed-ink-bg\"/>";

        /// <summary>Puts an icon of this size (16 or 24) first in the element; its title names it for a reader.</summary>
        public static void Put(Element element, string shapes, int size)
        {
            var box = size.ToString();
            var holder = Window.Instance.Document.CreateElement("span");
            holder.InnerHTML = "<svg viewBox=\"0 0 " + box + " " + box + "\" width=\"" + box + "\" height=\"" + box + "\" fill=\"none\" stroke=\"currentColor\""
                + " stroke-width=\"1\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\">" + shapes + "</svg>";
            element.InsertBefore(holder.FirstChild, element.FirstChild);
        }
    }
}
