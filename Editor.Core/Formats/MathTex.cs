namespace Editor.Core.Formats
{
    using System.Collections.Generic;
    using Editor.Core.Model;

    /// <summary>
    /// Math markup to the LaTeX an equation stores: presentation MathML (the popover's Word linear form goes through it,
    /// and MathML pasted without a TeX annotation) and Word's OMML (its clipboard HTML carries an equation only as
    /// OMML). It writes LaTeX the way a person does: <c>\frac{a}{b}</c>, <c>x^2</c>, <c>x^{10}</c>, a space only where
    /// a command meets a letter. Null for markup it does not know, so a caller keeps its loss line. Core builds for .NET
    /// and NScript alike: no case calls, ordinal searches.
    /// </summary>
    public static class MathTex
    {
        // Unicode to LaTeX, in pairs. A character not here (and not escaped) is written as itself.
        private static readonly string[] Symbols =
        {
            "α", "\\alpha", "β", "\\beta", "γ", "\\gamma", "δ", "\\delta", "ϵ", "\\epsilon", "ε", "\\varepsilon", "ζ", "\\zeta",
            "η", "\\eta", "θ", "\\theta", "ϑ", "\\vartheta", "ι", "\\iota", "κ", "\\kappa", "λ", "\\lambda", "μ", "\\mu", "ν", "\\nu",
            "ξ", "\\xi", "π", "\\pi", "ϖ", "\\varpi", "ρ", "\\rho", "ϱ", "\\varrho", "σ", "\\sigma", "ς", "\\varsigma", "τ", "\\tau",
            "υ", "\\upsilon", "ϕ", "\\phi", "φ", "\\varphi", "χ", "\\chi", "ψ", "\\psi", "ω", "\\omega", "Γ", "\\Gamma",
            "Δ", "\\Delta", "Θ", "\\Theta", "Λ", "\\Lambda", "Ξ", "\\Xi", "Π", "\\Pi", "Σ", "\\Sigma", "Υ", "\\Upsilon",
            "Φ", "\\Phi", "Ψ", "\\Psi", "Ω", "\\Omega",
            "±", "\\pm", "∓", "\\mp", "×", "\\times", "÷", "\\div", "·", "\\cdot", "⋅", "\\cdot", "∗", "\\ast", "∘", "\\circ",
            "−", "-", "≤", "\\le", "≥", "\\ge", "≠", "\\ne", "≈", "\\approx", "≡", "\\equiv", "∼", "\\sim", "≃", "\\simeq",
            "≅", "\\cong", "∝", "\\propto", "≪", "\\ll", "≫", "\\gg", "∈", "\\in", "∉", "\\notin", "∋", "\\ni", "⊂", "\\subset",
            "⊃", "\\supset", "⊆", "\\subseteq", "⊇", "\\supseteq", "∪", "\\cup", "∩", "\\cap", "∧", "\\wedge", "∨", "\\vee",
            "¬", "\\neg", "∀", "\\forall", "∃", "\\exists", "∄", "\\nexists", "∅", "\\emptyset", "∞", "\\infty",
            "∂", "\\partial", "∇", "\\nabla", "→", "\\to", "←", "\\leftarrow", "↔", "\\leftrightarrow", "⇒", "\\Rightarrow",
            "⇐", "\\Leftarrow", "⇔", "\\Leftrightarrow", "↦", "\\mapsto", "↑", "\\uparrow", "↓", "\\downarrow",
            "…", "\\ldots", "⋯", "\\cdots", "⋮", "\\vdots", "⋱", "\\ddots", "′", "'", "″", "''", "°", "\\degree",
            "∑", "\\sum", "∏", "\\prod", "∐", "\\coprod", "∫", "\\int", "∬", "\\iint", "∭", "\\iiint", "∮", "\\oint",
            "⋃", "\\bigcup", "⋂", "\\bigcap", "ℏ", "\\hbar", "ℓ", "\\ell", "ℜ", "\\Re", "ℑ", "\\Im", "ℵ", "\\aleph",
            "⊥", "\\perp", "∥", "\\parallel", "∠", "\\angle", "⊕", "\\oplus", "⊗", "\\otimes", "∣", "\\mid",
            "⟨", "\\langle", "⟩", "\\rangle", "⌊", "\\lfloor", "⌋", "\\rfloor", "⌈", "\\lceil", "⌉", "\\rceil", "‖", "\\|",
            "{", "\\{", "}", "\\}", "#", "\\#", "$", "\\text{\\textdollar}", "%", "\\%", "&", "\\&", "_", "\\_", "\\", "\\backslash",
            "~", "\\sim", "^", "\\wedge",
        };

        // Accent characters (MathML's mover, OMML's acc) to their commands, in pairs.
        private const string Accents = "^\\hat ̂\\hat ˆ\\hat ~\\tilde ̃\\tilde ˜\\tilde ¯\\bar ̄\\bar ̅\\bar ‾\\bar ˉ\\bar ˙\\dot ̇\\dot ¨\\ddot ̈\\ddot →\\vec ⃗\\vec ˇ\\check ̌\\check ´\\acute ́\\acute `\\grave ̀\\grave ˘\\breve ̆\\breve ";

        // The names written as an operator command (\sin) rather than as letters.
        private const string Functions = " sin cos tan cot sec csc arcsin arccos arctan sinh cosh tanh coth log ln lg exp lim liminf limsup max min sup inf det dim ker deg gcd arg hom Pr ";

        // The big operators: their limits are written as scripts of the command.
        private const string Naries = "∑∏∐∫∬∭∮⋃⋂";

        // Characters that write nothing: function application, invisible times, separator and plus.
        private const string Invisible = "⁡⁢⁣⁤";

        /// <summary>One symbol's LaTeX as a person types it (<c>\alpha</c> for α); the symbol itself when it has no command.</summary>
        public static string Command(string symbol)
        {
            for (var i = 0; i < Symbols.Length; i += 2) if (Symbols[i] == symbol) return Symbols[i + 1];
            return symbol;
        }

        /// <summary>A MathML node (a <c>math</c>, or any element in one) as LaTeX; null when it holds an element this does not read.</summary>
        public static string FromMathML(IMarkupNode node)
        {
            return MathML(node);
        }

        /// <summary>
        /// The MathML unicodemathml gave for typed linear text as LaTeX; null while the text does not parse yet, which it
        /// marks by colouring the raw text #F00 (pasted MathML in red is still read, by <see cref="FromMathML"/>).
        /// </summary>
        public static string FromLinear(IMarkupNode node)
        {
            return Unparsed(node) ? null : MathML(node);
        }

        private static bool Unparsed(IMarkupNode node)
        {
            if (node.Attr("mathcolor") == "#F00") return true;
            for (var c = 0; c < node.Count; c++) if (node.Child(c).Name.IndexOf('#') != 0 && Unparsed(node.Child(c))) return true;
            return false;
        }

        /// <summary>An OMML <c>m:oMath</c> node (Word's) as LaTeX; null when it holds an element this does not read.</summary>
        public static string FromOmml(IMarkupNode node)
        {
            return Omml(node);
        }

        /// <summary>
        /// OMML as Word writes it in clipboard HTML, made safe for an HTML parser: each self-closed tag (<c>&lt;m:deg/&gt;</c>)
        /// becomes an open and a close tag, as the parser ignores the slash and would put what follows inside it.
        /// </summary>
        public static string OpenTags(string xml)
        {
            var text = "";
            var from = 0;
            for (var i = xml.IndexOf('<'); i >= 0 && i + 1 < xml.Length; i = xml.IndexOf('<', i + 1))
            {
                if (xml[i + 1] == '/' || xml[i + 1] == '!' || xml[i + 1] == '?') continue;
                var end = TagEnd(xml, i);
                if (end < 0) break;
                if (xml[end - 1] != '/') continue;

                var name = i + 1;
                while (name < end - 1 && " \t\r\n/".IndexOf(xml[name]) < 0) name++;
                text += xml.Substring(from, end - 1 - from) + "></" + xml.Substring(i + 1, name - i - 1) + ">";
                from = end + 1;
            }

            return text + xml.Substring(from);
        }

        /// <summary>Text with math letters and digits (<c>𝑎</c>, <c>𝛼</c>, <c>𝟐</c>) as their plain characters, as Word's linear form shows them.</summary>
        public static string Plain(string text)
        {
            var plain = "";
            for (var i = 0; i < text.Length; i++)
            {
                int hi = text[i];
                if (hi < 0xD800 || hi > 0xDBFF || i + 1 == text.Length)
                {
                    plain += hi == 0x210E ? "h" : text.Substring(i, 1);
                    continue;
                }

                int lo = text[i + 1];
                var code = (hi - 0xD800) * 0x400 + (lo - 0xDC00) + 0x10000;
                var folded = Fold(code);
                plain += folded >= 0 ? ((char)folded).ToString() : text.Substring(i, 2);
                i++;
            }

            return plain;
        }

        // A mathematical alphanumeric code point's plain character, or -1 for any other.
        private static int Fold(int code)
        {
            if (code >= 0x1D400 && code <= 0x1D6A3)
            {
                var at = (code - 0x1D400) % 52;
                return at < 26 ? 'A' + at : 'a' + at - 26;
            }

            if (code >= 0x1D7CE && code <= 0x1D7FF) return '0' + (code - 0x1D7CE) % 10;
            if (code < 0x1D6A8 || code > 0x1D7C9) return -1;

            var g = (code - 0x1D6A8) % 58;
            if (g < 17) return 0x391 + g;
            if (g == 17) return 0x3F4;
            if (g < 25) return 0x3A3 + g - 18;
            if (g == 25) return 0x2207;
            if (g < 51) return 0x3B1 + g - 26;
            return "∂ϵϑϰϕϱϖ"[g - 51];
        }

        // ---- MathML ----

        private static string MathML(IMarkupNode node)
        {
            var name = node.Name;
            if (name == "#text") return Ordinal.Trim(node.Text).Length == 0 ? "" : Chars(Plain(Ordinal.Trim(node.Text)));
            if (name.IndexOf('#') == 0 || name == "annotation" || name == "annotation-xml" || name == "mspace" || name == "mphantom" || name == "mprescripts" || name == "none") return "";
            if (name == "semantics") return node.Count == 0 ? "" : MathML(First(node));
            if (name == "mi") return Identifier(Plain(Ordinal.Trim(Content(node))), node.Attr("mathvariant"));
            if (name == "mn") return Chars(Plain(Ordinal.Trim(Content(node))));
            if (name == "mo") return Chars(Plain(Ordinal.Trim(Content(node))));
            if (name == "mtext" || name == "ms") return Text(Content(node));
            if (name == "mfrac") return Two(node, out var num, out var den) ? (node.Attr("linethickness") == "0" ? "\\binom{" + num + "}{" + den + "}" : "\\frac{" + num + "}{" + den + "}") : null;
            if (name == "msqrt") return Wrap("\\sqrt{", Row(node), "}");
            if (name == "mroot") return Two(node, out var radicand, out var index) ? "\\sqrt[" + index + "]{" + radicand + "}" : null;
            if (name == "msub" || name == "msup") return Two(node, out var b, out var s) ? Script(b, name == "msub" ? s : null, name == "msup" ? s : null) : null;
            if (name == "msubsup") return Elements(node).Count == 3 ? Scripted(MathML(Elements(node)[0]), MathML(Elements(node)[1]), MathML(Elements(node)[2])) : null;
            if (name == "munder" || name == "mover" || name == "munderover") return UnderOver(node);
            if (name == "mtable") return Equations(node) ? Aligned(node) : Matrix(node, "matrix");
            if (name == "math" || name == "mrow" || name == "mstyle" || name == "mpadded" || name == "menclose" || name == "mtd") return Fenced(node) ?? Row(node);
            return null;
        }

        // The children of a row, joined; null when one is unknown.
        private static string Row(IMarkupNode node)
        {
            var tex = "";
            for (var c = 0; c < node.Count; c++)
            {
                var part = MathML(node.Child(c));
                if (part == null) return null;
                tex = Join(tex, part);
            }

            return tex;
        }

        // A row that opens and closes with fence operators: a matrix in brackets is its environment, a tall content gets
        // \left and \right, any other its plain delimiters. Null when it is not fenced.
        private static string Fenced(IMarkupNode node)
        {
            var parts = Elements(node);
            if (parts.Count < 2 || parts[0].Name != "mo" || parts[parts.Count - 1].Name != "mo") return null;
            // Word's one-sided fence (├ ┤) is a zero-width space.
            var open = Ordinal.Trim(Content(parts[0])).Replace(((char)0x200B).ToString(), "");
            var close = Ordinal.Trim(Content(parts[parts.Count - 1])).Replace(((char)0x200B).ToString(), "");
            if (open.Length + close.Length == 0 || open.Length > 1 || close.Length > 1) return null;
            if ((open.Length == 1 && Ordinal.IndexOf("([{|‖⟨⌊⌈", open, 0) < 0) || (close.Length == 1 && Ordinal.IndexOf(")]}|‖⟩⌋⌉", close, 0) < 0)) return null;
            if (parts.Count == 3 && parts[1].Name == "mtable" && !Equations(parts[1]) && Brackets(open, close) != null) return Matrix(parts[1], Brackets(open, close));
            if (parts.Count == 3 && parts[1].Name == "mfrac" && parts[1].Attr("linethickness") == "0" && open == "(" && close == ")") return MathML(parts[1]);

            var inner = "";
            for (var p = 1; p < parts.Count - 1; p++)
            {
                var part = MathML(parts[p]);
                if (part == null) return null;
                inner = Join(inner, part);
            }

            return Fence(open, inner, close);
        }

        // munder, mover, munderover: an accent, a line or brace, a big operator or function with limits, else a stack.
        private static string UnderOver(IMarkupNode node)
        {
            var parts = Elements(node);
            if (parts.Count != (node.Name == "munderover" ? 3 : 2)) return null;
            var b = MathML(parts[0]);
            var first = MathML(parts[1]);
            var second = parts.Count == 3 ? MathML(parts[2]) : null;
            if (b == null || first == null || (parts.Count == 3 && second == null)) return null;

            var mark = Ordinal.Trim(Content(parts[1]));
            if (node.Name == "mover" && parts[1].Name == "mo")
            {
                var accent = Accent(mark);
                if (accent != null && (node.Attr("accent") == "true" || mark.Length == 1)) return accent == "\\bar" && Long(parts[0]) ? Wrap("\\overline{", b, "}") : Wrap(accent + "{", b, "}");
                if (mark == "⏞") return Wrap("\\overbrace{", b, "}");
            }

            if (node.Name == "munder" && parts[1].Name == "mo" && (mark == "_" || mark == "̲" || mark == "‾" || mark == "¯")) return Wrap("\\underline{", b, "}");
            if (node.Name == "munder" && parts[1].Name == "mo" && mark == "⏟") return Wrap("\\underbrace{", b, "}");

            var limits = (parts[0].Name == "mo" && IsNary(Ordinal.Trim(Content(parts[0])))) || Has(Functions, Plain(Ordinal.Trim(Content(parts[0]))));
            if (limits || node.Name == "munderover") return Script(b, node.Name == "mover" ? null : first, node.Name == "mover" ? first : second);
            return node.Name == "munder" ? "\\underset{" + first + "}{" + b + "}" : "\\overset{" + first + "}{" + b + "}";
        }

        // A table as a matrix environment: & between cells, \\ between rows.
        private static string Matrix(IMarkupNode table, string environment)
        {
            var rows = "";
            var r = 0;
            for (var c = 0; c < table.Count; c++)
            {
                var row = table.Child(c);
                if (row.Name.IndexOf('#') == 0) continue;
                if (row.Name != "mtr") return null;
                var cells = "";
                var k = 0;
                for (var d = 0; d < row.Count; d++)
                {
                    if (row.Child(d).Name.IndexOf('#') == 0) continue;
                    var cell = MathML(row.Child(d));
                    if (cell == null) return null;
                    cells += (k++ > 0 ? "&" : "") + cell;
                }

                rows += (r++ > 0 ? "\\\\" : "") + cells;
            }

            return "\\begin{" + environment + "}" + rows + "\\end{" + environment + "}";
        }

        // Word's equation array (unicodemathml's intent ":equations"), or a table whose columns go right, left (KaTeX's
        // aligned): its columns line up at each &, not centred as a matrix's.
        private static bool Equations(IMarkupNode table)
        {
            var align = table.Attr("columnalign");
            return table.Attr("intent") == ":equations" || (align != null && Ordinal.IndexOf(align, "right left", 0) == 0 && Zero(Spacing(table, 0)));
        }

        // The space MathML puts after column i: the i-th value of columnspacing, the last one repeating; null with none.
        private static string Spacing(IMarkupNode table, int i)
        {
            var spacing = table.Attr("columnspacing");
            if (spacing == null) return null;
            // Values are split on HTML whitespace (space, tab, line feed, form feed, carriage return).
            var values = new List<string>();
            var start = 0;
            for (var j = 0; j <= spacing.Length; j++)
            {
                if (j < spacing.Length && spacing[j] != ' ' && spacing[j] != '\t' && spacing[j] != '\n' && spacing[j] != '\f' && spacing[j] != '\r') continue;
                if (j > start) values.Add(spacing.Substring(start, j - start));
                start = j + 1;
            }

            return values.Count == 0 ? null : values[System.Math.Min(i, values.Count - 1)];
        }

        // True for a length of nothing: 0, 0em, 0pt, 0.0px.
        private static bool Zero(string length)
        {
            if (length == null || length.Length == 0 || (length[0] != '0' && length[0] != '.')) return false;
            for (var i = 0; i < length.Length; i++)
            {
                var c = length[i];
                if (c >= '1' && c <= '9') return false;
                if (c != '0' && c != '.') return true;
            }

            return true;
        }

        // An equation array as LaTeX's aligned: columns right, left, right, ... with no gap between them, as Word draws
        // it. Up to two columns is aligned (x+y &= 2); more is alignedat with its pair count (2x &+& 3y &= 7), which,
        // unlike aligned, puts no space between the pairs, so x stands under x and y under y. In a one-sided brace
        // (Word's {█(...)┤) it is a system: \left\{ ... \right. (Fence).
        private static string Aligned(IMarkupNode table)
        {
            var columns = 0;
            for (var c = 0; c < table.Count; c++)
            {
                var row = table.Child(c);
                if (row.Name != "mtr") continue;
                var k = 0;
                for (var d = 0; d < row.Count; d++) if (row.Child(d).Name.IndexOf('#') != 0) k++;
                if (k > columns) columns = k;
            }

            var aligned = Matrix(table, "aligned");
            if (aligned == null || columns <= 2) return aligned;

            // A gap between the pairs (KaTeX's aligned puts 2em) stays: aligned has it, alignedat has none.
            for (var i = 1; i < columns - 1; i += 2) if (Spacing(table, i) != null && !Zero(Spacing(table, i))) return aligned;
            var body = aligned.Substring("\\begin{aligned}".Length, aligned.Length - "\\begin{aligned}".Length - "\\end{aligned}".Length);
            return "\\begin{alignedat}{" + ((columns + 1) / 2).ToString() + "}" + body + "\\end{alignedat}";
        }

        // An identifier: a function name as its command, another word as an operator name, an upright letter as \mathrm.
        private static string Identifier(string text, string variant)
        {
            if (text.Length > 1 && !Surrogate(text) && Words(text)) return Has(Functions, text) ? "\\" + text : "\\operatorname{" + text + "}";
            return variant == "normal" && text.Length == 1 && Letter(text[0]) ? "\\mathrm{" + text + "}" : Chars(text);
        }

        // The text of a leaf element.
        private static string Content(IMarkupNode node)
        {
            var text = "";
            for (var c = 0; c < node.Count; c++) text += node.Child(c).Name == "#text" ? node.Child(c).Text : Content(node.Child(c));
            return text;
        }

        // A node's element children (text and comments left out).
        private static List<IMarkupNode> Elements(IMarkupNode node)
        {
            var list = new List<IMarkupNode>();
            for (var c = 0; c < node.Count; c++) if (node.Child(c).Name.IndexOf('#') != 0) list.Add(node.Child(c));
            return list;
        }

        private static IMarkupNode First(IMarkupNode node)
        {
            var list = Elements(node);
            return list.Count > 0 ? list[0] : node.Child(0);
        }

        // The two element children of a node as LaTeX; false when there are not two or one is unknown.
        private static bool Two(IMarkupNode node, out string first, out string second)
        {
            var list = Elements(node);
            first = list.Count == 2 ? MathML(list[0]) : null;
            second = list.Count == 2 ? MathML(list[1]) : null;
            return first != null && second != null;
        }

        // True when a base under a bar spans more than one character.
        private static bool Long(IMarkupNode node)
        {
            return node.Name != "mi" || Plain(Ordinal.Trim(Content(node))).Length > 1;
        }

        // ---- OMML ----

        private static string Omml(IMarkupNode node)
        {
            var name = Local(node.Name);
            if (node.Name == "#text" || node.Name.IndexOf('#') == 0) return "";
            if (!Ordinal.At(node.Name, "m:", 0)) return Kids(node);
            if ((name.Length > 2 && Ordinal.At(name, "pr", name.Length - 2)) || name == "phant") return "";
            if (name == "r" || name == "t") return Chars(Content(Strip(node)));
            if (name == "omath" || name == "e" || name == "num" || name == "den" || name == "sub" || name == "sup" || name == "deg" || name == "lim" || name == "box") return Kids(node);
            if (name == "borderbox") return Wrap("\\boxed{", Kids(Part(node, "e")), "}");
            if (name == "f") return Frac(node);
            if (name == "ssup" || name == "ssub" || name == "ssubsup") return Scripted(Kids(Part(node, "e")), name == "ssup" ? "" : Kids(Part(node, "sub")), name == "ssub" ? "" : Kids(Part(node, "sup")));
            if (name == "spre")
            {
                var pre = Scripted("", Kids(Part(node, "sub")), Kids(Part(node, "sup")));
                return Join(pre == null ? null : "{}" + pre, Kids(Part(node, "e")));
            }

            if (name == "rad") return Radical(node);
            if (name == "d") return Delimited(node);
            if (name == "nary") return Nary(node);
            if (name == "func") return Join(Name(Part(node, "fname")), Kids(Part(node, "e")));
            if (name == "acc") return Wrap((Accent(Val(node, "accpr", "chr") ?? "̂") ?? "\\hat") + "{", Kids(Part(node, "e")), "}");
            if (name == "bar") return Wrap(Val(node, "barpr", "pos") == "top" ? "\\overline{" : "\\underline{", Kids(Part(node, "e")), "}");
            if (name == "groupchr") return Wrap(Val(node, "groupchrpr", "pos") == "top" ? "\\overbrace{" : "\\underbrace{", Kids(Part(node, "e")), "}");
            if (name == "limlow") return Limit(node, false);
            if (name == "limupp") return Limit(node, true);
            if (name == "m") return Grid(node, "matrix");
            if (name == "eqarr") return Rows(node);
            return null;
        }

        // The children of an OMML node, joined; null when one is unknown.
        private static string Kids(IMarkupNode node)
        {
            if (node == null) return "";
            var tex = "";
            for (var c = 0; c < node.Count; c++)
            {
                var part = Omml(node.Child(c));
                if (part == null) return null;
                tex = Join(tex, part);
            }

            return tex;
        }

        private static string Frac(IMarkupNode node)
        {
            var num = Kids(Part(node, "num"));
            var den = Kids(Part(node, "den"));
            if (num == null || den == null) return null;
            var type = Val(node, "fpr", "type");
            if (type == "lin") return Join(Join(Group(num), "/"), Group(den));
            return (type == "noBar" ? "\\binom{" : "\\frac{") + num + "}{" + den + "}";
        }

        private static string Radical(IMarkupNode node)
        {
            var e = Kids(Part(node, "e"));
            var deg = Kids(Part(node, "deg"));
            if (e == null || deg == null) return null;
            return deg.Length == 0 || Val(node, "radpr", "deghide") == "on" || Val(node, "radpr", "deghide") == "1" ? "\\sqrt{" + e + "}" : "\\sqrt[" + deg + "]{" + e + "}";
        }

        // A delimiter: its characters (Word's defaults are round brackets), its parts split by the separator; a lone
        // matrix inside brackets is the bracketed matrix environment.
        private static string Delimited(IMarkupNode node)
        {
            var open = Val(node, "dpr", "begchr") ?? "(";
            var close = Val(node, "dpr", "endchr") ?? ")";
            var sep = Val(node, "dpr", "sepchr") ?? "|";
            var parts = new List<IMarkupNode>();
            for (var c = 0; c < node.Count; c++) if (Local(node.Child(c).Name) == "e") parts.Add(node.Child(c));
            if (parts.Count == 1 && Brackets(open, close) != null)
            {
                var only = Elements(parts[0]);
                if (only.Count == 1 && Local(only[0].Name) == "m") return Grid(only[0], Brackets(open, close));
            }

            var inner = "";
            for (var p = 0; p < parts.Count; p++)
            {
                var part = Kids(parts[p]);
                if (part == null) return null;
                inner = p == 0 ? part : Join(Join(inner, Chars(sep)), part);
            }

            // A binomial in parentheses is \binom alone: it draws its own.
            var one = parts.Count == 1 ? Elements(parts[0]) : null;
            if (one != null && one.Count == 1 && Local(one[0].Name) == "f" && open == "(" && close == ")" && Ordinal.At(inner, "\\binom{", 0)) return inner;
            return Fence(open, inner, close);
        }

        // A big operator (Word's default is the integral), its limits unless hidden, then its operand.
        private static string Nary(IMarkupNode node)
        {
            var op = Chars(Val(node, "narypr", "chr") ?? "∫");
            var sub = Val(node, "narypr", "subhide") == "on" || Val(node, "narypr", "subhide") == "1" ? "" : Kids(Part(node, "sub"));
            var sup = Val(node, "narypr", "suphide") == "on" || Val(node, "narypr", "suphide") == "1" ? "" : Kids(Part(node, "sup"));
            var e = Kids(Part(node, "e"));
            if (sub == null || sup == null || e == null) return null;
            return Join(Script(op, sub.Length > 0 ? sub : null, sup.Length > 0 ? sup : null), e);
        }

        // A limit: under a function name (lim), its subscript; any other base is a stack.
        private static string Limit(IMarkupNode node, bool upper)
        {
            var e = Part(node, "e");
            var b = Kids(e);
            var lim = Kids(Part(node, "lim"));
            if (b == null || lim == null) return null;
            var word = e == null ? "" : Ordinal.Trim(Content(Strip(e)));
            if (Has(Functions, word)) return Script("\\" + word, upper ? null : lim, upper ? lim : null);
            return upper ? "\\overset{" + lim + "}{" + b + "}" : "\\underset{" + lim + "}{" + b + "}";
        }

        // A function name: a known one as its command, another as an operator name.
        private static string Name(IMarkupNode node)
        {
            if (node == null) return "";
            var parts = Elements(node);
            if (parts.Count == 1 && Local(parts[0].Name) != "r" && Local(parts[0].Name) != "limlow" && Local(parts[0].Name) != "limupp") return Kids(node);
            var word = Ordinal.Trim(Content(Strip(node)));
            if (parts.Count == 1 && Local(parts[0].Name) != "r") return Kids(node);
            return word.Length == 0 ? "" : Has(Functions, word) ? "\\" + word : "\\operatorname{" + word + "}";
        }

        // An OMML matrix: its m:mr rows of m:e cells.
        private static string Grid(IMarkupNode node, string environment)
        {
            var rows = "";
            var r = 0;
            for (var c = 0; c < node.Count; c++)
            {
                if (Local(node.Child(c).Name) != "mr") continue;
                var row = node.Child(c);
                var cells = "";
                var k = 0;
                for (var d = 0; d < row.Count; d++)
                {
                    if (Local(row.Child(d).Name) != "e") continue;
                    var cell = Kids(row.Child(d));
                    if (cell == null) return null;
                    cells += (k++ > 0 ? "&" : "") + cell;
                }

                rows += (r++ > 0 ? "\\\\" : "") + cells;
            }

            return "\\begin{" + environment + "}" + rows + "\\end{" + environment + "}";
        }

        // An equation array: its m:e rows, one under the other.
        private static string Rows(IMarkupNode node)
        {
            var rows = "";
            var r = 0;
            for (var c = 0; c < node.Count; c++)
            {
                if (Local(node.Child(c).Name) != "e") continue;
                var row = Kids(node.Child(c));
                if (row == null) return null;
                rows += (r++ > 0 ? "\\\\" : "") + row;
            }

            return "\\begin{gathered}" + rows + "\\end{gathered}";
        }

        // The first child with this local name, or null.
        private static IMarkupNode Part(IMarkupNode node, string name)
        {
            for (var c = 0; c < node.Count; c++) if (Local(node.Child(c).Name) == name) return node.Child(c);
            return null;
        }

        // The m:val of a property in a node's property element (fPr's type, dPr's begChr), or null.
        private static string Val(IMarkupNode node, string props, string key)
        {
            var pr = Part(node, props);
            var item = pr == null ? null : Find(pr, key);
            return item == null ? null : item.Attr("m:val") ?? item.Attr("val");
        }

        // The first descendant with this local name, or null.
        private static IMarkupNode Find(IMarkupNode node, string name)
        {
            for (var c = 0; c < node.Count; c++)
            {
                if (Local(node.Child(c).Name) == name) return node.Child(c);
                var deeper = Find(node.Child(c), name);
                if (deeper != null) return deeper;
            }

            return null;
        }

        // A run's text: its properties (m:rPr, w:rPr) left out.
        private static IMarkupNode Strip(IMarkupNode node)
        {
            return new Stripped(node);
        }

        private static string Local(string name)
        {
            var colon = name.IndexOf(':');
            return colon < 0 ? name : name.Substring(colon + 1);
        }

        // ---- LaTeX ----

        // Characters as LaTeX: each mapped symbol as its command, a math letter as its plain one, invisible operators
        // left out, the rest as themselves.
        private static string Chars(string text)
        {
            text = Plain(text);
            var tex = "";
            for (var i = 0; i < text.Length; i++)
            {
                var unit = text.Substring(i, 1);
                if (Ordinal.IndexOf(Invisible, unit, 0) >= 0) continue;
                if (i + 1 < text.Length && text[i] >= 0xD800 && text[i] <= 0xDBFF)
                {
                    tex = Join(tex, text.Substring(i, 2));
                    i++;
                    continue;
                }

                tex = Join(tex, Symbol(unit));
            }

            return tex;
        }

        private static string Symbol(string unit)
        {
            for (var s = 0; s < Symbols.Length; s += 2) if (Symbols[s] == unit) return Symbols[s + 1];
            return unit;
        }

        // Text as \text{...}, each character TeX would read escaped; nothing for blank text. No $ is written, so
        // Markdown's $...$ can always hold the equation.
        private static string Text(string text)
        {
            if (Ordinal.Trim(text).Length == 0) return "";
            var escaped = "";
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                escaped += "{}%#&_".IndexOf(c) >= 0 ? "\\" + text.Substring(i, 1)
                    : c == '\\' ? "\\textbackslash{}" : c == '$' ? "\\textdollar{}"
                    : c == '^' ? "\\textasciicircum{}" : c == '~' ? "\\textasciitilde{}" : text.Substring(i, 1);
            }

            return "\\text{" + escaped + "}";
        }

        // A base with scripts: the base in braces when it is more than one piece, each script bare when it is one
        // character or one command word, else in braces.
        // A base with scripts that were asked for: null when one did not convert (null), so the equation is not read
        // without it; "" when there is none.
        private static string Scripted(string b, string sub, string sup)
        {
            if (b == null || sub == null || sup == null) return null;
            return Script(b, sub.Length == 0 ? null : sub, sup.Length == 0 ? null : sup);
        }

        private static string Script(string b, string sub, string sup)
        {
            if (b == null) return null;
            if ((sub == null && sup == null) || b.Length == 0 || Wrapped(b)) return b + Scripts(sub, sup);
            return "{" + b + "}" + Scripts(sub, sup);
        }

        private static string Scripts(string sub, string sup)
        {
            return (sub == null ? "" : "_" + Arg(sub)) + (sup == null ? "" : Primes(sup) ? sup : "^" + Arg(sup));
        }

        // True for primes only (', ''): TeX writes them after the base, with no ^.
        private static bool Primes(string tex)
        {
            for (var i = 0; i < tex.Length; i++) if (tex[i] != '\'') return false;
            return tex.Length > 0;
        }

        private static string Arg(string tex)
        {
            return (tex.Length == 1 && tex != " ") || (tex.Length > 1 && tex[0] == '\\' && Words(tex.Substring(1))) ? tex : "{" + tex + "}";
        }

        // True for a base that takes scripts as it is: one character, one command, one braced group, a command with its
        // arguments, or one that ends in a closing delimiter.
        private static bool Wrapped(string b)
        {
            if (b.Length == 1 || Surrogate(b)) return true;
            var last = b[b.Length - 1];
            if (last == ')' || last == ']' || last == '|') return true;
            var i = 0;
            if (b[0] == '\\')
            {
                i = 1;
                while (i < b.Length && Letter(b[i])) i++;
                if (i == 1) i = 2;
            }

            while (i < b.Length && (b[i] == '{' || b[i] == '['))
            {
                var close = Closing(b, i);
                if (close < 0) return false;
                i = close + 1;
            }

            return i == b.Length && i > 0;
        }

        // The index of the bracket that closes the one at i, or -1.
        private static int Closing(string text, int i)
        {
            var open = text[i];
            var shut = open == '{' ? '}' : ']';
            var depth = 0;
            for (var k = i; k < text.Length; k++)
            {
                if (text[k] == '\\') { k++; continue; }
                if (text[k] == open) depth++;
                if (text[k] == shut && --depth == 0) return k;
            }

            return -1;
        }

        // A fenced group: \left and \right around content that stands tall, else the plain delimiters.
        private static string Fence(string open, string inner, string close)
        {
            var tall = Ordinal.IndexOf(inner, "\\frac", 0) >= 0 || Ordinal.IndexOf(inner, "\\begin", 0) >= 0 || Ordinal.IndexOf(inner, "\\binom", 0) >= 0 || Ordinal.IndexOf(inner, "\\sum", 0) >= 0 || Ordinal.IndexOf(inner, "\\int", 0) >= 0 || Ordinal.IndexOf(inner, "\\prod", 0) >= 0;
            var left = open.Length == 0 ? "." : Delimiter(open);
            var right = close.Length == 0 ? "." : Delimiter(close);
            if (tall) return Join("\\left" + left, inner) + (EndsInWord(inner) ? " " : "") + "\\right" + right;
            return Join(Join(open.Length == 0 ? "" : Delimiter(open), inner), close.Length == 0 ? "" : Delimiter(close));
        }

        private static string Delimiter(string mark)
        {
            return mark == "{" ? "\\{" : mark == "}" ? "\\}" : Symbol(mark);
        }

        // The matrix environment for a pair of brackets, or null.
        private static string Brackets(string open, string close)
        {
            if (open == "(" && close == ")") return "pmatrix";
            if (open == "[" && close == "]") return "bmatrix";
            if (open == "{" && close == "}") return "Bmatrix";
            if (open == "|" && close == "|") return "vmatrix";
            if (open == "‖" && close == "‖") return "Vmatrix";
            if (open == "{" && close.Length == 0) return "cases";
            return null;
        }

        private static string Accent(string mark)
        {
            if (mark == null || mark.Length != 1) return null;
            var at = Ordinal.IndexOf(Accents, mark, 0);
            if (at < 0) return null;
            return Accents.Substring(at + 1, Accents.IndexOf(' ', at) - at - 1);
        }

        private static string Group(string tex)
        {
            return tex.Length <= 1 ? tex : "{" + tex + "}";
        }

        private static string Wrap(string head, string inner, string tail)
        {
            return inner == null ? null : head + inner + tail;
        }

        // Two pieces of LaTeX one after the other: a space only where a command word, or a bare one-character script,
        // meets a letter, so \alpha x stays two things and _n i does not read as _ni.
        private static string Join(string tex, string part)
        {
            if (tex == null || part == null) return null;
            if (tex.Length == 0 || part.Length == 0 || !Letter(part[0])) return tex + part;
            var script = tex.Length >= 2 && (tex[tex.Length - 2] == '^' || tex[tex.Length - 2] == '_') && tex[tex.Length - 1] != '}';
            return EndsInWord(tex) || script ? tex + " " + part : tex + part;
        }

        // True when LaTeX ends in a command word (\alpha), which a letter after it would lengthen.
        private static bool EndsInWord(string tex)
        {
            var i = tex.Length - 1;
            while (i >= 0 && Letter(tex[i])) i--;
            return i >= 0 && i < tex.Length - 1 && tex[i] == '\\' && (i == 0 || tex[i - 1] != '\\');
        }

        private static bool IsNary(string mark)
        {
            return mark.Length == 1 && Ordinal.IndexOf(Naries, mark, 0) >= 0;
        }

        private static bool Has(string list, string word)
        {
            return word.Length > 0 && Ordinal.IndexOf(list, " " + word + " ", 0) >= 0;
        }

        private static bool Letter(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        private static bool Words(string text)
        {
            for (var i = 0; i < text.Length; i++) if (!Letter(text[i])) return false;
            return text.Length > 0;
        }

        private static bool Surrogate(string text)
        {
            return text.Length == 2 && text[0] >= 0xD800 && text[0] <= 0xDBFF;
        }

        // The index of the &gt; that ends the tag opening at i, past quoted attribute values; -1 for none.
        private static int TagEnd(string xml, int i)
        {
            char quote = '\0';
            for (var k = i + 1; k < xml.Length; k++)
            {
                if (quote != '\0' && xml[k] == quote) quote = '\0';
                else if (quote == '\0' && (xml[k] == '"' || xml[k] == '\'')) quote = xml[k];
                else if (quote == '\0' && xml[k] == '>') return k;
            }

            return -1;
        }

        // A node seen without its run properties: Content reads only the text a run shows.
        private sealed class Stripped : IMarkupNode
        {
            private readonly List<IMarkupNode> kids = new List<IMarkupNode>();
            private readonly IMarkupNode node;

            public Stripped(IMarkupNode node)
            {
                this.node = node;
                for (var c = 0; c < node.Count; c++)
                {
                    var local = Local(node.Child(c).Name);
                    if (local != "rpr" && node.Child(c).Name.IndexOf('#') != 0) this.kids.Add(new Stripped(node.Child(c)));
                    else if (node.Child(c).Name == "#text") this.kids.Add(node.Child(c));
                }
            }

            public string Name { get { return this.node.Name; } }

            public string Text { get { return this.node.Text; } }

            public int Count { get { return this.kids.Count; } }

            public string Attr(string name)
            {
                return this.node.Attr(name);
            }

            public IMarkupNode Child(int index)
            {
                return this.kids[index];
            }
        }
    }
}
