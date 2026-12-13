namespace Editor.Control.View
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Model;
    using Sunlight.Framework;

    /// <summary>
    /// The renderers a host registered, by object type, with the prop keys each type shows. A
    /// type with none is drawn by the page's CSS from data-text.
    /// </summary>
    public sealed class IslandRenderers
    {
        private static readonly NamedLogger Log = Logger.ForCategory("Editor");

        private readonly StringDictionary<IIslandRenderer> renderers = new StringDictionary<IIslandRenderer>();
        private readonly StringDictionary<string[]> keys = new StringDictionary<string[]>();

        // The type and source of each draw that threw, so each is logged once.
        private readonly StringDictionary<bool> failed = new StringDictionary<bool>();

        /// <summary>
        /// Registers the renderer of <paramref name="type"/>. Its island carries each of
        /// <paramref name="propKeys"/> the object has as data-p-&lt;key&gt;, so a change of one
        /// redraws it.
        /// </summary>
        public void Add(string type, IIslandRenderer renderer, string[] propKeys)
        {
            this.renderers[type] = renderer;
            this.keys[type] = propKeys;
        }

        public bool Has(string type)
        {
            return this.renderers.ContainsKey(type);
        }

        /// <summary>The prop keys registered for <paramref name="type"/>; none for a type with no renderer.</summary>
        public string[] Keys(string type)
        {
            return this.Has(type) ? this.keys[type] : new string[0];
        }

        /// <summary>
        /// Draws an object of a registered type into <paramref name="host"/>'s shadow root, made
        /// open on first use and emptied first. A renderer that throws gets its source drawn as
        /// text in its place, and one Info line per type and source; the caller goes on.
        /// The root ends with a slot, which shows the host's own text: an island's is one
        /// zero-width space (EditorView.Island).
        /// </summary>
        public void Paint(Element host, string type, string source, Props props)
        {
            var root = Shadow(host);
            root.TextContent = "";
            try
            {
                this.renderers[type].Draw(root, source, props);
            }
            catch (Exception)
            {
                // An object that owns no flow, such as an image, shows the first listed prop it has.
                var text = source;
                for (var k = 0; k < this.keys[type].Length && text.Length == 0; k++) text = props.Get(this.keys[type][k]) ?? "";
                root.TextContent = text;

                // The source is kept to log each once; it is never logged (no typed text in logs).
                var key = type + "\n" + source;
                if (!this.failed.ContainsKey(key)) Log.Info("renderer " + type + " failed", new[] { "type", type });
                this.failed[key] = true;
            }

            // Chromium drops a composition that starts just after a shadow host that shows only
            // shadow content, and its commit then types the text a second time. Light text the
            // host shows through a slot keeps the composition.
            root.AppendChild(Window.Instance.Document.CreateElement("slot"));
        }

        private static Element Shadow(Element host)
        {
            var element = (DomElement)(object)host;
            return element.ShadowRoot ?? element.AttachShadow(new DomShadowInit { Mode = "open" });
        }
    }
}
