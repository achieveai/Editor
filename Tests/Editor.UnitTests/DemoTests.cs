namespace Editor.UnitTests
{
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Demo;
    using SunlightUnit;

    /// <summary>The demo page (Editor.Demo), driven through its buttons as a tester does.</summary>
    [TestFixture]
    public class DemoTests
    {
        // PR #229 review (thread at DemoPage.cs:144): no test pressed the LLM seat's buttons. Seat
        // A bolds "Hello", which the LLM seat holds; Read takes it in and shows it; Edit replaces
        // "big", which reaches seat B's editor; Undo puts it back there. Fails if a button is not
        // wired to its seat, Read leaves the edit held, or Edit or Undo does not reach the other seat.
        [Test]
        public static void The_LLM_seat_s_Read_Edit_and_Undo_buttons_reach_the_other_seats(Assert assert)
        {
            var root = Window.Instance.Document.CreateElement("div");
            Window.Instance.Document.Body.AppendChild(root);
            var page = new DemoPage(root);
            page.Open(DemoPage.Sample);
            var a = root.QuerySelector("[data-test=editor-A]");
            var b = root.QuerySelector("[data-test=editor-B]");

            var hello = a.FirstChild.FirstChild.FirstChild;
            a.Focus();
            TestDom.Span(hello, 0, hello, 5);
            TestDom.Click(root.QuerySelector("[data-test=bold-A]"));
            assert.Equal(b.QuerySelectorAll(".bold").Length, 1, "seat A's bold reaches seat B");

            TestDom.Click(root.QuerySelector("[data-test=read-L]"));
            var read = root.QuerySelector("[data-test=read-box-L]").TextContent;
            assert.Equal(read, "**Hello** big world", "Read takes in the held bold and shows it");

            ((TextAreaElement)root.QuerySelector("[data-test=find-1-L]")).Value = "big";
            ((TextAreaElement)root.QuerySelector("[data-test=replace-1-L]")).Value = "huge";
            TestDom.Click(root.QuerySelector("[data-test=edit-L]"));
            assert.Equal(b.TextContent, "Hello huge world", "Edit reaches seat B's editor");
            assert.Equal(a.TextContent, "Hello huge world", "and seat A's");

            TestDom.Click(root.QuerySelector("[data-test=undo-L]"));
            assert.Equal(b.TextContent, "Hello big world", "Undo puts it back in seat B's editor");
            assert.Equal(root.QuerySelector("[data-test=edit-result-L]").GetAttribute("data-state"), "ok", "and says so");

            page.Close();
            root.ParentNode.RemoveChild(root);
        }

        // Gap left after PR #229: Layout.Save answers null for a file over its size bounds as well
        // as for a layout that cannot hold the edit, and Save preview called every null a layout
        // refusal. A fenced block of 5,001 lines (fast to read) is over the line bound: the preview
        // names the size, and a small file still previews. Fails if the size refusal reads as a
        // layout one.
        [Test]
        public static void Save_preview_tells_a_file_over_the_size_limit_from_a_layout_refusal(Assert assert)
        {
            var root = Window.Instance.Document.CreateElement("div");
            Window.Instance.Document.Body.AppendChild(root);
            var page = new DemoPage(root);
            page.Open(DemoPage.Sample);
            var markdown = (TextAreaElement)root.QuerySelector("[data-test=load-md]");
            var lines = "";
            for (var i = 0; i < 5001; i++) lines += "x\n";

            markdown.Value = "```\n" + lines + "```\n";
            TestDom.Click(root.QuerySelector("[data-test=load-md-button]"));
            TestDom.Click(root.QuerySelector("[data-test=save-preview]"));
            var big = root.QuerySelector("[data-test=save-diff]").TextContent;
            assert.IsTrue(big.IndexOf("size limit") >= 0, "a file over the line bound is refused for its size: " + big);
            assert.IsTrue(big.IndexOf("layout") < 0, "not as a layout refusal: " + big);

            markdown.Value = "Hello\n";
            TestDom.Click(root.QuerySelector("[data-test=load-md-button]"));
            TestDom.Click(root.QuerySelector("[data-test=save-preview]"));
            assert.Equal(root.QuerySelector("[data-test=save-diff]").TextContent, "Save writes the file back byte for byte.", "a small file still previews");

            page.Close();
            root.ParentNode.RemoveChild(root);
        }

        // PR #249 review (thread at DemoTests.cs:56): the case above refuses a file already over the bound; none
        // grew a small file past it, so the preview's check of the saved text (Layout.Over) could go unnoticed. A
        // short file, then 2,501 one-letter paragraphs from the LLM seat: the save would be 5,003 lines. Fails if the
        // preview shows a diff, or calls it a layout refusal.
        [Test]
        public static void Save_preview_refuses_an_edit_that_grows_the_file_past_the_size_limit(Assert assert)
        {
            var root = Window.Instance.Document.CreateElement("div");
            Window.Instance.Document.Body.AppendChild(root);
            var page = new DemoPage(root);
            page.Open(DemoPage.Sample);
            ((TextAreaElement)root.QuerySelector("[data-test=load-md]")).Value = "Hello\n";
            TestDom.Click(root.QuerySelector("[data-test=load-md-button]"));
            var more = "Hello";
            for (var i = 0; i < 2501; i++) more += "\n\nx";

            TestDom.Click(root.QuerySelector("[data-test=read-L]"));
            ((TextAreaElement)root.QuerySelector("[data-test=find-1-L]")).Value = "Hello";
            ((TextAreaElement)root.QuerySelector("[data-test=replace-1-L]")).Value = more;
            TestDom.Click(root.QuerySelector("[data-test=edit-L]"));
            assert.Equal(root.QuerySelector("[data-test=edit-result-L]").GetAttribute("data-state"), "ok", "the LLM seat's edit lands");
            TestDom.Click(root.QuerySelector("[data-test=save-preview]"));

            var shown = root.QuerySelector("[data-test=save-diff]").TextContent;
            assert.IsTrue(shown.IndexOf("saved file would be over the size limit") >= 0, "the save is refused for its size: " + (shown.Length > 120 ? shown.Substring(0, 120) : shown));
            assert.IsTrue(shown.IndexOf("layout") < 0, "not as a layout refusal");

            page.Close();
            root.ParentNode.RemoveChild(root);
        }
    }
}
