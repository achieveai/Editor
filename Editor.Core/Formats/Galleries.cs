namespace Editor.Core.Formats
{
    /// <summary>
    /// What an island's popover offers to put in its source box, as Word's Equation tab does: an equation's Symbols
    /// (a character each, typed as itself in Equation mode and as its command in LaTeX, <see cref="MathTex.Command"/>)
    /// and Templates (structures to fill in and whole equations), and a SMILES's Templates (molecules that replace the
    /// source, groups that go in at the caret). A template's text marks what is picked after it goes in with ‹ and ›
    /// (<see cref="GalleryEntry.Put"/>), so typing replaces it, as Word's placeholders; with none the caret goes after it.
    /// An equation template's two forms give the same LaTeX: the Equation one, read, is the LaTeX one
    /// (<c>EditorKeyboardE2ETests</c> checks each).
    /// </summary>
    public static class Galleries
    {
        // The equation symbols by group: Word's Basic Math, Greek, Operators, Relations, Arrows, and the rest.
        private static readonly string[] SymbolRows =
        {
            "Greek", "α β γ δ ε ζ η θ ι κ λ μ ν ξ π ρ σ τ υ φ χ ψ ω ϵ ϑ ϕ Γ Δ Θ Λ Ξ Π Σ Υ Φ Ψ Ω",
            "Operators", "± ∓ × ÷ · ∘ ∗ ⊕ ⊗ ∑ ∏ ∫ ∬ ∮ ∂ ∇ ∞ °",
            "Relations", "≠ ≤ ≥ ≈ ≡ ∼ ≃ ≅ ∝ ≪ ≫ ⊥ ∥",
            "Sets and logic", "∈ ∉ ∋ ⊂ ⊃ ⊆ ⊇ ∪ ∩ ∅ ∀ ∃ ∄ ¬ ∧ ∨",
            "Arrows", "→ ← ↔ ⇒ ⇐ ⇔ ↦ ↑ ↓",
            "Other", "… ⋯ ⋮ ⋱ ⟨ ⟩ ⌊ ⌋ ⌈ ⌉ ‖ ∠ ℏ ℓ ℜ ℑ ℵ",
        };

        // Equation templates by group, in threes: the name, Word's linear form, and the LaTeX it reads as. A pick right
        // after a command word has a space before it in LaTeX (\sin ‹\theta›), so a letter typed over it ends the word
        // (\sin x, not \sinx); TeX ignores that space, so both forms still read the same.
        private static readonly string[] Structures =
        {
            "Fraction", "(‹a›)/(b)", "\\frac{‹a›}{b}",
            "Superscript", "‹x›^n", "‹x›^n",
            "Subscript", "‹x›_i", "‹x›_i",
            "Subscript and superscript", "‹x›_i^n", "‹x›_i^n",
            "Square root", "√(‹x›)", "\\sqrt{‹x›}",
            "Root", "√(‹n›&x)", "\\sqrt[‹n›]{x}",
            "Summation", "∑_(‹i=1›)^n a_i", "\\sum_{‹i=1›}^n a_i",
            "Product", "∏_(‹i=1›)^n a_i", "\\prod_{‹i=1›}^n a_i",
            "Integral", "∫_a^b ‹f(x)› dx", "\\int_a^b ‹f(x)›dx",
            "Limit", "lim_(x→0) ‹f(x)›", "\\lim_{x\\to0}‹f(x)›",
            "Matrix", "(■(‹a›&b@c&d))", "\\begin{pmatrix}‹a›&b\\\\c&d\\end{pmatrix}",
            "Binomial", "(‹n›¦k)", "\\binom{‹n›}{k}",
            "Absolute value", "|‹x›|", "|‹x›|",
            "Floor", "⌊‹x›⌋", "\\lfloor ‹x›\\rfloor",
            "Ceiling", "⌈‹x›⌉", "\\lceil ‹x›\\rceil",
            "Angle brackets", "⟨‹x›⟩", "\\langle ‹x›\\rangle",
            "Hat", "‹x›̂", "\\hat{‹x›}",
            "Bar", "‹x›̄", "\\bar{‹x›}",
            "Vector", "‹v›⃗", "\\vec{‹v›}",
            "Sine", "sin ‹θ›", "\\sin ‹\\theta›",
            "Logarithm", "log_b ‹x›", "\\log_b ‹x›",
        };

        // Several lines lined up: Word's equation array █(…@…) lines up each &, as LaTeX's aligned; in a one-sided brace
        // {█(…)┤ it is a system. Each & pair is a right column then a left one, so &+& puts the sign in its own column and
        // the terms line up: x under x, y under y.
        private static readonly string[] Systems =
        {
            "System of equations", "{█(‹x+y›&=5@x-y&=1)┤", "\\left\\{\\begin{aligned}‹x+y›&=5\\\\x-y&=1\\end{aligned}\\right.",
            "Steps lined up at =", "█(‹(x+1)^2›&=(x+1)(x+1)@&=x^2+2x+1)", "\\begin{aligned}‹(x+1)^2›&=(x+1)(x+1)\\\\&=x^2+2x+1\\end{aligned}",
            "x and y lined up", "{█(‹2x›&+&3y&=7@x&-&y&=1)┤", "\\left\\{\\begin{alignedat}{2}‹2x›&+&3y&=7\\\\x&-&y&=1\\end{alignedat}\\right.",
            "Three unknowns", "{█(‹x›&+&y&+&z&=6@2x&-&y&+&z&=3@x&+&2y&-&z&=2)┤", "\\left\\{\\begin{alignedat}{3}‹x›&+&y&+&z&=6\\\\2x&-&y&+&z&=3\\\\x&+&2y&-&z&=2\\end{alignedat}\\right.",
            "Piecewise function", "f(x)={■(‹x›,&x≥0@-x,&x<0)┤", "f(x)=\\begin{cases}‹x›,&x\\ge0\\\\-x,&x<0\\end{cases}",
            "Column vector", "(■(‹x›@y))", "\\begin{pmatrix}‹x›\\\\y\\end{pmatrix}",
            "Matrix times vector", "(■(‹a›&b@c&d))(■(x@y))=(■(e@f))", "\\begin{pmatrix}‹a›&b\\\\c&d\\end{pmatrix}\\begin{pmatrix}x\\\\y\\end{pmatrix}=\\begin{pmatrix}e\\\\f\\end{pmatrix}",
        };

        private static readonly string[] Equations =
        {
            "Area of a circle", "A=πr^2", "A=\\pi r^2",
            "Pythagorean theorem", "a^2+b^2=c^2", "a^2+b^2=c^2",
            "Quadratic formula", "x=(-b±√(b^2-4ac))/(2a)", "x=\\frac{-b\\pm\\sqrt{b^2-4ac}}{2a}",
            "Binomial theorem", "(x+a)^n=∑_(k=0)^n (n¦k) x^k a^(n-k)", "(x+a)^n=\\sum_{k=0}^n\\binom{n}{k}x^k a^{n-k}",
            "Taylor expansion", "e^x=1+x/1!+x^2/2!+x^3/3!+⋯", "e^x=1+\\frac{x}{1!}+\\frac{x^2}{2!}+\\frac{x^3}{3!}+\\cdots",
            "Trig identity", "sin^2 θ+cos^2 θ=1", "\\sin^2\\theta+\\cos^2\\theta=1",
            "Euler's identity", "e^(iπ)+1=0", "e^{i\\pi}+1=0",
            "Gaussian integral", "∫_(-∞)^∞ e^(-x^2) dx=√π", "\\int_{-\\infty}^\\infty e^{-x^2}dx=\\sqrt{\\pi}",
            "Mass-energy", "E=mc^2", "E=mc^2",
            "Slope", "m=(y_2-y_1)/(x_2-x_1)", "m=\\frac{y_2-y_1}{x_2-x_1}",
        };

        // SMILES templates in pairs: the name and the SMILES. Molecules replace the source; groups go in at the caret.
        private static readonly string[] Molecules =
        {
            "Water", "O", "Ammonia", "N", "Methane", "C", "Carbon dioxide", "O=C=O", "Ethanol", "CCO",
            "Acetic acid", "CC(=O)O", "Acetone", "CC(=O)C", "Ethylene", "C=C", "Acetylene", "C#C", "Urea", "NC(=O)N",
            "Glycine", "NCC(=O)O", "Cyclohexane", "C1CCCCC1", "Benzene", "c1ccccc1", "Toluene", "Cc1ccccc1",
            "Phenol", "Oc1ccccc1", "Pyridine", "c1ccncc1", "Naphthalene", "c1ccc2ccccc2c1",
            "Glucose", "OC[C@H]1OC(O)[C@H](O)[C@@H](O)[C@@H]1O", "Caffeine", "CN1C=NC2=C1C(=O)N(C(=O)N2C)C",
            "Aspirin", "CC(=O)Oc1ccccc1C(=O)O", "Paracetamol", "CC(=O)Nc1ccc(O)cc1", "Ibuprofen", "CC(C)Cc1ccc(cc1)C(C)C(=O)O",
        };

        private static readonly string[] Groups =
        {
            "Methyl", "C", "Hydroxyl", "O", "Amine", "N", "Carbonyl", "C(=O)", "Carboxyl", "C(=O)O", "Ester", "C(=O)OC",
            "Amide", "C(=O)N", "Nitrile", "C#N", "Nitro", "[N+](=O)[O-]", "Phenyl", "c1ccccc1", "Chlorine", "Cl",
            "Fluorine", "F", "Bromine", "Br", "Double bond", "=", "Triple bond", "#", "Branch", "(‹›)",
        };

        /// <summary>An equation's symbols, by group.</summary>
        public static GalleryGroup[] EquationSymbols()
        {
            var groups = new GalleryGroup[SymbolRows.Length / 2];
            for (var g = 0; g < groups.Length; g++)
            {
                var symbols = SymbolRows[2 * g + 1].Split(' ');
                var entries = new GalleryEntry[symbols.Length];
                for (var s = 0; s < symbols.Length; s++) entries[s] = new GalleryEntry(MathTex.Command(symbols[s]), symbols[s], MathTex.Command(symbols[s]));
                groups[g] = new GalleryGroup(SymbolRows[2 * g], false, false, entries);
            }

            return groups;
        }

        /// <summary>An equation's templates: structures to fill in, lines lined up (systems, steps, vectors), then whole equations.</summary>
        public static GalleryGroup[] EquationTemplates()
        {
            return new[] { new GalleryGroup("Structures", false, false, Threes(Structures)), new GalleryGroup("Systems and steps", false, true, Threes(Systems)), new GalleryGroup("Equations", false, true, Threes(Equations)) };
        }

        /// <summary>A SMILES's templates: molecules, which replace the source, and groups, which go in at the caret.</summary>
        public static GalleryGroup[] SmilesTemplates()
        {
            return new[] { new GalleryGroup("Molecules", true, false, Pairs(Molecules)), new GalleryGroup("Groups", false, false, Pairs(Groups)) };
        }

        private static GalleryEntry[] Threes(string[] rows)
        {
            var entries = new GalleryEntry[rows.Length / 3];
            for (var i = 0; i < entries.Length; i++) entries[i] = new GalleryEntry(rows[3 * i], rows[3 * i + 1], rows[3 * i + 2]);
            return entries;
        }

        private static GalleryEntry[] Pairs(string[] rows)
        {
            var entries = new GalleryEntry[rows.Length / 2];
            for (var i = 0; i < entries.Length; i++) entries[i] = new GalleryEntry(rows[2 * i], rows[2 * i + 1], null);
            return entries;
        }
    }

    /// <summary>A named group of a gallery; <see cref="Whole"/> entries replace the whole source; <see cref="Rows"/> ones show one a row, named (whole equations).</summary>
    public sealed class GalleryGroup
    {
        public GalleryGroup(string name, bool whole, bool rows, GalleryEntry[] entries)
        {
            this.Name = name;
            this.Whole = whole;
            this.Rows = rows;
            this.Entries = entries;
        }

        public readonly string Name;
        public readonly bool Whole;
        public readonly bool Rows;
        public readonly GalleryEntry[] Entries;
    }

    /// <summary>
    /// One thing to put in a source box: its name, its text (an equation's in Word's linear form) and, for an equation,
    /// its LaTeX; null for a SMILES.
    /// </summary>
    public sealed class GalleryEntry
    {
        /// <summary>The marks around what is picked once a text goes in.</summary>
        public const char PickStart = '‹';
        public const char PickEnd = '›';

        public GalleryEntry(string name, string text, string tex)
        {
            this.Name = name;
            this.Text = text;
            this.Tex = tex;
        }

        public readonly string Name;
        public readonly string Text;
        public readonly string Tex;

        /// <summary>The text without its marks, as it goes in.</summary>
        public static string Plain(string text)
        {
            return text.Replace(PickStart.ToString(), "").Replace(PickEnd.ToString(), "");
        }

        /// <summary>
        /// Where the pick of a marked text starts and ends in its plain text, as {start, end}; the end of the text,
        /// twice, when it marks none.
        /// </summary>
        public static int[] Put(string text)
        {
            var start = text.IndexOf(PickStart);
            if (start < 0) return new[] { text.Length, text.Length };
            var end = text.IndexOf(PickEnd);
            return new[] { start, end < start ? start : end - 1 };
        }
    }
}
