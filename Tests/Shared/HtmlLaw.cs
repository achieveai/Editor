namespace Editor.Tests.Shared
{
    using System;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;

    /// <summary>
    /// s4-arch M1, the HTML round trip (R2), for slice 4 step 1: random bodies of spaces, no-break
    /// spaces, tabs, &lt;, &amp; and letters, each cleaned as every entry is; breaks and empty
    /// paragraphs; bold, palette colour and safe link runs; hidden and struck items; and a hidden
    /// first break in one seed of four (the line at -1). Since step 3 a break may carry a shape
    /// (heading, list and level, quote, align), the -1 line's hidden break too. Since slice 5
    /// step 4 an item may be an object (equation, SMILES, image, note) with a source or image
    /// props of the same units. The same law runs on .NET with AngleSharp and in the browser with
    /// DOMParser.
    /// </summary>
    public static class HtmlLaw
    {
        public const int Seeds = 200;

        private const string Units = " \u00A0\t<&ab";

        /// <summary>
        /// Null when, for this seed, the written text reads back as the same characters and breaks
        /// (the round-trip guard of an Edit), each written character with the bold, colour and
        /// link of the view item it maps to, each object with its type, source, src, alt and
        /// width (an object shows no look), and each block with its shape (align left as none);
        /// every item not hidden is written; and the read document, its objects adopted, writes
        /// as the same text. Else what broke.
        /// </summary>
        public static string Check(Func<string, IMarkupNode> parse, int seed)
        {
            var specs = SpecTable.Standard();
            var html = new Html(parse, specs);

            // Small seeds start xorshift with few bits set, so their first numbers are alike: skip those.
            var rng = new Rng(seed);
            for (var i = 0; i < 8; i++) rng.Next(2);

            var doc = new Doc();
            for (var count = rng.Next(16); count > 0; count--)
            {
                var at = doc.Open(Doc.Body).Items.Count;
                var props = rng.Next(3) == 0 ? Props.Empty.With(SpecTable.Bold, SpecTable.On) : Props.Empty;
                var color = rng.Next(4);
                if (color < 2) props = props.With(SpecTable.Color, color == 0 ? "red" : "blue");
                if (rng.Next(6) == 0) props = props.With(SpecTable.Link, "https://e.x/" + rng.Next(2).ToString());
                var hide = specs.HideKey("x." + at.ToString());
                var look = rng.Next(8);
                if (look == 0) props = props.With(hide, SpecTable.On);
                if (look == 1) props = props.With(hide, SpecTable.On).With(specs.PartnerOf(hide), SpecTable.On);
                var roll = rng.Next(Units.Length + 3);
                var item = roll < 2 ? Item.OfBreak(Shaped(props, rng))
                    : roll < Units.Length + 2 ? Item.OfChar(ParaText.Clean(Units.Substring(roll - 2, 1)), props)
                    : Drawn(doc, specs, "o." + at.ToString(), props, rng);
                new InsertOp(Doc.Body, at, new[] { item }).Apply(doc, specs, null);
            }

            // The -1 line: its hidden first break holds its shape (A3).
            if (seed % 4 == 0)
            {
                var first = Shaped(Props.Empty.With(specs.HideKey("x.first"), SpecTable.On), rng);
                for (var i = 0; i < first.Count; i++) new SetOp(Doc.Body, 0, 1, first.KeyAt(i), first.ValueAt(i)).Apply(doc, specs, null);
            }

            var body = doc.Open(Doc.Body);
            var written = html.Write(body, specs, doc);
            var parsed = html.Read(written.Text);
            var read = parsed.Items;
            var label = "seed " + seed.ToString() + ", text \"" + written.Text + "\"";
            var content = Reconcile.Content(read);
            if (content != written.Content) return label + ": reads back as \"" + content + "\", written as \"" + written.Content + "\"";

            // A SMILES is written only as a paragraph of its own; one beside other units is left
            // out with the loss line "smiles". A struck object is in a del and reads as struck.
            var shown = "";
            var starts = ParaText.Starts(body, specs);
            for (var i = 0; i < body.Items.Count; i++)
            {
                var alone = ParaText.Text(body, starts[ParaText.IndexAt(starts, i)], specs).Length == 1;
                var joined = body.Items[i].Type == "smiles" && !specs.IsHidden(body.Items[i].Props) && !alone && written.Map.IndexOf(i) < 0;
                if (body.Items[i].Kind == ItemKind.Object && specs.IsStruck(body.Items[i].Props) && written.Map.IndexOf(i) >= 0 && parsed.Struck == 0) return label + ": struck object " + i.ToString() + " reads back unstruck";
                if (joined && !written.Losses.Contains("smiles")) return label + ": SMILES " + i.ToString() + " is left out with no loss line";
                if (!specs.IsHidden(body.Items[i].Props) && !joined) shown += " " + i.ToString();
            }

            var mapped = "";
            for (var k = 0; k < read.Count; k++)
            {
                if (written.Map[k] >= 0) mapped += " " + written.Map[k].ToString();
                if (read[k].Kind == ItemKind.Break)
                {
                    // A block reads back with the shape of its head, the hidden first break on the -1 line.
                    var head = ParaText.Head(body, written.Map[k], specs);
                    var want = Shape(head < 0 ? Props.Empty : body.Items[head].Props);
                    if (!want.SameAs(Shape(read[k].Props))) return label + ": block item " + k.ToString() + " reads back unlike view item " + written.Map[k].ToString();
                    continue;
                }

                var viewItem = body.Items[written.Map[k]];
                var view = viewItem.Props;
                if (read[k].Kind == ItemKind.Object || viewItem.Kind == ItemKind.Object)
                {
                    var alike = read[k].Kind == viewItem.Kind && read[k].Type == viewItem.Type && read[k].Text == ParaText.Source(doc, Doc.Body, viewItem, specs)
                        && read[k].Props.Get("src") == view.Get("src") && read[k].Props.Get("alt") == view.Get("alt") && read[k].Props.Get("width") == view.Get("width");
                    if (!alike) return label + ": object " + k.ToString() + " reads back unlike view item " + written.Map[k].ToString();
                    continue;
                }

                var bold = (view.Get(SpecTable.Bold) != null) == (read[k].Props.Get(SpecTable.Bold) != null);
                var same = bold && view.Get(SpecTable.Color) == read[k].Props.Get(SpecTable.Color) && view.Get(SpecTable.Link) == read[k].Props.Get(SpecTable.Link);
                if (!same) return label + ": item " + k.ToString() + " reads back unlike view item " + written.Map[k].ToString();
            }

            if (shown != mapped) return label + ": shown" + shown + ", written" + mapped;

            // The read document, block 1's shape on its item 0. Struck text is in del, the
            // innermost tag, and reads back as plain text (step 3): the read document writes the
            // same text less its del tags.
            var again = Goldens.Adopted(read, specs);
            var rewritten = html.Write(again.Open(Doc.Body), specs, again).Text;
            return rewritten == written.Text.Replace("<del>", "").Replace("</del>", "") ? null : label + ": the read document writes as \"" + rewritten + "\"";
        }

        // An object at the item with this id, with props' bold, colour, link, hidden or struck: an
        // equation, a SMILES or a note with a source of 0 to 3 units in the flow it owns, or an
        // image with a safe src, maybe an alt of 1 to 2 units, maybe a width.
        private static Item Drawn(Doc doc, SpecTable specs, string id, Props props, Rng rng)
        {
            var types = new[] { "math", "smiles", "note", "image" };
            var type = types[rng.Next(types.Length)];
            if (type != "image")
            {
                var source = Drawn(rng, rng.Next(4));
                if (source.Length > 0) new InsertOp(Doc.Body + "/" + id, 1, Item.Chars(source, Props.Empty)).Apply(doc, specs, null);
                return Item.OfObject(id, type, props);
            }

            props = props.With("src", rng.Next(2) == 0 ? "images/a.png" : "data:image/png;base64,AAAA");
            if (rng.Next(2) == 0) props = props.With("alt", Drawn(rng, 1 + rng.Next(2)));
            if (rng.Next(2) == 0) props = props.With("width", (1 + rng.Next(2000)).ToString());
            return Item.OfObject(id, type, props);
        }

        // Count units of the body's set, each cleaned as every entry is.
        private static string Drawn(Rng rng, int count)
        {
            var text = "";
            for (var i = 0; i < count; i++) text += ParaText.Clean(Units.Substring(rng.Next(Units.Length), 1));
            return text;
        }

        // A break's props with a shape in one of three: a heading, a list with a level, a quote
        // and an align, each by chance. Align left is written as nothing.
        private static Props Shaped(Props props, Rng rng)
        {
            if (rng.Next(3) != 0) return props;

            var heading = rng.Next(9);
            if (heading < 6) props = props.With(SpecTable.Heading, (heading + 1).ToString());
            var list = rng.Next(3);
            if (list < 2) props = props.With(SpecTable.List, list == 0 ? "bullet" : "number");
            var level = rng.Next(3);
            if (level > 0) props = props.With(SpecTable.Level, (level + 1).ToString());
            if (rng.Next(3) == 0) props = props.With(SpecTable.Quote, SpecTable.On);
            var align = rng.Next(5);
            if (align < 3) props = props.With(SpecTable.Align, align == 0 ? "center" : align == 1 ? "right" : "left");
            return props;
        }

        // The shape HTML shows: heading, list, level, quote and align, with align left as none.
        private static Props Shape(Props props)
        {
            var shape = Props.Empty;
            var keys = new[] { SpecTable.Heading, SpecTable.List, SpecTable.Level, SpecTable.Quote, SpecTable.Align };
            for (var i = 0; i < keys.Length; i++)
            {
                var value = props.Get(keys[i]);
                if (value != null && !(keys[i] == SpecTable.Align && value == "left")) shape = shape.With(keys[i], value);
            }

            return shape;
        }
    }
}
