namespace Editor.Control.View
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Formats;

    /// <summary>
    /// An equation's two faces in the page. Drawn: KaTeX's MathML for its LaTeX, through the page's awb-richtext.js
    /// (the island, the popover's preview, and the presentation MathML a copy carries for Word). Typed: Word's linear
    /// format (UnicodeMath: <c>a/b</c>, <c>x^2</c>, <c>√(x)</c>, <c>■(a&amp;b@c&amp;d)</c>), through unicodemathml in
    /// awb-math.js, which loads the first time an equation opens. The LaTeX itself comes from Core's MathTex, and a
    /// LaTeX source shows in linear form only when that form gives back the same LaTeX, so no LaTeX is ever rewritten
    /// by opening it.
    /// </summary>
    public static class EquationMath
    {
        private static readonly List<Action> Waiting = new List<Action>();
        private static Element script;
        private static bool failed;

        /// <summary>True once awb-math.js has loaded.</summary>
        public static bool Ready
        {
            get { return HasLinear(); }
        }

        /// <summary>
        /// Loads awb-math.js once, beside the page's awb-richtext.js, and runs <paramref name="ready"/> when it has loaded
        /// or failed to: <see cref="Ready"/> says which.
        /// </summary>
        public static void Load(Action ready)
        {
            if (Ready || failed)
            {
                ready();
                return;
            }

            Waiting.Add(ready);
            if (script != null) return;

            var document = Window.Instance.Document;
            script = document.CreateElement("script");
            script.Bind("load", (element, evt) => Done());
            script.Bind("error", (element, evt) =>
            {
                failed = true;
                Done();
            });
            script.SetAttribute("src", Url());
            document.Body.AppendChild(script);
        }

        private static void Done()
        {
            var waiting = Waiting.ToArray();
            Waiting.Clear();
            for (var i = 0; i < waiting.Length; i++) waiting[i]();
        }

        /// <summary>The LaTeX of Word linear text, or null when it does not read (or awb-math.js has not loaded).</summary>
        public static string Tex(string linear)
        {
            string mathml = null;
            try
            {
                mathml = linear.Length == 0 ? null : ToMathML(linear);
            }
            catch
            {
                mathml = null;
            }

            if (mathml == null) return null;
            var math = Find(DomMarkup.Parse(mathml), "math");
            return math == null ? null : MathTex.FromLinear(math);
        }

        /// <summary>
        /// The Word linear form of a LaTeX source, or null when none gives back exactly that LaTeX. With
        /// <paramref name="exact"/> false, the closest form (or null when KaTeX or unicodemathml cannot read it).
        /// </summary>
        public static string Linear(string tex, bool exact)
        {
            if (tex.Length == 0) return "";
            var drawn = Drawn(tex);
            if (drawn == null || drawn.TagName.ToLowerCase() != "math" || !Ready) return null;

            string raw = null;
            try
            {
                raw = ToLinear(drawn.OuterHTML);
            }
            catch
            {
                raw = null;
            }

            if (raw == null) return null;
            var plain = MathTex.Plain(raw);
            var tidy = Carets(plain);
            if (Tex(tidy) == tex) return tidy;
            if (Tex(plain) == tex) return plain;
            return exact ? null : tidy;
        }

        /// <summary>KaTeX's math element for a LaTeX source, its error span for one it cannot read, or null without awb-richtext.js.</summary>
        public static Element Drawn(string tex)
        {
            if (tex.Length == 0) return null;
            var parsed = Markdown("$" + tex + "$");
            return parsed == null ? null : parsed.QuerySelector("math") ?? parsed.QuerySelector(".katex-error");
        }

        /// <summary>The presentation MathML KaTeX draws for a LaTeX source (its semantics' first child), or null: what a copy carries for Word.</summary>
        public static string Presentation(string tex)
        {
            var drawn = Drawn(tex);
            var semantics = drawn == null ? null : drawn.QuerySelector("semantics");
            var shown = semantics == null ? null : semantics.FirstElementChild;
            return shown == null || shown.TagName.ToLowerCase() == "annotation" ? null : shown.OuterHTML;
        }

        // Superscript digits (x²) as Word's own linear text writes them: x^2.
        private static string Carets(string text)
        {
            var tidy = "";
            for (var i = 0; i < text.Length; i++)
            {
                var digit = "⁰¹²³⁴⁵⁶⁷⁸⁹".IndexOf(text[i]);
                if (digit < 0)
                {
                    tidy += text.Substring(i, 1);
                    continue;
                }

                var run = "";
                while (i < text.Length && "⁰¹²³⁴⁵⁶⁷⁸⁹".IndexOf(text[i]) >= 0) run += "⁰¹²³⁴⁵⁶⁷⁸⁹".IndexOf(text[i++]).ToString();
                i--;
                tidy += "^" + run;
            }

            return tidy;
        }

        private static IMarkupNode Find(IMarkupNode node, string name)
        {
            for (var c = 0; c < node.Count; c++)
            {
                if (node.Child(c).Name == name) return node.Child(c);
                var deeper = Find(node.Child(c), name);
                if (deeper != null) return deeper;
            }

            return null;
        }

        // awb-math.js beside awb-richtext.js (the product's /js/, the dev pages' js/), else /js/.
        private static string Url()
        {
            var rich = Window.Instance.Document.QuerySelector("script[src*='awb-richtext.js']");
            var src = rich == null ? null : rich.GetAttribute("src");
            var at = src == null ? -1 : src.IndexOf("awb-richtext.js");
            return at < 0 ? "/js/awb-math.js" : src.Substring(0, at) + "awb-math.js";
        }

        // The body of an inert document, so nothing in the answer loads; DOMPurify has cleaned it, with no image.
        private static Element Markdown(string text)
        {
            var rich = DomLibraries.AwbRichText;
            if (rich == null) return null;
            return new DomParser().ParseFromString(rich.ParseMarkdown(text, new DomRichTextOptions { DropImages = true }), "text/html").Body;
        }

        private static bool HasLinear()
        {
            return DomLibraries.AwbMath != null;
        }

        private static string ToMathML(string text)
        {
            var math = DomLibraries.AwbMath;
            return math == null ? null : math.ToMathML(text);
        }

        private static string ToLinear(string mathml)
        {
            var math = DomLibraries.AwbMath;
            return math == null ? null : math.ToUnicodeMath(mathml);
        }
    }
}
