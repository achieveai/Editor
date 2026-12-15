namespace Editor.Tests.Shared
{
    using System;
    using Editor.Core.Formats;

    /// <summary>
    /// The equation converter's goldens (MathTex): MathML as the popover's Word linear form gives it (unicodemathml
    /// 1.0.7's own output, copied as it came) and as KaTeX writes it, and OMML as Word 16 put it on the clipboard, each
    /// with the LaTeX it must give. Both runners check them: .NET reads the markup with AngleSharp, the browser with DOMParser.
    /// </summary>
    public static class MathGoldens
    {
        // MathML, then its LaTeX; null for markup the converter must refuse.
        private static readonly string[] MathML =
        {
            "<math><mfrac><mi>𝑎</mi><mi>𝑏</mi></mfrac></math>", "\\frac{a}{b}",
            "<math><msup><mi>𝑥</mi><mn>2</mn></msup><mo>+</mo><mi>𝛼</mi></math>", "x^2+\\alpha",
            "<math><msqrt><mi>𝑥</mi></msqrt></math>", "\\sqrt{x}",
            "<math><mroot><mi>𝑥</mi><mi>𝑛</mi></mroot></math>", "\\sqrt[n]{x}",
            "<math><mtable intent=\":array(2,2)\"><mtr><mtd><mi>𝑎</mi></mtd><mtd><mi>𝑏</mi></mtd></mtr><mtr><mtd><mi>𝑐</mi></mtd><mtd><mi>𝑑</mi></mtd></mtr></mtable></math>", "\\begin{matrix}a&b\\\\c&d\\end{matrix}",
            "<math><mrow intent=\":fenced\"><mo>(</mo><mtable intent=\":array(2,2)\"><mtr><mtd><mi>𝑎</mi></mtd><mtd><mi>𝑏</mi></mtd></mtr><mtr><mtd><mi>𝑐</mi></mtd><mtd><mi>𝑑</mi></mtd></mtr></mtable><mo>)</mo></mrow></math>", "\\begin{pmatrix}a&b\\\\c&d\\end{pmatrix}",
            "<math><msubsup><mi>𝑥</mi><mi>𝑖</mi><mn>2</mn></msubsup></math>", "x_i^2",
            "<math><mrow intent=\":nary($l,𝑛,$naryand)\"><msubsup><mo>∑</mo><mrow arg=\"l\"><mi>𝑖</mi><mo>=</mo><mn>1</mn></mrow><mi>𝑛</mi></msubsup><mrow arg=\"naryand\"><mi>𝑖</mi></mrow></mrow></math>", "\\sum_{i=1}^n i",
            "<math><msup><mi>𝑒</mi><mrow><mi>𝑖</mi><mi>𝜋</mi></mrow></msup><mo>+</mo><mn>1</mn><mo>=</mo><mn>0</mn></math>", "e^{i\\pi}+1=0",
            "<math><mrow intent=\":function\"><mi>sin</mi><mo>⁡</mo><mi>𝑥</mi></mrow></math>", "\\sin x",
            "<math><mfrac><mrow><mi>𝑎</mi><mo>+</mo><mi>𝑏</mi></mrow><mrow><mi>𝑐</mi><mo>+</mo><mi>𝑑</mi></mrow></mfrac></math>", "\\frac{a+b}{c+d}",
            "<math><mi>𝑎</mi><mo>≤</mo><mi>𝑏</mi></math>", "a\\le b",
            "<math><mover accent=\"true\"><mi>𝑥</mi><mo>&#x302;</mo></mover></math>", "\\hat{x}",
            "<math><mrow intent=\":nary(0,1,$naryand)\"><msubsup><mo>∫</mo><mn>0</mn><mn>1</mn></msubsup><mrow arg=\"naryand\"><mi>𝑓</mi><mrow intent=\":fenced\"><mo>(</mo><mi>𝑥</mi><mo>)</mo></mrow><mi>𝑑</mi><mi>𝑥</mi></mrow></mrow></math>", "\\int_0^1 f(x)dx",
            "<math><mrow intent=\"absolute-value(𝑥)\"><mo>|</mo><mi>𝑥</mi><mo>|</mo></mrow></math>", "|x|",
            "<math><mrow intent=\":fenced\"><mo>(</mo><mfrac><mi>𝑎</mi><mi>𝑏</mi></mfrac><mo>)</mo></mrow></math>", "\\left(\\frac{a}{b}\\right)",
            "<math><mi>𝑎</mi><mo mathcolor=\"#F01\">/</mo></math>", "a/",
            "<math></math>", "",
            "<math><mi>∞</mi><mo>×</mo><mtext>if x</mtext></math>", "\\infty\\times\\text{if x}",
            "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><semantics><mrow><mo fence=\"true\">(</mo><mtable rowspacing=\"0.16em\" columnalign=\"center center\" columnspacing=\"1em\"><mtr><mtd><mstyle scriptlevel=\"0\" displaystyle=\"false\"><mi>a</mi></mstyle></mtd><mtd><mstyle scriptlevel=\"0\" displaystyle=\"false\"><mi>b</mi></mstyle></mtd></mtr></mtable><mo fence=\"true\">)</mo></mrow><annotation encoding=\"application/x-tex\">x</annotation></semantics></math>", "\\begin{pmatrix}a&b\\end{pmatrix}",
            "<math><mmultiscripts><mi>x</mi></mmultiscripts></math>", null,
            // A script that does not convert fails the whole equation, never reads as the base without it (#273 review).
            "<math><msubsup><mi>x</mi><mi>i</mi><mmultiscripts><mi>y</mi></mmultiscripts></msubsup></math>", null,

            // A $ never reaches the LaTeX, so Markdown's $...$ can still hold it; text escapes what TeX would read.
            "<math><mi>$</mi><mn>5</mn></math>", "\\text{\\textdollar}5",
            "<math><mtext>50% #1 &amp; a_b ^~ $</mtext></math>", "\\text{50\\% \\#1 \\& a\\_b \\textasciicircum{}\\textasciitilde{} \\textdollar{}}",

            // Primes are TeX's own ' (a bare ^' does not parse); red MathML is still read (only typed text refuses
            // unicodemathml's #F00 parse error, below); a binomial keeps its own parentheses; a one-sided brace (Word's
            // piecewise) is cases.
            "<math><msup><mi>𝑓</mi><mo>′</mo></msup><mrow intent=\":fenced\"><mo>(</mo><mi>𝑥</mi><mo>)</mo></mrow></math>", "f'(x)",
            "<math><msup><mi>𝑥</mi><mo>″</mo></msup></math>", "x''",
            "<math><msub><mi>𝑥</mi><msup><mn>1</mn><mo>′</mo></msup></msub></math>", "x_{1'}",
            "<math><mstyle mathcolor=\"#F00\"><mtext>■(1&amp;2</mtext></mstyle></math>", "\\text{■(1\\&2}",
            "<math><mrow intent=\":fenced\"><mo>(</mo><mfrac linethickness=\"0\"><mi>𝑛</mi><mi>𝑘</mi></mfrac><mo>)</mo></mrow></math>", "\\binom{n}{k}",
            "<math><mrow intent=\":fenced\"><mo>{</mo><mtable intent=\":array(2,1)\"><mtr><mtd><mi>𝑎</mi></mtd></mtr><mtr><mtd><mi>𝑏</mi></mtd></mtr></mtable><mo>" + ((char)0x200B).ToString() + "</mo></mrow></math>", "\\begin{cases}a\\\\b\\end{cases}",

            // Word's equation array lines up at each & (aligned, not a centred matrix); past two columns it is
            // alignedat, so x stands under x; in a one-sided brace it is a system, \left\{ ... \right., not cases.
            // KaTeX's own aligned (columns right, left) reads back the same.
            "<math><mtable intent=\":equations\" columnspacing=\"0pt\"><mtr><mtd><mi>𝑎</mi></mtd><mtd><mo>=</mo><mi>𝑏</mi></mtd></mtr><mtr><mtd></mtd><mtd><mo>=</mo><mi>𝑐</mi></mtd></mtr></mtable></math>", "\\begin{aligned}a&=b\\\\&=c\\end{aligned}",
            "<math><mtable intent=\":equations\" columnspacing=\"0pt\"><mtr><mtd><mi>𝑥</mi></mtd><mtd><mo>+</mo></mtd><mtd><mi>𝑦</mi></mtd><mtd><mo>=</mo><mn>1</mn></mtd></mtr></mtable></math>", "\\begin{alignedat}{2}x&+&y&=1\\end{alignedat}",
            "<math><mrow intent=\":fenced\"><mo>{</mo><mtable intent=\":equations\" columnspacing=\"0pt\"><mtr><mtd><mi>𝑥</mi></mtd><mtd><mo>=</mo><mn>1</mn></mtd></mtr><mtr><mtd><mi>𝑦</mi></mtd><mtd><mo>=</mo><mn>2</mn></mtd></mtr></mtable><mo>" + ((char)0x200B).ToString() + "</mo></mrow></math>", "\\left\\{\\begin{aligned}x&=1\\\\y&=2\\end{aligned}\\right.",
            // #273 review: right, left with a gap is an ordinary array, not aligned; KaTeX's four-column aligned (a gap
            // between the pairs) stays aligned, not alignedat, which would close the gap.
            "<math><mtable columnalign=\"right left\" columnspacing=\"1em\"><mtr><mtd><mi>a</mi></mtd><mtd><mi>b</mi></mtd></mtr></mtable></math>", "\\begin{matrix}a&b\\end{matrix}",
            "<math><mtable columnalign=\"right left right left\" columnspacing=\"0em 2em 0em\"><mtr><mtd><mi>a</mi></mtd><mtd><mo>=</mo><mi>b</mi></mtd><mtd><mi>c</mi></mtd><mtd><mo>=</mo><mi>d</mi></mtd></mtr></mtable></math>", "\\begin{aligned}a&=b&c&=d\\end{aligned}",
            "<math><semantics><mtable rowspacing=\"0.25em\" columnalign=\"right left\" columnspacing=\"0em\"><mtr><mtd><mstyle scriptlevel=\"0\" displaystyle=\"true\"><mi>a</mi></mstyle></mtd><mtd><mstyle scriptlevel=\"0\" displaystyle=\"true\"><mrow><mrow></mrow><mo>=</mo><mi>b</mi></mrow></mstyle></mtd></mtr></mtable><annotation encoding=\"application/x-tex\">x</annotation></semantics></math>", "\\begin{aligned}a&=b\\end{aligned}",
            // PR #284 review: columnspacing is split on any HTML whitespace, so a formatted list keeps its gaps.
            "<math><mtable columnalign=\"right left right left\" columnspacing=\"\n  0em\t2em\r\n  0em\n\"><mtr><mtd><mi>a</mi></mtd><mtd><mo>=</mo><mi>b</mi></mtd><mtd><mi>c</mi></mtd><mtd><mo>=</mo><mi>d</mi></mtd></mtr></mtable></math>", "\\begin{aligned}a&=b&c&=d\\end{aligned}",
        };

        // Word 16.0.20625's clipboard HTML for a/b+x^2+√(x), the OMML inside its msEquation comment, as copied.
        public const string WordOmml =
            "<m:oMathPara><m:oMath><m:f><m:fPr><span\r\n    style='font-family:\"Cambria Math\",serif;font-style:italic'><m:ctrlPr></m:ctrlPr></span></m:fPr><m:num><i style='mso-bidi-font-style:\r\n    normal'><span style='font-family:\"Cambria Math\",serif'><m:r>a</m:r></span></i></m:num><m:den><i\r\n    style='mso-bidi-font-style:normal'><span style='font-family:\"Cambria Math\",serif'><m:r>b</m:r></span></i></m:den></m:f><i\r\n  style='mso-bidi-font-style:normal'><span style='font-family:\"Cambria Math\",serif'><m:r>+</m:r></span></i><m:sSup><m:sSupPr><span\r\n    style='font-family:\"Cambria Math\",serif'><m:ctrlPr></m:ctrlPr></span></m:sSupPr><m:e><i style='mso-bidi-font-style:\r\n    normal'><span style='font-family:\"Cambria Math\",serif'><m:r>x</m:r></span></i></m:e><m:sup><i\r\n    style='mso-bidi-font-style:normal'><span style='font-family:\"Cambria Math\",serif'><m:r>2</m:r></span></i></m:sup></m:sSup><i\r\n  style='mso-bidi-font-style:normal'><span style='font-family:\"Cambria Math\",serif'><m:r>+</m:r></span></i><m:rad><m:radPr><m:degHide\r\n     m:val=\"on\"/><span style='font-family:\"Cambria Math\",serif'><m:ctrlPr></m:ctrlPr></span></m:radPr><m:deg></m:deg><m:e><i\r\n    style='mso-bidi-font-style:normal'><span style='font-family:\"Cambria Math\",serif'><m:r>x</m:r></span></i></m:e></m:rad></m:oMath></m:oMathPara>";

        // OMML (Word's shapes, written by hand), then its LaTeX.
        private static readonly string[] Omml =
        {
            WordOmml, "\\frac{a}{b}+x^2+\\sqrt{x}",
            "<m:oMath><m:d><m:e><m:f><m:fPr><m:type m:val=\"noBar\"/></m:fPr><m:num><m:r><m:t>n</m:t></m:r></m:num><m:den><m:r><m:t>k</m:t></m:r></m:den></m:f></m:e></m:d></m:oMath>", "\\binom{n}{k}",
            "<m:oMath><m:d><m:dPr><m:begChr m:val=\"[\"/><m:endChr m:val=\"]\"/></m:dPr><m:e><m:m><m:mr><m:e><m:r>1</m:r></m:e><m:e><m:r>0</m:r></m:e></m:mr><m:mr><m:e><m:r>0</m:r></m:e><m:e><m:r>1</m:r></m:e></m:mr></m:m></m:e></m:d></m:oMath>", "\\begin{bmatrix}1&0\\\\0&1\\end{bmatrix}",
            "<m:oMath><m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr><m:sub><m:r>i=1</m:r></m:sub><m:sup><m:r>n</m:r></m:sup><m:e><m:r>i</m:r></m:e></m:nary></m:oMath>", "\\sum_{i=1}^n i",
            "<m:oMath><m:func><m:fName><m:r>sin</m:r></m:fName><m:e><m:r>θ</m:r></m:e></m:func></m:oMath>", "\\sin\\theta",
            "<m:oMath><m:func><m:fName><m:limLow><m:e><m:r>lim</m:r></m:e><m:lim><m:r>n→∞</m:r></m:lim></m:limLow></m:fName><m:e><m:r>x</m:r></m:e></m:func></m:oMath>", "\\lim_{n\\to\\infty}x",
            "<m:oMath><m:rad><m:deg><m:r>3</m:r></m:deg><m:e><m:r>y</m:r></m:e></m:rad><m:acc><m:e><m:r>v</m:r></m:e></m:acc></m:oMath>", "\\sqrt[3]{y}\\hat{v}",
            "<m:oMath><m:unknownThing><m:r>x</m:r></m:unknownThing></m:oMath>", null,
            "<m:oMath><m:sSup><m:e><m:r>x</m:r></m:e><m:sup><m:unknownThing><m:r>2</m:r></m:unknownThing></m:sup></m:sSup></m:oMath>", null,
            "<m:oMath><m:sPre><m:sub><m:unknownThing><m:r>1</m:r></m:unknownThing></m:sub><m:sup><m:r>2</m:r></m:sup><m:e><m:r>x</m:r></m:e></m:sPre></m:oMath>", null,
            // PR #284 review: a valid prescript (an empty base before its scripts) converts.
            "<m:oMath><m:sPre><m:sub><m:r>1</m:r></m:sub><m:sup><m:r>2</m:r></m:sup><m:e><m:r>x</m:r></m:e></m:sPre></m:oMath>", "{}_1^2 x",
            "<m:oMath><m:sSubSup><m:e><m:r>x</m:r></m:e><m:sub><m:r>i</m:r></m:sub><m:sup><m:r>2</m:r></m:sup></m:sSubSup></m:oMath>", "x_i^2",
        };

        // unicodemathml's output for typed text that does not parse yet: the raw text in red.
        private const string Unparsed = "<math><mstyle mathcolor=\"#F00\"><mtext>■(1&amp;2</mtext></mstyle></math>";

        // Every LaTeX the goldens expect, blanks and refusals left out.
        public static System.Collections.Generic.List<string> Latex()
        {
            var all = new System.Collections.Generic.List<string>();
            for (var i = 1; i < MathML.Length; i += 2) if (MathML[i] != null && MathML[i].Length > 0) all.Add(MathML[i]);
            for (var i = 1; i < Omml.Length; i += 2) if (Omml[i] != null && Omml[i].Length > 0) all.Add(Omml[i]);
            return all;
        }

        /// <summary>The first fault in the cases, or null when every one gives its LaTeX.</summary>
        public static string Check(Func<string, IMarkupNode> parse)
        {
            if (MathTex.FromLinear(Find(parse(Unparsed), "math")) != null) return "typed text that does not parse gave LaTeX";
            if (MathTex.FromLinear(Find(parse(MathML[0]), "math")) != MathML[1]) return "typed text that parses gave no LaTeX";

            for (var i = 0; i < MathML.Length; i += 2)
            {
                var math = Find(parse(MathML[i]), "math");
                var tex = math == null ? "(no math element)" : MathTex.FromMathML(math);
                if (tex != MathML[i + 1]) return "MathML " + MathML[i] + " gave " + (tex ?? "null") + ", not " + (MathML[i + 1] ?? "null");
            }

            for (var i = 0; i < Omml.Length; i += 2)
            {
                var math = Find(parse(MathTex.OpenTags(Omml[i])), "m:omath");
                var tex = math == null ? "(no m:omath element)" : MathTex.FromOmml(math);
                if (tex != Omml[i + 1]) return "OMML #" + (i / 2) + " gave " + (tex ?? "null") + ", not " + (Omml[i + 1] ?? "null");
            }

            if (MathTex.Plain("𝑎𝛼𝟐ℎ") != "aα2h") return "Plain gave " + MathTex.Plain("𝑎𝛼𝟐ℎ");
            return null;
        }

        /// <summary>The first element with this name in document order, or null.</summary>
        public static IMarkupNode Find(IMarkupNode node, string name)
        {
            for (var c = 0; c < node.Count; c++)
            {
                if (node.Child(c).Name == name) return node.Child(c);
                var deeper = Find(node.Child(c), name);
                if (deeper != null) return deeper;
            }

            return null;
        }
    }
}
