namespace Editor.Core.NetTests
{
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Xunit;

    // Core runs as .NET and as script, and both must give one answer. .NET's
    // string.IndexOf(string) matches by culture (it passes over a soft hyphen), and its Trim takes
    // U+0085 and U+00A0; a browser searches unit by unit and trims U+00A0 and U+FEFF. Core searches
    // by UTF-16 unit and trims only U+0000 to U+0020, as a URL parser does and as HTML and CSS
    // whitespace is (Model/Ordinal).
    public class OrdinalTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // Fails if PropSpec.Allows finds a value by culture: "re\u00ADd" would be the palette's red
        // on .NET, and no colour in the browser.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_palette_name_with_a_soft_hyphen_inside_is_no_palette_name()
        {
            var colors = Specs.Find(SpecTable.Color);
            Assert.True(colors.Allows("red"));
            Assert.False(colors.Allows("re\u00ADd"));
        }

        // Fails if SpecTable.SafeLink finds a scheme by culture ("ht\u00ADtp://" is http:// on .NET
        // only), or trims with string.Trim: a URL parser strips only U+0000 to U+0020 ahead of the
        // scheme, so U+0085 or U+00A0 there leaves no http, https or mailto address.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_safe_link_starts_with_its_scheme_unit_by_unit_after_only_ASCII_controls_and_spaces()
        {
            Assert.False(SpecTable.SafeLink("ht\u00ADtp://x"));
            Assert.False(SpecTable.SafeLink("\u0085https://x"));
            Assert.False(SpecTable.SafeLink("\u00A0https://x"));
            Assert.True(SpecTable.SafeLink(" \thttps://x"));
            Assert.True(SpecTable.SafeLink("\u0001MAILTO:a@b.c"));
        }

        // Fails if the HTML reader looks an element's name up by culture: <i\u00AD> would read as
        // italic (a loss line) on .NET, and as no element it knows in the browser.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_element_name_with_a_soft_hyphen_is_no_element_the_reader_knows()
        {
            var read = new Html(AngleMarkup.Parse, Specs).Read("<p>a<i\u00AD>b</i\u00AD></p>");
            Assert.Empty(read.Losses);
            Assert.Equal("\nab", Reconcile.Content(read.Items));
        }

        // The trim of a style's property name (Html.Style). CSS whitespace is ASCII, so
        // "\u00A0color" is no property and a browser draws no colour. Fails if Style trims with
        // string.Trim, which takes U+00A0 on .NET and in the browser.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_style_property_name_is_trimmed_of_ASCII_whitespace_only()
        {
            var html = new Html(AngleMarkup.Parse, Specs);
            Assert.Equal("red", html.Read("<p><span style=\" color:red\">x</span></p>").Items[1].Props.Get(SpecTable.Color));
            Assert.Null(html.Read("<p><span style=\"\u00A0color:red\">x</span></p>").Items[1].Props.Get(SpecTable.Color));
        }

        // Html.BlockAt (the blocks a refusal names): the text between an li tag and the next
        // tag is blank only when it is ASCII whitespace, as it is to the reader (Html.White). A
        // literal U+00A0 there is text, so the p after it is a block of its own in both. Fails if
        // BlockAt trims with string.Trim (U+00A0 is blank to it on .NET and in the browser): its
        // count then differs from the reader's, and a refusal names the wrong block.
        [Fact]
        [Trait("Priority", "P1")]
        public void BlockAt_counts_the_blocks_the_reader_reads_when_an_item_starts_with_a_no_break_space()
        {
            var html = new Html(AngleMarkup.Parse, Specs);
            foreach (var space in new[] { " ", "\u00A0" })
            {
                var read = html.Read("<ul><li>" + space + "<p>x</p></li></ul>");
                var breaks = 0;
                foreach (var item in read.Items) if (item.Kind == ItemKind.Break) breaks++;
                var label = space == "\u00A0" ? "U+00A0" : "an ASCII space";
                Assert.True(breaks == read.BlockAt.Count, "with " + label + " the reader reads " + breaks + " blocks, BlockAt finds " + read.BlockAt.Count);
            }
        }
    }
}
