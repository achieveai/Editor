namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Specs;
    using Xunit;

    // Contract "a copy is the selection as HTML and plain text":
    // Session.Copy writes Html.Slice of the selection. The page's copy listener puts Text on the
    // clipboard as text/html and Content without its first "\n" as text/plain, one line per paragraph.
    public class CopyTests
    {
        // Rows 5-2, 5-4 and 5-7. Fails if the slice's first break is plain, or takes the shape of the
        // paragraph after from (the copy of a bullet's tail would lose its bullet), if a break
        // inside the selection is dropped (the plain text would be one line), or if a caret or a
        // seat with no html writer copies anything (the browser's own copy runs then).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_copy_starts_with_the_shape_of_the_paragraph_it_starts_in_and_writes_one_line_per_paragraph()
        {
            var room = new Room("ab\ncd\nef");
            var seat = room.At("A");
            room.Selects("A", 4, 4);
            seat.Execute(Commands.Block(SpecTable.List, "bullet"));
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());

            room.Selects("A", 5, 8);
            var copied = seat.Copy();
            Assert.Equal("<ul>\n<li>d</li>\n</ul>\n<p>e</p>", copied.Text);
            Assert.Equal("d\ne", copied.Content.Substring(1));

            room.Selects("A", 5, 5);
            Assert.Null(seat.Copy());
            room.Selects("A", 5, 8);
            seat.Html = null;
            Assert.Null(seat.Copy());
        }

        // As Html.Slice says: Fails if Slice keeps struck items (struck text reads back plain, so a paste
        // of it would be live text again) or hidden ones (deleted text, and the break of a line
        // joined by a delete, would come back on paste).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_copy_leaves_out_struck_and_hidden_items()
        {
            var room = new Room("Hello big world");
            room.Stall("A");
            room.Stall("B");
            room.Selects("A", 7, 11);
            room.At("A").Execute(Commands.Delete);
            room.Reads("B", "Hello biXg world");
            room.Unstall("A");
            room.Unstall("B");
            Assert.Equal("biXg ", room.Struck());

            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            room.Selects("A", 1, 17);
            var copied = seat.Copy();
            Assert.Equal("<p>Hello world</p>", copied.Text);
            Assert.Equal("Hello world", copied.Content.Substring(1));

            var joined = new Room("ab\ncd");
            var line = joined.At("A");
            line.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            joined.Selects("A", 2, 5);
            line.Execute(Commands.Delete);
            joined.AllRead("ad", 2);
            joined.Selects("A", 1, 6);
            copied = line.Copy();
            Assert.Equal("<p>ad</p>", copied.Text);
            Assert.Equal("ad", copied.Content.Substring(1));
        }
    }
}
