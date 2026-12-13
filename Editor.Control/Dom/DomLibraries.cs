namespace Editor.Control.Dom
{
    using System;
    using System.Runtime.CompilerServices;
    using System.Web.Html;

    // Typed C# views of the libraries a page may load (awb-richtext.js as window.awbRichText, awb-math.js as
    // window.awbMath, smiles-drawer as window.awbSmiles; the pages draw and type equations and SMILES with them),
    // requestIdleCallback and Reflect.construct.
    // Declarations only: they emit no JavaScript. They live here, not in Editor.Demo, because the browser tests compile
    // the demo's sources and SunlightTestAdapter cannot read NScript type attributes in a test assembly.

    [ImportedType, IgnoreNamespace, ScriptName("window")]
    public static class DomLibraries
    {
        /// <summary>awb-richtext.js, or undefined until it has loaded.</summary>
        public static extern DomRichText AwbRichText { get; }

        /// <summary>awb-math.js (Word's linear format), or undefined until it has loaded.</summary>
        public static extern DomMath AwbMath { get; }

        /// <summary>smiles-drawer, or undefined until its module has loaded.</summary>
        public static extern DomSmiles AwbSmiles { get; }

        public static extern void RequestIdleCallback(Action action, DomIdleOptions options);
    }

    [JsonType]
    public sealed class DomIdleOptions
    {
        public extern int Timeout { get; set; }
    }

    [ImportedType, IgnoreNamespace, ScriptName("Object")]
    public sealed class DomRichText
    {
        /// <summary>The Markdown as HTML, cleaned by DOMPurify.</summary>
        public extern string ParseMarkdown(string markdown, DomRichTextOptions options);
    }

    [JsonType]
    public sealed class DomRichTextOptions
    {
        public extern bool DropImages { get; set; }
    }

    [ImportedType, IgnoreNamespace, ScriptName("Object")]
    public sealed class DomMath
    {
        /// <summary>Word's linear format (UnicodeMath) as presentation MathML.</summary>
        public extern string ToMathML(string linear);

        /// <summary>Presentation MathML as Word's linear format.</summary>
        public extern string ToUnicodeMath(string mathml);
    }

    [ImportedType, IgnoreNamespace, ScriptName("Object")]
    public sealed class DomSmiles
    {
        /// <summary>Parses a SMILES: ok gets its tree, fail its error, before this returns.</summary>
        public extern void Parse(string source, Action<object> ok, Action<object> fail);

        /// <summary>The SvgDrawer class, for <see cref="DomReflect.Construct"/>: NScript drops a namespace from an imported constructor.</summary>
        [ScriptName("SvgDrawer")]
        public extern object SvgDrawer { get; }
    }

    [ImportedType, IgnoreNamespace, ScriptName("Object")]
    public sealed class DomSmilesDrawer
    {
        public extern void Draw(object tree, Element svg, string theme);
    }

    [JsonType]
    public sealed class DomSmilesSize
    {
        public extern int Width { get; set; }

        public extern int Height { get; set; }
    }

    [ImportedType, IgnoreNamespace, ScriptName("Reflect")]
    public static class DomReflect
    {
        /// <summary>new target(...args).</summary>
        public static extern object Construct(object target, NativeArray args);
    }
}
