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
    }
}
