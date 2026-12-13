namespace Editor.Demo
{
    using System.Runtime.CompilerServices;
    using System.Web.Html;
    using Editor.Core.Specs;
    using Sunlight.Framework;

    // The editor demo page (/editor-demo.html): seats A and B and an authority, all in one page;
    // and the playground (/editor-playground.html): one editor with the toolbar.
    internal static class Program
    {
        [EntryPoint]
        public static void Main()
        {
            // The console, and the host's log file through the anonymous /clientlogs.
            Logger.ClearSinks();
            Logger.AddSink(new ConsoleSink());
            Logger.AddSink(new HttpLogSink("/clientlogs", 50, 2000, 500, new WindowTimer()));

            var document = Window.Instance.Document;

            // Pictures picked or pasted here may be up to 512 KiB; the product keeps SpecTable.ImageUnits.
            SpecTable.ImageCap = SpecTable.PictureUnits;

            // The page's build note shows only while this script is missing.
            var missing = document.QuerySelector("[data-test=bundle-missing]");
            if (missing != null) missing.ParentNode.RemoveChild(missing);

            var playground = document.GetElementById("playground");
            if (playground != null)
            {
                document.Title = "Editor playground " + BuildStamp.Id;
                new Playground(playground).Open(Playground.Sample);
                return;
            }

            document.Title = "Editor demo " + BuildStamp.Id;
            new DemoPage(document.GetElementById("demo")).Open(DemoPage.Sample);
        }
    }
}
