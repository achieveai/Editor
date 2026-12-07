namespace Editor.Demo
{
    using System;
    using System.Runtime.CompilerServices;
    using System.Web.Html;
    using Editor.Control.View;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// The demo's island renderers. They are the host's: the editor references none of them. A
    /// note draws its text, an equation KaTeX's MathML, a SMILES its structure and an image its
    /// picture. While Throws is on, every one of them throws, so each island shows its stand-in.
    /// </summary>
    internal sealed class IslandDrawings
    {
        public bool Throws;

        /// <summary>Registers each type, the image with its prop keys in the order its popover shows them.</summary>
        public void AddTo(IslandRenderers renderers)
        {
            renderers.Add("note", new Note(this), new string[0]);
            renderers.Add("math", new Equation(this), new string[0]);
            renderers.Add("smiles", new Smiles(this), new string[0]);
            renderers.Add("image", new Picture(this), new[] { "alt", "src", "width" });
        }

        private void Check()
        {
            if (this.Throws) throw new Exception("renderer throws (debug switch)");
        }

        // An element holding text, never markup.
        private static Element Made(string tag, string text)
        {
            var element = Window.Instance.Document.CreateElement(tag);
            element.TextContent = text;
            return element;
        }

        // A note: its text in a span.
        private sealed class Note : IIslandRenderer
        {
            private readonly IslandDrawings owner;

            public Note(IslandDrawings owner)
            {
                this.owner = owner;
            }

            public void Draw(Element root, string source, Props props)
            {
                this.owner.Check();
                var text = Made("span", source);
                text.SetAttribute("data-test", "note-drawn");
                root.AppendChild(text);
            }
        }

        // An equation: the MathML in KaTeX's answer for "$source$", which Chromium draws with no
        // KaTeX CSS, or KaTeX's own red error span for a source it cannot read. Without
        // awb-richtext.js, or when the Markdown reader takes the $ as text, the source as code.
        // An empty source draws nothing: the page's CSS keeps the island a box that can be picked.
        private sealed class Equation : IIslandRenderer
        {
            private readonly IslandDrawings owner;

            public Equation(IslandDrawings owner)
            {
                this.owner = owner;
            }

            public void Draw(Element root, string source, Props props)
            {
                this.owner.Check();
                if (source.Length == 0) return;

                var parsed = Markdown("$" + source + "$");
                var math = parsed == null ? null : parsed.QuerySelector("math") ?? parsed.QuerySelector(".katex-error");
                root.AppendChild(math ?? Made("code", source));
            }

            // The body of an inert document, so nothing in the answer loads; DOMPurify has cleaned it,
            // with no image (dropImages): KaTeX's error span keeps the source's own markup.
            [Script(@"return window.awbRichText ? new @:DOMParser().parseFromString(window.awbRichText.parseMarkdown(text, { dropImages: true }), 'text/html').body : null;")]
            private static extern Element Markdown(string text);
        }

        // A SMILES: the structure smiles-drawer draws as SVG. Until its module has loaded, and for a
        // source it cannot parse, the source as code. The page repaints every island once the
        // module fires awb-smiles-ready.
        private sealed class Smiles : IIslandRenderer
        {
            private readonly IslandDrawings owner;

            public Smiles(IslandDrawings owner)
            {
                this.owner = owner;
            }

            public void Draw(Element root, string source, Props props)
            {
                this.owner.Check();
                object tree = null;
                if (Ready() && source.Length > 0) Parse(source, parsed => tree = parsed, error => tree = null);
                if (tree == null)
                {
                    if (source.Length > 0) root.AppendChild(Made("code", source));
                    return;
                }

                var svg = Window.Instance.Document.CreateElementNS("http://www.w3.org/2000/svg", "svg");
                root.AppendChild(svg);
                Svg(tree, svg);

                // The drawer leaves only a viewBox, and an SVG with no size draws 0×0 in the island's
                // inline box: give it the size it was drawn for.
                svg.SetAttribute("width", Width.ToString());
                svg.SetAttribute("height", Height.ToString());
            }

            private const int Width = 160;
            private const int Height = 120;

            [Script(@"return !!window.awbSmiles;")]
            private static extern bool Ready();

            [Script(@"window.awbSmiles.parse(source, ok, fail);")]
            private static extern void Parse(string source, Action<object> ok, Action<object> fail);

            [Script(@"new window.awbSmiles.SvgDrawer({ width: 160, height: 120 }).draw(tree, svg, 'light');")] // Width × Height
            private static extern void Svg(object tree, Element svg);
        }

        // An image: an img whose src passes SpecTable.SafeImage, with its alt and width (none: at
        // most 12em, as the sample picture is 3,000 px wide); else, or
        // once it fails to load, its alt as text. The alt is an attribute or text, never markup.
        private sealed class Picture : IIslandRenderer
        {
            private readonly IslandDrawings owner;

            public Picture(IslandDrawings owner)
            {
                this.owner = owner;
            }

            public void Draw(Element root, string source, Props props)
            {
                this.owner.Check();
                var src = props.Get("src");
                var alt = props.Get("alt") ?? "";
                if (src == null || !SpecTable.SafeImage(src))
                {
                    root.AppendChild(Made("span", alt));
                    return;
                }

                var image = Window.Instance.Document.CreateElement("img");
                image.SetAttribute("alt", alt);
                if (props.Get("width") != null) image.SetAttribute("width", props.Get("width"));
                else image.Style.MaxWidth = "12em";

                // It dies with the shadow root's content, which the next paint empties.
                image.Bind("error", (element, evt) =>
                {
                    if (element.ParentNode != null) element.ParentNode.ReplaceChild(Made("span", alt), element);
                });
                image.SetAttribute("src", src);
                root.AppendChild(image);
            }
        }
    }
}
