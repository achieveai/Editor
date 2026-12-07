namespace Editor.Demo
{
    using System.Web.Html;

    internal static class Html
    {
        /// <summary>Adds an element to a parent. A test finds it by its data-test name.</summary>
        public static Element Add(Element parent, string tag, string test, string text)
        {
            var element = Window.Instance.Document.CreateElement(tag);
            if (test != null) element.SetAttribute("data-test", test);
            if (text != null) element.TextContent = text;
            parent.AppendChild(element);
            return element;
        }

        /// <summary>Shows the verdict of a check. The page's stylesheet colours it by its data-state.</summary>
        public static void Verdict(Element badge, bool ok, string text)
        {
            badge.SetAttribute("data-state", ok ? "ok" : "diff");
            badge.TextContent = text;
        }
    }
}
