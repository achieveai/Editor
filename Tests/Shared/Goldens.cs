namespace Editor.Tests.Shared
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;

    /// <summary>
    /// s4-arch "Goldens": fixed documents and the exact text each format gives for them. Both
    /// runners check the same cases: .NET reads HTML with AngleSharp, the browser with DOMParser.
    /// </summary>
    public static class Goldens
    {
        /// <summary>G1's HTML: every slice-3 row, as the step-3 rows showed it (s4-arch M5).</summary>
        public const string G1Html =
            "<h1>Title</h1>\n" +
            "<ul>\n" +
            "<li>one</li>\n" +
            "<ul>\n" +
            "<li>two</li>\n" +
            "</ul>\n" +
            "</ul>\n" +
            "<ol>\n" +
            "<li>first</li>\n" +
            "</ol>\n" +
            "<blockquote>\n" +
            "<p>said</p>\n" +
            "</blockquote>\n" +
            "<p style=\"text-align:center\">mid</p>\n" +
            "<p><a href=\"https://example.com\">site</a></p>\n" +
            "<p>a &nbsp;b &lt;&amp; <b>B</b><span style=\"color:red\">r</span><b><span style=\"color:blue\">x</span></b><del>z</del></p>\n" +
            "<p></p>\n" +
            "<p style=\"margin-left:2em\">in</p>\n" +
            "<p>left</p>\n" +
            "<ul>\n" +
            "<li><h2>hl</h2></li>\n" +
            "</ul>\n" +
            "<p>bad</p>";

        /// <summary>What G1's writer cannot write: the stored javascript: link (F-C).</summary>
        public const string G1WriteLosses = "link javascript:";

        /// <summary>
        /// G1's HTML read back, as a document dump (taken from the first run, checked by hand): the
        /// -1 line is a visible heading 1; struck z reads plain (M4); hidden h is gone; align=left
        /// and the javascript: link read as nothing; &amp;nbsp; reads as a space.
        /// </summary>
        public const string G1Read =
            "{\"flows\":[\n" +
            " {\"path\":\"b\",\"runs\":[\n" +
            "  {\"break\":1,\"props\":{\"heading\":\"1\"}},\n" +
            "  {\"text\":\"Title\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"one\"},\n" +
            "  {\"break\":1,\"props\":{\"level\":\"2\",\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"two\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"number\"}},\n" +
            "  {\"text\":\"first\"},\n" +
            "  {\"break\":1,\"props\":{\"quote\":\"1\"}},\n" +
            "  {\"text\":\"said\"},\n" +
            "  {\"break\":1,\"props\":{\"align\":\"center\"}},\n" +
            "  {\"text\":\"mid\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"site\",\"props\":{\"link\":\"https://example.com\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"a  b <& \"},\n" +
            "  {\"text\":\"B\",\"props\":{\"bold\":\"1\"}},\n" +
            "  {\"text\":\"r\",\"props\":{\"color\":\"red\"}},\n" +
            "  {\"text\":\"x\",\"props\":{\"bold\":\"1\",\"color\":\"blue\"}},\n" +
            "  {\"text\":\"z\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"break\":1,\"props\":{\"level\":\"2\"}},\n" +
            "  {\"text\":\"in\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"left\"},\n" +
            "  {\"break\":1,\"props\":{\"heading\":\"2\",\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"hl\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"bad\"}\n" +
            " ]}\n" +
            "]}";

        /// <summary>
        /// G1: a hidden first break with heading 1 (the -1 line), then a bullet, a level-2 bullet,
        /// a number, a quote, a centred line, a safe link, double spaces with &lt; &amp;, bold, red,
        /// bold blue, struck and hidden text, an empty paragraph, a level-2 paragraph, an align=left
        /// one, a bullet heading 2, and a javascript: link.
        /// </summary>
        public static Doc G1Doc(SpecTable specs)
        {
            var bold = Props.Empty.With(SpecTable.Bold, SpecTable.On);
            var hide = specs.HideKey("g.z");
            var items = new List<Item>();
            Add(items, null, "Title", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.List, "bullet"), "one", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.List, "bullet").With(SpecTable.Level, "2"), "two", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.List, "number"), "first", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.Quote, SpecTable.On), "said", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.Align, "center"), "mid", Props.Empty);
            Add(items, Props.Empty, "site", Props.Empty.With(SpecTable.Link, "https://example.com"));
            Add(items, Props.Empty, "a  b <& ", Props.Empty);
            Add(items, null, "B", bold);
            Add(items, null, "r", Props.Empty.With(SpecTable.Color, "red"));
            Add(items, null, "x", bold.With(SpecTable.Color, "blue"));
            Add(items, null, "z", Props.Empty.With(hide, SpecTable.On).With(specs.PartnerOf(hide), SpecTable.On));
            Add(items, null, "h", Props.Empty.With(specs.HideKey("g.h"), SpecTable.On));
            Add(items, Props.Empty, "", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.Level, "2"), "in", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.Align, "left"), "left", Props.Empty);
            Add(items, Props.Empty.With(SpecTable.List, "bullet").With(SpecTable.Heading, "2"), "hl", Props.Empty);
            Add(items, Props.Empty, "bad", Props.Empty.With(SpecTable.Link, "javascript:alert(1)"));

            var all = new Item[items.Count];
            for (var i = 0; i < items.Count; i++) all[i] = items[i];
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.Heading, "1").Apply(doc, specs, null);
            new SetOp(Doc.Body, 0, 1, specs.HideKey("g.first"), SpecTable.On).Apply(doc, specs, null);
            new InsertOp(Doc.Body, 1, all).Apply(doc, specs, null);
            return doc;
        }

        /// <summary>
        /// Null when G1 writes <see cref="G1Html"/> with <see cref="G1WriteLosses"/>, reads back
        /// with no loss as <see cref="G1Read"/>, and that document writes the same text less its
        /// del tags (struck text reads back plain, M4). Else what differs.
        /// </summary>
        public static string CheckG1(Func<string, IMarkupNode> parse)
        {
            var specs = SpecTable.Standard();
            var html = new Html(parse, specs);
            var written = html.Write(G1Doc(specs).Open(Doc.Body), specs);
            if (written.Text != G1Html) return "G1 writes \"" + written.Text + "\"";
            if (Joined(written.Losses) != G1WriteLosses) return "G1's write losses are \"" + Joined(written.Losses) + "\"";

            var read = html.Read(written.Text);
            if (read.Losses.Count > 0) return "G1 reads with losses \"" + Joined(read.Losses) + "\"";
            var again = Rebuild(read.Items, specs);
            var dump = DocDump.Write(again);
            if (dump != G1Read) return "G1 reads back as \"" + dump + "\"";

            var rewritten = html.Write(again.Open(Doc.Body), specs).Text;
            return rewritten == G1Html.Replace("<del>", "").Replace("</del>", "") ? null : "G1's read document writes \"" + rewritten + "\"";
        }

        /// <summary>G2's Markdown: the G1 document as Markdown writes it (s4-arch step 6).</summary>
        public const string G2Markdown =
            "# Title\n\n" +
            "- one\n\n" +
            "  - two\n\n" +
            "1. first\n\n" +
            "> said\n\n" +
            "mid\n\n" +
            "[site](https://example.com)\n\n" +
            "a  b <& **B**r**x**z\n\n" +
            "<br>\n\n" +
            "<!-- level: 2 -->\nin\n\n" +
            "left\n\n" +
            "- ## hl\n\n" +
            "bad";

        /// <summary>What G2's writer cannot write: the centre, the colours, the javascript: link.</summary>
        public const string G2WriteLosses = "align: block 6; color: block 8; link javascript:";

        /// <summary>
        /// G2's Markdown read back, as a document dump (written by hand from the rules; the first run agreed):
        /// G1's dump less what Markdown does not write: the centre and the colours.
        /// </summary>
        public const string G2Read =
            "{\"flows\":[\n" +
            " {\"path\":\"b\",\"runs\":[\n" +
            "  {\"break\":1,\"props\":{\"heading\":\"1\"}},\n" +
            "  {\"text\":\"Title\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"one\"},\n" +
            "  {\"break\":1,\"props\":{\"level\":\"2\",\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"two\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"number\"}},\n" +
            "  {\"text\":\"first\"},\n" +
            "  {\"break\":1,\"props\":{\"quote\":\"1\"}},\n" +
            "  {\"text\":\"said\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"mid\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"site\",\"props\":{\"link\":\"https://example.com\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"a  b <& \"},\n" +
            "  {\"text\":\"B\",\"props\":{\"bold\":\"1\"}},\n" +
            "  {\"text\":\"r\"},\n" +
            "  {\"text\":\"x\",\"props\":{\"bold\":\"1\"}},\n" +
            "  {\"text\":\"z\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"break\":1,\"props\":{\"level\":\"2\"}},\n" +
            "  {\"text\":\"in\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"left\"},\n" +
            "  {\"break\":1,\"props\":{\"heading\":\"2\",\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"hl\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"bad\"}\n" +
            " ]}\n" +
            "]}";

        /// <summary>
        /// Null when G1 writes <see cref="G2Markdown"/> with <see cref="G2WriteLosses"/>, reads
        /// back with no loss as <see cref="G2Read"/>, and that document writes the same text with
        /// no loss. Else what differs.
        /// </summary>
        public static string CheckG2()
        {
            var specs = SpecTable.Standard();
            var written = Markdown.Write(G1Doc(specs).Open(Doc.Body), specs);
            if (written.Text != G2Markdown) return "G2 writes \"" + written.Text + "\"";
            if (Joined(written.Losses) != G2WriteLosses) return "G2's write losses are \"" + Joined(written.Losses) + "\"";

            var read = Markdown.Read(written.Text);
            if (read.Losses.Count > 0) return "G2 reads with losses \"" + Joined(read.Losses) + "\"";
            var again = Rebuild(read.Items, specs);
            var dump = DocDump.Write(again);
            if (dump != G2Read) return "G2 reads back as \"" + dump + "\"";

            var rewritten = Markdown.Write(again.Open(Doc.Body), specs);
            if (rewritten.Losses.Count > 0) return "G2's read document writes with losses \"" + Joined(rewritten.Losses) + "\"";
            return rewritten.Text == G2Markdown ? null : "G2's read document writes \"" + rewritten.Text + "\"";
        }

        /// <summary>
        /// G5's dump (s4-arch "Goldens"; written by hand, the first run agreed): the -1 line's
        /// hidden first break with heading 1; bold text with a quote, a backslash and a slash; a
        /// struck piece with a struck note in it; a hidden piece; the bullet paragraph moved above
        /// the centred one; and the note's flow, whose text holds the control characters JSON has
        /// short escapes for and a no-break space. Text past ASCII (that space, e acute) is written as it is.
        /// </summary>
        public const string G5Json =
            "{\"flows\":[\n" +
            " {\"path\":\"b\",\"runs\":[\n" +
            "  {\"break\":1,\"props\":{\"deleted:g.top\":\"1\",\"heading\":\"1\"}},\n" +
            "  {\"text\":\"Top\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"say \\\"hi\\\"\\\\ x/y\",\"props\":{\"bold\":\"1\"}},\n" +
            "  {\"text\":\"old\",\"props\":{\"deleted:g.s\":\"1\",\"struck:g.s\":\"1\"}},\n" +
            "  {\"object\":\"A.1\",\"type\":\"note\",\"props\":{\"deleted:g.s\":\"1\",\"struck:g.s\":\"1\"}},\n" +
            "  {\"text\":\"gone\",\"props\":{\"deleted:g.h\":\"1\"}},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"two\u00E9\"},\n" +
            "  {\"break\":1,\"props\":{\"align\":\"center\"}},\n" +
            "  {\"text\":\"one\"}\n" +
            " ]},\n" +
            " {\"path\":\"b/A.1\",\"runs\":[\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"q\\\"\\\\/\\u0008\\u000c\\u000a\\u000d\\u0009\u00A0\"}\n" +
            " ]}\n" +
            "]}";

        /// <summary>
        /// G5's dump as another writer could send it: whitespace of its own between tokens, and
        /// every escape DocDump does not write: \/ \b \f \n \r \t, and a \u with upper-case hex
        /// digits and one with lower-case ones. It reads as the same document.
        /// </summary>
        public const string G5Escaped =
            "{ \"flows\" : [\r\n" +
            "\t{\"path\":\"b\",\"runs\":[{\"break\":1,\"props\":{\"deleted:g.top\":\"1\",\"heading\":\"1\"}},{\"text\":\"T\\u006Fp\"},{\"break\":1},\n" +
            "{ \"text\" : \"say \\\"hi\\\"\\\\ x\\/y\" , \"props\" : { \"bold\" : \"1\" } },{\"text\":\"old\",\"props\":{\"deleted:g.s\":\"1\",\"struck:g.s\":\"1\"}},\n" +
            "{\"object\":\"A.1\",\"type\":\"note\",\"props\":{\"deleted:g.s\":\"1\",\"struck:g.s\":\"1\"}},{\"text\":\"gone\",\"props\":{\"deleted:g.h\":\"1\"}},\n" +
            "{\"break\":1,\"props\":{\"list\":\"bullet\"}},{\"text\":\"t\\u0077o\\u00e9\"},{\"break\":1,\"props\":{\"align\":\"center\"}},{\"text\":\"one\"}]},\n" +
            "\t{\"path\":\"b\\/A.1\",\"runs\":[{\"break\":1},{\"text\":\"q\\\"\\\\\\/\\b\\f\\n\\r\\t\u00A0\"}]}\n" +
            "] }\r\n";

        /// <summary>G5's document, made with ops as the editor makes one: see <see cref="G5Json"/>.</summary>
        public static Doc G5Doc(SpecTable specs)
        {
            var bold = Props.Empty.With(SpecTable.Bold, SpecTable.On);
            var cut = specs.HideKey("g.s");
            var struck = Props.Empty.With(cut, SpecTable.On).With(specs.PartnerOf(cut), SpecTable.On);
            var items = new List<Item>();
            Add(items, null, "Top", Props.Empty);
            Add(items, Props.Empty, "say \"hi\"\\ x/y", bold);
            Add(items, null, "old", struck);
            items.Add(Item.OfObject("A.1", "note", struck));
            Add(items, null, "gone", Props.Empty.With(specs.HideKey("g.h"), SpecTable.On));
            var centre = items.Count + 1;
            Add(items, Props.Empty.With(SpecTable.Align, "center"), "one", Props.Empty);
            var bullet = items.Count + 1;
            Add(items, Props.Empty.With(SpecTable.List, "bullet"), "two\u00E9", Props.Empty);

            var all = new Item[items.Count];
            for (var i = 0; i < items.Count; i++) all[i] = items[i];
            var doc = new Doc();
            new SetOp(Doc.Body, 0, 1, SpecTable.Heading, "1").Apply(doc, specs, null);
            new SetOp(Doc.Body, 0, 1, specs.HideKey("g.top"), SpecTable.On).Apply(doc, specs, null);
            new InsertOp(Doc.Body, 1, all).Apply(doc, specs, null);
            new MoveOp(Doc.Body, bullet, all.Length + 1, centre).Apply(doc, specs, null);
            new InsertOp(Doc.Body + "/A.1", 1, Item.Chars("q\"\\/\b\f\n\r\t\u00A0", Props.Empty)).Apply(doc, specs, null);
            return doc;
        }

        /// <summary>
        /// Null when G5 dumps as <see cref="G5Json"/>, that text reads back (DocJson) as a
        /// document that dumps the same text, and <see cref="G5Escaped"/> reads as that document
        /// too. Else what differs.
        /// </summary>
        public static string CheckG5()
        {
            var dump = DocDump.Write(G5Doc(SpecTable.Standard()));
            if (dump != G5Json) return "G5 dumps as \"" + dump + "\"";
            var again = DocDump.Write(DocJson.Read(G5Json));
            if (again != G5Json) return "G5 reads back as \"" + again + "\"";
            var escaped = DocDump.Write(DocJson.Read(G5Escaped));
            return escaped == G5Json ? null : "G5's escaped text reads as \"" + escaped + "\"";
        }
        // G4 (lead ruling, slice 4 step 4): two real Ctrl+C copies from Chromium, as the page's paste
        // event gave them (reports/w1-capture.html, w4-capture.html), stored verbatim. Each reads as
        // the Tester saw it pasted (rows 4-2a, 4-4).
        //
        // W1: https://docs.python.org/3/tutorial/controlflow.html, section 4.9.1 (Default Argument Values).
        // Text from the Python documentation: Python Software Foundation, PSF License.
        public const string W1Html =
            "<h3 style=\"font-family: -apple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;se" +
            "goe ui&quot;, &quot;helvetica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-se" +
            "rif; background-color: rgb(255, 255, 255); font-weight: normal; color: rgb(0, 0, 0); border: 0px; ma" +
            "rgin: 0px; padding: 0.3em 0px; font-size: 22.4px; font-style: normal; font-variant-ligatures: normal" +
            "; font-variant-caps: normal; letter-spacing: normal; orphans: 2; text-align: start; text-indent: 0px" +
            "; text-transform: none; widows: 2; word-spacing: 0px; -webkit-text-stroke-width: 0px; white-space: n" +
            "ormal; text-decoration-thickness: initial; text-decoration-style: initial; text-decoration-color: in" +
            "itial;\"><span class=\"section-number\">4.9.1. </span>Default Argument Values<a class=\"headerlink\" href" +
            "=\"https://docs.python.org/3/tutorial/controlflow.html#default-argument-values\" title=\"Link to this h" +
            "eading\" style=\"color: rgb(0, 114, 170); text-decoration: none; visibility: hidden; font-size: 0.8em;" +
            " padding: 0px 4px;\"></a></h3><p style=\"hyphens: auto; text-align: start; line-height: 1.6; color: rg" +
            "b(0, 0, 0); font-family: -apple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;s" +
            "egoe ui&quot;, &quot;helvetica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-s" +
            "erif; font-size: 16px; font-style: normal; font-variant-ligatures: normal; font-variant-caps: normal" +
            "; font-weight: 400; letter-spacing: normal; orphans: 2; text-indent: 0px; text-transform: none; wido" +
            "ws: 2; word-spacing: 0px; -webkit-text-stroke-width: 0px; white-space: normal; background-color: rgb" +
            "(255, 255, 255); text-decoration-thickness: initial; text-decoration-style: initial; text-decoration" +
            "-color: initial;\">The most useful form is to specify a default value for one or more arguments. This" +
            " creates a function that can be called with fewer arguments than it is defined to allow. For example" +
            ":</p><div class=\"highlight-python3 notranslate\" style=\"clear: both; margin: 1em 0px; color: rgb(0, 0" +
            ", 0); font-family: -apple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;segoe u" +
            "i&quot;, &quot;helvetica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-serif; " +
            "font-size: 16px; font-style: normal; font-variant-ligatures: normal; font-variant-caps: normal; font" +
            "-weight: 400; letter-spacing: normal; orphans: 2; text-align: start; text-indent: 0px; text-transfor" +
            "m: none; widows: 2; word-spacing: 0px; -webkit-text-stroke-width: 0px; white-space: normal; backgrou" +
            "nd-color: rgb(255, 255, 255); text-decoration-thickness: initial; text-decoration-style: initial; te" +
            "xt-decoration-color: initial;\"><div class=\"highlight\" style=\"background: rgb(248, 248, 248); positio" +
            "n: relative;\"><pre style=\"line-height: 18.528px; overflow: auto hidden; clear: both; padding: 5px; b" +
            "ackground-color: inherit; color: inherit; border: 1px solid rgb(170, 204, 153); font-family: Menlo, " +
            "Consolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; font-size: 15." +
            "44px; margin: 0px; border-radius: 3px;\"><span></span><span class=\"k\" style=\"color: rgb(0, 128, 0); f" +
            "ont-weight: bold;\">def</span><span class=\"w\" style=\"color: rgb(187, 187, 187);\"> </span><span class=" +
            "\"nf\" style=\"color: rgb(0, 0, 255);\">ask_ok</span><span class=\"p\">(</span><span class=\"n\">prompt</spa" +
            "n><span class=\"p\">,</span> <span class=\"n\">retries</span><span class=\"o\" style=\"color: rgb(102, 102," +
            " 102);\">=</span><span class=\"mi\" style=\"color: rgb(102, 102, 102);\">4</span><span class=\"p\">,</span>" +
            " <span class=\"n\">reminder</span><span class=\"o\" style=\"color: rgb(102, 102, 102);\">=</span><span cla" +
            "ss=\"s1\" style=\"color: rgb(186, 33, 33);\">'Please try again!'</span><span class=\"p\">):</span>\n" +
            "    <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">while</span> <span class=\"kc\" " +
            "style=\"color: rgb(0, 128, 0); font-weight: bold;\">True</span><span class=\"p\">:</span>\n" +
            "        <span class=\"n\">reply</span> <span class=\"o\" style=\"color: rgb(102, 102, 102);\">=</span> <sp" +
            "an class=\"nb\" style=\"color: rgb(0, 128, 0);\">input</span><span class=\"p\">(</span><span class=\"n\">pro" +
            "mpt</span><span class=\"p\">)</span>\n" +
            "        <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">if</span> <span class=\"n\">" +
            "reply</span> <span class=\"ow\" style=\"color: rgb(170, 34, 255); font-weight: bold;\">in</span> <span c" +
            "lass=\"p\">{</span><span class=\"s1\" style=\"color: rgb(186, 33, 33);\">'y'</span><span class=\"p\">,</span" +
            "> <span class=\"s1\" style=\"color: rgb(186, 33, 33);\">'ye'</span><span class=\"p\">,</span> <span class=" +
            "\"s1\" style=\"color: rgb(186, 33, 33);\">'yes'</span><span class=\"p\">}:</span>\n" +
            "            <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">return</span> <span cl" +
            "ass=\"kc\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">True</span>\n" +
            "        <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">if</span> <span class=\"n\">" +
            "reply</span> <span class=\"ow\" style=\"color: rgb(170, 34, 255); font-weight: bold;\">in</span> <span c" +
            "lass=\"p\">{</span><span class=\"s1\" style=\"color: rgb(186, 33, 33);\">'n'</span><span class=\"p\">,</span" +
            "> <span class=\"s1\" style=\"color: rgb(186, 33, 33);\">'no'</span><span class=\"p\">,</span> <span class=" +
            "\"s1\" style=\"color: rgb(186, 33, 33);\">'nop'</span><span class=\"p\">,</span> <span class=\"s1\" style=\"c" +
            "olor: rgb(186, 33, 33);\">'nope'</span><span class=\"p\">}:</span>\n" +
            "            <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">return</span> <span cl" +
            "ass=\"kc\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">False</span>\n" +
            "        <span class=\"n\">retries</span> <span class=\"o\" style=\"color: rgb(102, 102, 102);\">=</span> <" +
            "span class=\"n\">retries</span> <span class=\"o\" style=\"color: rgb(102, 102, 102);\">-</span> <span clas" +
            "s=\"mi\" style=\"color: rgb(102, 102, 102);\">1</span>\n" +
            "        <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">if</span> <span class=\"n\">" +
            "retries</span> <span class=\"o\" style=\"color: rgb(102, 102, 102);\">&lt;</span> <span class=\"mi\" style" +
            "=\"color: rgb(102, 102, 102);\">0</span><span class=\"p\">:</span>\n" +
            "            <span class=\"k\" style=\"color: rgb(0, 128, 0); font-weight: bold;\">raise</span> <span cla" +
            "ss=\"ne\" style=\"color: rgb(203, 63, 56); font-weight: bold;\">ValueError</span><span class=\"p\">(</span" +
            "><span class=\"s1\" style=\"color: rgb(186, 33, 33);\">'invalid user response'</span><span class=\"p\">)</" +
            "span>\n" +
            "        <span class=\"nb\" style=\"color: rgb(0, 128, 0);\">print</span><span class=\"p\">(</span><span cl" +
            "ass=\"n\">reminder</span><span class=\"p\">)</span>\n" +
            "</pre></div></div><p style=\"hyphens: auto; text-align: start; line-height: 1.6; color: rgb(0, 0, 0);" +
            " font-family: -apple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;segoe ui&quo" +
            "t;, &quot;helvetica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-serif; font-" +
            "size: 16px; font-style: normal; font-variant-ligatures: normal; font-variant-caps: normal; font-weig" +
            "ht: 400; letter-spacing: normal; orphans: 2; text-indent: 0px; text-transform: none; widows: 2; word" +
            "-spacing: 0px; -webkit-text-stroke-width: 0px; white-space: normal; background-color: rgb(255, 255, " +
            "255); text-decoration-thickness: initial; text-decoration-style: initial; text-decoration-color: ini" +
            "tial;\">This function can be called in several ways:</p><ul class=\"simple\" style=\"color: rgb(0, 0, 0)" +
            "; font-family: -apple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;segoe ui&qu" +
            "ot;, &quot;helvetica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-serif; font" +
            "-size: 16px; font-style: normal; font-variant-ligatures: normal; font-variant-caps: normal; font-wei" +
            "ght: 400; letter-spacing: normal; orphans: 2; text-align: start; text-indent: 0px; text-transform: n" +
            "one; widows: 2; word-spacing: 0px; -webkit-text-stroke-width: 0px; white-space: normal; background-c" +
            "olor: rgb(255, 255, 255); text-decoration-thickness: initial; text-decoration-style: initial; text-d" +
            "ecoration-color: initial;\"><li style=\"hyphens: auto; text-align: start; line-height: 1.6;\"><p style=" +
            "\"hyphens: auto; margin-bottom: 0px; text-align: start; line-height: 1.6; margin-top: 0px;\">giving on" +
            "ly the mandatory argument: <code class=\"docutils literal notranslate\" style=\"background-color: rgb(2" +
            "36, 240, 243); padding: 0px 1px; font-size: 15.44px; font-family: Menlo, Consolas, Monaco, &quot;Lib" +
            "eration Mono&quot;, &quot;Lucida Console&quot;, monospace; border-radius: 3px;\"><span class=\"pre\" st" +
            "yle=\"hyphens: none; white-space: unset;\">ask_ok('Do</span> <span class=\"pre\" style=\"hyphens: none; w" +
            "hite-space: unset;\">you</span> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">really</" +
            "span> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">want</span> <span class=\"pre\" sty" +
            "le=\"hyphens: none; white-space: unset;\">to</span> <span class=\"pre\" style=\"hyphens: none; white-spac" +
            "e: unset;\">quit?')</span></code></p></li><li style=\"hyphens: auto; text-align: start; line-height: 1" +
            ".6;\"><p style=\"hyphens: auto; margin-bottom: 0px; text-align: start; line-height: 1.6; margin-top: 0" +
            "px;\">giving one of the optional arguments: <code class=\"docutils literal notranslate\" style=\"backgro" +
            "und-color: rgb(236, 240, 243); padding: 0px 1px; font-size: 15.44px; font-family: Menlo, Consolas, M" +
            "onaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; border-radius: 3px;\"><spa" +
            "n class=\"pre\" style=\"hyphens: none; white-space: unset;\">ask_ok('OK</span> <span class=\"pre\" style=\"" +
            "hyphens: none; white-space: unset;\">to</span> <span class=\"pre\" style=\"hyphens: none; white-space: u" +
            "nset;\">overwrite</span> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">the</span> <spa" +
            "n class=\"pre\" style=\"hyphens: none; white-space: unset;\">file?',</span> <span class=\"pre\" style=\"hyp" +
            "hens: none; white-space: unset;\">2)</span></code></p></li><li style=\"hyphens: auto; text-align: star" +
            "t; line-height: 1.6;\"><p style=\"hyphens: auto; margin-bottom: 0px; text-align: start; line-height: 1" +
            ".6; margin-top: 0px;\">or even giving all arguments: <code class=\"docutils literal notranslate\" style" +
            "=\"background-color: rgb(236, 240, 243); padding: 0px 1px; font-size: 15.44px; font-family: Menlo, Co" +
            "nsolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; border-radius: 3" +
            "px;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset;\">ask_ok('OK</span> <span class=\"pre" +
            "\" style=\"hyphens: none; white-space: unset;\">to</span> <span class=\"pre\" style=\"hyphens: none; white" +
            "-space: unset;\">overwrite</span> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">the</s" +
            "pan> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">file?',</span> <span class=\"pre\" s" +
            "tyle=\"hyphens: none; white-space: unset;\">2,</span> <span class=\"pre\" style=\"hyphens: none; white-sp" +
            "ace: unset;\">'Come</span> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">on,</span> <s" +
            "pan class=\"pre\" style=\"hyphens: none; white-space: unset;\">only</span> <span class=\"pre\" style=\"hyph" +
            "ens: none; white-space: unset;\">yes</span> <span class=\"pre\" style=\"hyphens: none; white-space: unse" +
            "t;\">or</span> <span class=\"pre\" style=\"hyphens: none; white-space: unset;\">no!')</span></code></p></" +
            "li></ul><br class=\"Apple-interchange-newline\">";

        // W2: https://docs.python.org/3/tutorial/modules.html, the module search path.
        // Text from the Python documentation: Python Software Foundation, PSF License.
        public const string W2Html =
            "<p id=\"index-0\" style=\"hyphens: auto; text-align: start; line-height: 1.6; color: rgb(0, 0, 0); font" +
            "-family: -apple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;segoe ui&quot;, &" +
            "quot;helvetica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-serif; font-size:" +
            " 16px; font-style: normal; font-variant-ligatures: normal; font-variant-caps: normal; font-weight: 4" +
            "00; letter-spacing: normal; orphans: 2; text-indent: 0px; text-transform: none; widows: 2; word-spac" +
            "ing: 0px; -webkit-text-stroke-width: 0px; white-space: normal; background-color: rgb(255, 255, 255);" +
            " text-decoration-thickness: initial; text-decoration-style: initial; text-decoration-color: initial;" +
            "\">When a module named <code class=\"xref py py-mod docutils literal notranslate\" style=\"background-co" +
            "lor: transparent; padding: 0px 1px; font-size: 15.44px; font-family: Menlo, Consolas, Monaco, &quot;" +
            "Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; font-weight: normal; border-radius: 3p" +
            "x;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset;\">spam</span></code> is imported, the" +
            " interpreter first searches for a built-in module with that name. These module names are listed in <" +
            "a class=\"reference internal\" href=\"https://docs.python.org/3/library/sys.html#sys.builtin_module_nam" +
            "es\" title=\"sys.builtin_module_names\" style=\"color: rgb(0, 114, 170); text-decoration: underline 1px;" +
            " text-underline-offset: 0.25em;\"><code class=\"xref py py-data docutils literal notranslate\" style=\"b" +
            "ackground-color: transparent; padding: 0px 1px; font-size: 15.44px; font-family: Menlo, Consolas, Mo" +
            "naco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; font-weight: normal; borde" +
            "r-radius: 3px;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset;\">sys.builtin_module_name" +
            "s</span></code></a>. If not found, it then searches for a file named <code class=\"file docutils lite" +
            "ral notranslate\" style=\"background-color: rgb(236, 240, 243); padding: 0px 1px; font-size: 15.44px; " +
            "font-family: Menlo, Consolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monos" +
            "pace; border-radius: 3px;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset;\">spam.py</spa" +
            "n></code> in a list of directories given by the variable <a class=\"reference internal\" href=\"https:/" +
            "/docs.python.org/3/library/sys.html#sys.path\" title=\"sys.path\" style=\"color: rgb(0, 114, 170); text-" +
            "decoration: underline 1px; text-underline-offset: 0.25em;\"><code class=\"xref py py-data docutils lit" +
            "eral notranslate\" style=\"background-color: transparent; padding: 0px 1px; font-size: 15.44px; font-f" +
            "amily: Menlo, Consolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; " +
            "font-weight: normal; border-radius: 3px;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset" +
            ";\">sys.path</span></code></a>. <code class=\"xref py py-data docutils literal notranslate\" style=\"bac" +
            "kground-color: transparent; padding: 0px 1px; font-size: 15.44px; font-family: Menlo, Consolas, Mona" +
            "co, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospace; font-weight: normal; border-" +
            "radius: 3px;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset;\">sys.path</span></code> is" +
            " initialized from these locations:</p><ul class=\"simple\" style=\"color: rgb(0, 0, 0); font-family: -a" +
            "pple-system, BlinkMacSystemFont, &quot;avenir next&quot;, avenir, &quot;segoe ui&quot;, &quot;helvet" +
            "ica neue&quot;, helvetica, Cantarell, Ubuntu, roboto, noto, arial, sans-serif; font-size: 16px; font" +
            "-style: normal; font-variant-ligatures: normal; font-variant-caps: normal; font-weight: 400; letter-" +
            "spacing: normal; orphans: 2; text-align: start; text-indent: 0px; text-transform: none; widows: 2; w" +
            "ord-spacing: 0px; -webkit-text-stroke-width: 0px; white-space: normal; background-color: rgb(255, 25" +
            "5, 255); text-decoration-thickness: initial; text-decoration-style: initial; text-decoration-color: " +
            "initial;\"><li style=\"hyphens: auto; text-align: start; line-height: 1.6;\"><p style=\"hyphens: auto; m" +
            "argin-bottom: 0px; text-align: start; line-height: 1.6; margin-top: 0px;\">The directory containing t" +
            "he input script (or the current directory when no file is specified).</p></li><li style=\"hyphens: au" +
            "to; text-align: start; line-height: 1.6;\"><p style=\"hyphens: auto; margin-bottom: 0px; text-align: s" +
            "tart; line-height: 1.6; margin-top: 0px;\"><span class=\"target\" id=\"index-1\"></span><a class=\"referen" +
            "ce internal\" href=\"https://docs.python.org/3/using/cmdline.html#envvar-PYTHONPATH\" style=\"color: rgb" +
            "(0, 114, 170); text-decoration: underline 1px; text-underline-offset: 0.25em;\"><code class=\"xref std" +
            " std-envvar docutils literal notranslate\" style=\"background-color: transparent; padding: 0px 1px; fo" +
            "nt-size: 15.44px; font-family: Menlo, Consolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Co" +
            "nsole&quot;, monospace; font-weight: normal; border-radius: 3px;\"><span class=\"pre\" style=\"hyphens: " +
            "none; white-space: unset;\">PYTHONPATH</span></code></a> (a list of directory names, with the same sy" +
            "ntax as the shell variable <span class=\"target\" id=\"index-2\"></span><code class=\"xref std std-envvar" +
            " docutils literal notranslate\" style=\"background-color: transparent; padding: 0px 1px; font-size: 15" +
            ".44px; font-family: Menlo, Consolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;" +
            ", monospace; font-weight: normal; border-radius: 3px;\"><span class=\"pre\" style=\"hyphens: none; white" +
            "-space: unset;\">PATH</span></code>).</p></li><li style=\"hyphens: auto; text-align: start; line-heigh" +
            "t: 1.6;\"><p style=\"hyphens: auto; margin-bottom: 0px; text-align: start; line-height: 1.6; margin-to" +
            "p: 0px;\">The installation-dependent default (by convention including a <code class=\"docutils literal" +
            " notranslate\" style=\"background-color: rgb(236, 240, 243); padding: 0px 1px; font-size: 15.44px; fon" +
            "t-family: Menlo, Consolas, Monaco, &quot;Liberation Mono&quot;, &quot;Lucida Console&quot;, monospac" +
            "e; border-radius: 3px;\"><span class=\"pre\" style=\"hyphens: none; white-space: unset;\">site-packages</" +
            "span></code> directory, handled by the <a class=\"reference internal\" href=\"https://docs.python.org/3" +
            "/library/site.html#module-site\" title=\"site: Module responsible for site-specific configuration.\" st" +
            "yle=\"color: rgb(0, 114, 170); text-decoration: underline 1px; text-underline-offset: 0.25em;\"><code " +
            "class=\"xref py py-mod docutils literal notranslate\" style=\"background-color: transparent; padding: 0" +
            "px 1px; font-size: 15.44px; font-family: Menlo, Consolas, Monaco, &quot;Liberation Mono&quot;, &quot" +
            ";Lucida Console&quot;, monospace; font-weight: normal; border-radius: 3px;\"><span class=\"pre\" style=" +
            "\"hyphens: none; white-space: unset;\">site</span></code></a> module).</p></li></ul><br class=\"Apple-i" +
            "nterchange-newline\">";

        /// <summary>W1 read, as a document dump (taken from the first run, checked by hand against row 4-2a).</summary>
        public const string W1Read =
            "{\"flows\":[\n" +
            " {\"path\":\"b\",\"runs\":[\n" +
            "  {\"break\":1,\"props\":{\"heading\":\"3\"}},\n" +
            "  {\"text\":\"4.9.1. Default Argument Values\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"The most useful form is to specify a default value for one or more arguments. This creates a function that can be called with fewer arguments than it is defined to allow. For example:\"},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"def\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"ask_ok\",\"props\":{\"code\":\"1\",\"color\":\"blue\"}},\n" +
            "  {\"text\":\"(prompt, retries=4, reminder='Please try again!'):\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"    \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"while\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"True\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\":\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"        reply = input(prompt)\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"        \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"if\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" reply \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"in\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" {'y', 'ye', 'yes'}:\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"            \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"return\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"True\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"        \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"if\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" reply \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"in\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" {'n', 'no', 'nop', 'nope'}:\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"            \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"return\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"False\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"        retries = retries - 1\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"        \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"if\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" retries < 0:\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"            \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"raise\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\" \",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\"ValueError\",\"props\":{\"bold\":\"1\",\"code\":\"1\"}},\n" +
            "  {\"text\":\"('invalid user response')\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"        print(reminder)\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"This function can be called in several ways:\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"giving only the mandatory argument: \"},\n" +
            "  {\"text\":\"ask_ok('Do you really want to quit?')\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"giving one of the optional arguments: \"},\n" +
            "  {\"text\":\"ask_ok('OK to overwrite the file?', 2)\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"or even giving all arguments: \"},\n" +
            "  {\"text\":\"ask_ok('OK to overwrite the file?', 2, 'Come on, only yes or no!')\",\"props\":{\"code\":\"1\"}}\n" +
            " ]}\n" +
            "]}";

        public const string W1NotKept = "color rgb(0, 114, 170) (palette: red, blue) not kept; color rgb(0, 128, 0) (palette: red, blue) not kept; color rgb(187, 187, 187) (palette: red, blue) not kept; color rgb(102, 102, 102) (palette: red, blue) not kept; color rgb(186, 33, 33) (palette: red, blue) not kept; color rgb(170, 34, 255) (palette: red, blue) not kept; color rgb(203, 63, 56) (palette: red, blue) not kept";

        /// <summary>W2 read, as a document dump (taken from the first run, checked by hand against row 4-4).</summary>
        public const string W2Read =
            "{\"flows\":[\n" +
            " {\"path\":\"b\",\"runs\":[\n" +
            "  {\"break\":1},\n" +
            "  {\"text\":\"When a module named \"},\n" +
            "  {\"text\":\"spam\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\" is imported, the interpreter first searches for a built-in module with that name. These module names are listed in \"},\n" +
            "  {\"text\":\"sys.builtin_module_names\",\"props\":{\"code\":\"1\",\"link\":\"https://docs.python.org/3/library/sys.html#sys.builtin_module_names\"}},\n" +
            "  {\"text\":\". If not found, it then searches for a file named \"},\n" +
            "  {\"text\":\"spam.py\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\" in a list of directories given by the variable \"},\n" +
            "  {\"text\":\"sys.path\",\"props\":{\"code\":\"1\",\"link\":\"https://docs.python.org/3/library/sys.html#sys.path\"}},\n" +
            "  {\"text\":\". \"},\n" +
            "  {\"text\":\"sys.path\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\" is initialized from these locations:\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"The directory containing the input script (or the current directory when no file is specified).\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"PYTHONPATH\",\"props\":{\"code\":\"1\",\"link\":\"https://docs.python.org/3/using/cmdline.html#envvar-PYTHONPATH\"}},\n" +
            "  {\"text\":\" (a list of directory names, with the same syntax as the shell variable \"},\n" +
            "  {\"text\":\"PATH\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\").\"},\n" +
            "  {\"break\":1,\"props\":{\"list\":\"bullet\"}},\n" +
            "  {\"text\":\"The installation-dependent default (by convention including a \"},\n" +
            "  {\"text\":\"site-packages\",\"props\":{\"code\":\"1\"}},\n" +
            "  {\"text\":\" directory, handled by the \"},\n" +
            "  {\"text\":\"site\",\"props\":{\"code\":\"1\",\"link\":\"https://docs.python.org/3/library/site.html#module-site\"}},\n" +
            "  {\"text\":\" module).\"}\n" +
            " ]}\n" +
            "]}";

        public const string W2NotKept = "color rgb(0, 114, 170) (palette: red, blue) not kept";

        /// <summary>
        /// Null when W1 and W2 read as <see cref="W1Read"/> and <see cref="W2Read"/>, with the paste
        /// status <see cref="W1NotKept"/> and <see cref="W2NotKept"/> (G4). Else what differs.
        /// </summary>
        public static string CheckG4(Func<string, IMarkupNode> parse)
        {
            var specs = SpecTable.Standard();
            var html = new Html(parse, specs);
            var fault = Differs(html, specs, "W1", W1Html, W1Read, W1NotKept) + Differs(html, specs, "W2", W2Html, W2Read, W2NotKept);
            return fault.Length == 0 ? null : fault;
        }

        /// <summary>
        /// Slice 5 step 4 (s5-arch M2 G1-G8, s5-critic R1 G9-G11, row 4-7): objects in Markdown.
        /// Four strings a case: a paragraph in <see cref="ObjectDoc"/>'s notation (then the
        /// paragraph "tail"), the Markdown it writes, its loss lines, and the objects a Read of
        /// that text gives back (see <see cref="Show"/>, joined by " | ").
        /// </summary>
        public static readonly string[] ObjectCases =
        {
            "a{math x}5", "a$x$&#53;", "", "math:x",
            "a &#53;", "a \\&#53;", "", "",
            "a {math  x}", "a ", "equation: block 1", "",
            "a {math p$q}", "a ", "equation: block 1", "",
            "a {math x} 5", "a $x$ 5", "", "math:x",
            "{display x^2}", "$$\nx^2\n$$", "", "math:x^2 display=1",
            "a {display x} b", "a $x$ b", "", "math:x",
            "{display p$$q}", "<br>", "equation: block 1", "",
            "{smiles CCO}", "```smiles\nCCO\n```", "", "smiles:CCO",
            "{image images/x.jpg a}", "![a](images/x.jpg)", "", "image: src=images/x.jpg alt=a",
            "costs $5 and $10", "costs $5 and $10", "", "",
            "a $b$ c", "a \\$b$ c", "", "",
            "costs $5 and {math x}", "costs \\$5 and $x$", "", "math:x",
            "a${math x}", "a\\$$x$", "", "math:x",
            "{math x}{math y}", "$x$$y$", "", "math:x | math:y",
            "a {math x} b", "a $x$ b", "", "math:x",
            "a {~math x} b", "a $x$ b", "", "math:x",
            "one {note n}two", "one two", "notes: block 1", "",
            "{image images/x.jpg a 120}", "![a](images/x.jpg)", "image width: block 1", "image: src=images/x.jpg alt=a",
            "Hi {smiles CCO} there", "Hi  there", "smiles: block 1", "",
            "{table a\tb\nc\td}", "| a | b |\n| --- | --- |\n| c | d |", "", "table:a\tb\nc\td",
            "{table $5 and $x$\t*a*\ta\\b\t   \t}", "| \\$5 and \\$x$ | \\*a\\* | a\\\\b |     |  |\n| --- | --- | --- | --- | --- |", "", "table:$5 and $x$\t*a*\ta\\b\t   \t",
            "{table a|b\t lead}", "| a\\|b |  lead |\n| --- | --- |", "", "table:a|b\t lead",
            "x{table a}", "x", "table: block 1", "",
        };

        /// <summary>
        /// The Markdown reader alone (row 4-11b's reader side of SafeImage, $$ as a Display equation only on lines of its own, the
        /// Pandoc rule): text, the objects it reads, its loss lines.
        /// </summary>
        public static readonly string[] ReadCases =
        {
            "![a](https://x.example/a.png)", "", "image src",
            "![a](//x.example/a.png)", "", "image src",
            "![a](javascript:x)", "", "image src",
            "![a](data:image/png;base64,AAAA)", "image: src=data:image/png;base64,AAAA alt=a", "",
            "$$x$$", "math:x display=1", "",
            "$$\n\\frac{a}{b}\n+ c\n$$\nafter", "math:\\frac{a}{b} + c display=1", "",
            "$$\na\n\nb\n$$", "", "",
            "a $$x$$ b", "", "",
            "$ x$ and $x $ and $5", "", "",
            "| a | b |\n| :-- | --: |\n| c |\n| d | e | f |", "table:a\tb\nc\t\nd\te", "table cells",
            "| a \\| b |\n| - |", "table:a | b", "",
            "| a |\nb", "", "",
        };

        /// <summary>
        /// Null when each of <see cref="ObjectCases"/> writes its Markdown and loss lines, reads
        /// back its objects with no loss, the read document (objects adopted) writes the same
        /// text, and an Edit of "tail" is planned with nothing refused or lost; and each of
        /// <see cref="ReadCases"/> reads its objects and loss lines. Else what differs.
        /// </summary>
        public static string CheckObjects()
        {
            var specs = SpecTable.Standard();
            var fault = "";
            for (var c = 0; c < ObjectCases.Length; c += 4)
            {
                var doc = ObjectDoc(ObjectCases[c], specs);
                var body = doc.Open(Doc.Body);
                var name = "\"" + ObjectCases[c] + "\"";
                var want = ObjectCases[c + 1] + "\n\ntail";
                var written = Markdown.Write(body, specs, doc);
                if (written.Text != want) fault += name + " writes \"" + written.Text + "\". ";
                if (Joined(written.Losses) != ObjectCases[c + 2]) fault += name + "'s losses are \"" + Joined(written.Losses) + "\". ";
                var read = Markdown.Read(want);
                fault += Reads(name, read, ObjectCases[c + 3], "");
                var again = Adopted(read.Items, specs);
                var rewritten = Markdown.Write(again.Open(Doc.Body), specs, again).Text;
                if (rewritten != want) fault += name + "'s read document writes \"" + rewritten + "\". ";

                var pairs = new List<FindReplace> { new FindReplace("tail", "end") };
                var edit = TextEdit.Plan(body, specs, new Ids("T"), pairs, Markdown.Instance, doc);
                if (edit.Error != null || edit.Lost.Count > 0) fault += name + ": an Edit of tail gives " + (edit.Error ?? Joined(edit.Lost)) + ". ";
            }

            for (var c = 0; c < ReadCases.Length; c += 3) fault += Reads("\"" + ReadCases[c] + "\"", Markdown.Read(ReadCases[c]), ReadCases[c + 1], ReadCases[c + 2]);
            return fault.Length == 0 ? null : fault;
        }

        /// <summary>
        /// A document of one paragraph, then the paragraph "tail". The notation is text with
        /// objects in braces: a type, one space and its source ({math x}, {smiles CCO}, {note n});
        /// {image src alt width}, alt and width optional; a ~ ahead of the type strikes it. Object
        /// ids are O.1, O.2, ...; each source goes into the flow its object owns. A table's source
        /// is its grid, rows by line feed and cells by tab (<see cref="Grid"/>).
        /// </summary>
        public static Doc ObjectDoc(string notation, SpecTable specs)
        {
            var doc = new Doc();
            var items = new List<Item>();
            var hide = specs.HideKey("s.1");
            for (var i = 0; i < notation.Length; i++)
            {
                if (notation[i] != '{')
                {
                    items.Add(Item.OfChar(notation.Substring(i, 1), Props.Empty));
                    continue;
                }

                var end = notation.IndexOf('}', i);
                var spec = notation.Substring(i + 1, end - i - 1);
                var props = spec[0] == '~' ? Props.Empty.With(hide, SpecTable.On).With(specs.PartnerOf(hide), SpecTable.On) : Props.Empty;
                if (spec[0] == '~') spec = spec.Substring(1);
                var type = spec.Substring(0, spec.IndexOf(' '));
                var source = spec.Substring(type.Length + 1);
                if (type == "display") props = props.With(SpecTable.Display, SpecTable.On);
                if (type == "display") type = Markdown.Equation;
                if (type == Markdown.Image)
                {
                    var parts = source.Split(' ');
                    props = props.With("src", parts[0]);
                    if (parts.Length > 1) props = props.With("alt", parts[1]);
                    if (parts.Length > 2) props = props.With("width", parts[2]);
                    source = "";
                }

                var id = "O." + (items.Count + 1);
                items.Add(Item.OfObject(id, type, props));
                if (type == TableGrid.Type) Grid(doc, Doc.Body + "/" + id, source, specs);
                else if (source.Length > 0) new InsertOp(Doc.Body + "/" + id, 1, Item.Chars(source, Props.Empty)).Apply(doc, specs, null);
                i = end;
            }

            Add(items, Props.Empty, "tail", Props.Empty);
            var all = new Item[items.Count];
            for (var i = 0; i < items.Count; i++) all[i] = items[i];
            new InsertOp(Doc.Body, 1, all).Apply(doc, specs, null);
            return doc;
        }

        /// <summary>
        /// A document of read items, as <see cref="Rebuild"/> makes one, with each object taken
        /// as a paste or a file's text takes it (Reconcile.Take): a new id and its source in the
        /// flow it owns; a table its rows, columns and cells.
        /// </summary>
        public static Doc Adopted(List<Item> read, SpecTable specs)
        {
            var ids = new Ids("G");
            var owned = new List<Op>();
            var items = new List<Item>();
            for (var i = 0; i < read.Count; i++) items.Add(read[i].Kind == ItemKind.Object ? Reconcile.Take(Doc.Body, read[i], ids, owned) : read[i]);
            var doc = Rebuild(items, specs);
            for (var i = 0; i < owned.Count; i++) owned[i].Apply(doc, specs, null);
            return doc;
        }

        /// <summary>
        /// The rows, columns and cells of the table whose flow is at table, from a grid as
        /// TableGrid.Source writes it: rows R.1, R.2, ..., columns C.1, ...; a cell's flow only for
        /// a cell with text (M3).
        /// </summary>
        public static void Grid(Doc doc, string table, string grid, SpecTable specs)
        {
            var rows = grid.Split('\n');
            var width = rows[0].Split('\t').Length;
            var parts = new Item[rows.Length + width];
            for (var i = 0; i < parts.Length; i++) parts[i] = Item.OfObject(i < rows.Length ? "R." + (i + 1) : "C." + (i - rows.Length + 1), i < rows.Length ? TableGrid.Row : TableGrid.Col, Props.Empty);
            new InsertOp(table, 1, parts).Apply(doc, specs, null);
            for (var r = 0; r < rows.Length; r++)
            {
                var cells = rows[r].Split('\t');
                for (var c = 0; c < width; c++)
                {
                    var path = TableGrid.Cell(table, "R." + (r + 1), "C." + (c + 1));
                    if (cells[c].Length > 0) new InsertOp(path, 1, Item.Chars(cells[c], Props.Empty)).Apply(doc, specs, null);
                }
            }
        }

        /// <summary>An object as the cases name it: type, ":", its source, then src, alt and width when set.</summary>
        public static string Show(Item item)
        {
            var text = item.Type + ":" + (item.Type == TableGrid.Type && item.Text != null ? Cells(item.Text) : item.Text ?? "");
            var keys = new[] { "src", "alt", "width", SpecTable.Display };
            for (var k = 0; k < keys.Length; k++)
            {
                if (item.Props.Get(keys[k]) != null) text += " " + keys[k] + "=" + item.Props.Get(keys[k]);
            }

            return text;
        }

        // A table's source as the cases name it: rows by line feed, cells by tab, each cell its
        // text with a pilcrow between paragraphs (the source holds each cell's code, TableGrid.Code).
        private static string Cells(string source)
        {
            var text = "";
            var rows = source.Split('\n');
            for (var r = 0; r < rows.Length; r++)
            {
                var cells = rows[r].Split('\t');
                for (var c = 0; c < cells.Length; c++) text += (c > 0 ? "\t" : r > 0 ? "\n" : "") + Reconcile.Content(TableGrid.Items(cells[c])).Substring(1).Replace("\n", "\u00b6");
            }

            return text;
        }

        // What a read differs in from the objects and loss lines a case names: "" for nothing.
        private static string Reads(string name, Parsed read, string objects, string losses)
        {
            var got = "";
            for (var i = 0; i < read.Items.Count; i++)
            {
                if (read.Items[i].Kind == ItemKind.Object) got += (got.Length == 0 ? "" : " | ") + Show(read.Items[i]);
            }

            return (got == objects ? "" : name + " reads objects \"" + got + "\". ") + (Joined(read.Losses) == losses ? "" : name + " reads with losses \"" + Joined(read.Losses) + "\". ");
        }

        /// <summary>
        /// A document of read items: item 0 takes the first block's shape, the rest are inserted
        /// after it.
        /// </summary>
        public static Doc Rebuild(List<Item> read, SpecTable specs)
        {
            var doc = new Doc();
            for (var i = 0; i < read[0].Props.Count; i++)
            {
                new SetOp(Doc.Body, 0, 1, read[0].Props.KeyAt(i), read[0].Props.ValueAt(i)).Apply(doc, specs, null);
            }

            var rest = new Item[read.Count - 1];
            for (var i = 1; i < read.Count; i++) rest[i - 1] = read[i];
            if (rest.Length > 0) new InsertOp(Doc.Body, 1, rest).Apply(doc, specs, null);
            return doc;
        }

        // A break with shape (none when null), then text, each character with look.
        private static void Add(List<Item> items, Props shape, string text, Props look)
        {
            if (shape != null) items.Add(Item.OfBreak(shape));
            for (var i = 0; i < text.Length; i++) items.Add(Item.OfChar(text.Substring(i, 1), look));
        }

        // What a read of text differs in from the dump and the status: "" for nothing.
        private static string Differs(Html html, SpecTable specs, string name, string text, string dump, string notKept)
        {
            var read = html.Read(text);
            var got = DocDump.Write(Rebuild(read.Items, specs));
            var status = Html.NotKept(read);
            return (got == dump ? "" : name + " reads as \"" + got + "\". ") + (status == notKept ? "" : name + "'s status is \"" + status + "\". ");
        }

        private static string Joined(List<string> lines)
        {
            var text = "";
            for (var i = 0; i < lines.Count; i++) text += (i == 0 ? "" : "; ") + lines[i];
            return text;
        }
    }
}
