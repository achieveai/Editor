namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Xunit;

    // One rule, SpecTable.SafeImage, for an image's src.
    // The editor keeps a same-origin relative path or a small base64 picture. Anything else could
    // make every seat that draws the image load it from another host.
    public class ImageTests
    {
        private const string Hello = "Hello world";

        // The Critic's forms. Chromium reads "/\x" and "/<TAB>/x" as "//x", and drops a space
        // ahead of "//", so each loads from another host, as an absolute URL does. Each changes
        // nothing, sends nothing, leaves no undo step and says why: in the popover's src box
        // (Prop) and in a new image (Object). Fails if SafeImage lets one through: a "\", white
        // space or a ":" outside data:image/ in a path, or a path that starts with "//".
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData("//other.example/a.png")]
        [InlineData("/\\evil.example/x.png")]
        [InlineData(" //evil.example/x.png")]
        [InlineData("/\t/evil.example/x.png")]
        [InlineData("https://other.example/a.png")]
        public void An_image_source_that_could_load_from_another_host_changes_nothing_and_says_so(string src)
        {
            var room = WithImage();
            var seat = room.At("A");
            var sent = room.Committed.Count;
            var steps = seat.UndoDepth;

            seat.Execute(Commands.Prop("b", "A.1", "src", src));
            Assert.Equal("image source not allowed", seat.Status);
            seat.Execute(Commands.Object("image", null, Props.Empty.With("src", src)));
            Assert.Equal("image source not allowed", seat.Status);

            Assert.Equal(sent, room.Committed.Count);
            Assert.Equal(steps, seat.UndoDepth);
            Assert.Equal("images/a.png", room.At("B").Doc.Open(Doc.Body).Items[6].Props.Get("src"));
        }

        // The rule's other side, at its edges: what the rule keeps. Fails if SafeImage refuses "..",
        // "%" or "_" in a path, or a data URL of exactly 32,768 units (the product's cap), or keeps one of 32,769 units,
        // an SVG data URL (it can hold script) or a payload that is not base64; or if the playground's cap (512 KiB) is
        // not that host's edge.
        [Fact]
        [Trait("Priority", "P1")]
        public void Safe_image_keeps_relative_paths_and_small_base64_pictures_only()
        {
            const string Png = "data:image/png;base64,";
            Assert.True(SpecTable.SafeImage("../x.jpg"));
            Assert.True(SpecTable.SafeImage("images/a%3a.jpg"));
            Assert.True(SpecTable.SafeImage("images/a_b-c.0.png"));
            Assert.True(SpecTable.SafeImage(Png + new string('A', 32768 - Png.Length)));
            Assert.False(SpecTable.SafeImage(Png + new string('A', 32769 - Png.Length)));
            Assert.False(SpecTable.SafeImage("data:image/svg+xml;base64,PHN2Zz4="));
            Assert.False(SpecTable.SafeImage(Png + "AA!A"));
            Assert.False(SpecTable.SafeImage(""));
            Assert.True(SpecTable.SafeImage(Png + new string('A', 524288 - Png.Length), SpecTable.PictureUnits));
            Assert.False(SpecTable.SafeImage(Png + new string('A', 524289 - Png.Length), SpecTable.PictureUnits));
        }

        // Markdown names a data picture by a label, and its data goes in one definition of the resources block, so a
        // view never shows base64 (Amendment 2). Fails if the text holds the data, if a picture used twice gets two
        // definitions, if the definitions are not sorted, if the text with its resources does not read back as the same
        // pictures, or if the text alone reads a picture without saying "image reference".
        [Fact]
        [Trait("Priority", "P0")]
        public void A_data_picture_writes_as_a_label_and_one_definition_and_reads_back_with_its_data()
        {
            const string Red = "data:image/png;base64,UkVE";
            const string Blue = "data:image/png;base64,QkxVRQ==";
            var seat = new Session("A", "user-A", new Doc(), 0, SpecTable.Standard());
            Assert.Null(seat.Edit(Formats.Markdown.Format, new System.Collections.Generic.List<Formats.FindReplace> { new Formats.FindReplace("", "a ![x](" + Red + ") b ![y](" + Red + ")\n\n![z](" + Blue + ")") }).Error);

            var written = Formats.Markdown.Write(seat.Doc.Open(Doc.Body), seat.Specs, seat.Doc);
            var lines = written.Resources.Split('\n');
            Assert.DoesNotContain("base64", written.Text);
            Assert.Equal(3, lines.Length);
            Assert.Equal("<!-- resources -->", lines[0]);
            Assert.True(string.CompareOrdinal(lines[1], lines[2]) < 0);
            var red = lines[1].EndsWith(Red, System.StringComparison.Ordinal) ? lines[1] : lines[2];
            Assert.Equal("a ![x]" + red.Substring(0, red.IndexOf(']') + 1) + " b ![y]" + red.Substring(0, red.IndexOf(']') + 1), written.Text.Substring(0, written.Text.IndexOf('\n')));

            var back = Formats.Markdown.Read(Formats.Markdown.WithResources(written.Text, written.Resources));
            Assert.Empty(back.Losses);
            var srcs = new System.Collections.Generic.List<string>();
            foreach (var item in back.Items) if (item.Type == "image") srcs.Add(item.Props.Get("src"));
            Assert.Equal(new[] { Red, Red, Blue }, srcs);
            Assert.Contains("image reference", Formats.Markdown.Read(written.Text).Losses);
        }

        // The popover's prop boxes at the command (step 3): an alt typed in is one Set over the
        // image and one undo step; the value it already has sends nothing; a width that is not a
        // whole number from 1 to 2000 sends nothing and says why. Fails if Prop sends a Set for an
        // unchanged value, makes more than one op or step of one edit, or lets "0120" (a leading
        // zero), "2001" or "12px" through.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_image_prop_is_one_set_and_one_step_and_a_same_value_or_bad_width_sends_nothing()
        {
            var room = WithImage();
            var seat = room.At("A");
            var sent = room.Committed.Count;
            var steps = seat.UndoDepth;

            seat.Execute(Commands.Prop("b", "A.1", "alt", "login"));
            Assert.Equal(sent + 1, room.Committed.Count);
            Assert.EndsWith(" Set b 6..7 alt=login", room.Committed[sent]);
            Assert.Equal(steps + 1, seat.UndoDepth);

            seat.Execute(Commands.Prop("b", "A.1", "alt", "login"));
            foreach (var width in new[] { "0120", "2001", "12px" })
            {
                seat.Execute(Commands.Prop("b", "A.1", "width", width));
                Assert.Equal("image width not allowed", seat.Status);
            }

            Assert.Equal(sent + 1, room.Committed.Count);
            Assert.Equal(steps + 1, seat.UndoDepth);
            Assert.Null(room.At("B").Doc.Open(Doc.Body).Items[6].Props.Get("width"));
        }

        // PR #229 review round 4 (EditorDocument.cs:784): a new image took its width as given, so a
        // width the popover refuses later went in with it. Commands.Object holds it to the same rule
        // as Prop: a bad width sends nothing and says why; a good one goes in. Fails if "0120",
        // "2001" or "12px" makes an image, or "640" does not.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_new_image_with_a_bad_width_sends_nothing_and_says_why()
        {
            var room = WithImage();
            var seat = room.At("A");
            var sent = room.Committed.Count;
            room.Selects("A", 1, 1);
            foreach (var width in new[] { "0120", "2001", "12px" })
            {
                seat.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/b.png").With("width", width)));
                Assert.Equal("image width not allowed", seat.Status);
            }

            Assert.Equal(sent, room.Committed.Count);
            seat.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/b.png").With("width", "640")));
            Assert.Equal(sent + 1, room.Committed.Count);
            Assert.Equal("640", room.At("B").Doc.Open(Doc.Body).Items[1].Props.Get("width"));
        }

        // PR #229 review: a new image took its alt as given, so a no-break space stayed one, which
        // Markdown reads back as a space, and every later Markdown Edit was refused; the alt box
        // stored "" for an alt that cleans to nothing. ParaText.Alt is the one rule for both.
        // Fails if the new image's alt is not "a b", if a CR alt is "" rather than off, or if a
        // Markdown Edit afterwards is refused.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_image_alt_is_cleaned_as_typed_text_and_one_that_cleans_to_nothing_is_off()
        {
            var room = WithImage();
            var seat = room.At("A");
            room.Selects("A", 1, 1);
            seat.Execute(Commands.Object("image", null, Props.Empty.With("src", "images/b.png").With("alt", "a" + (char)160 + "b")));
            seat.Execute(Commands.Prop("b", "A.1", "alt", "x"));
            seat.Execute(Commands.Prop("b", "A.1", "alt", "\r"));

            var items = room.At("B").Doc.Open(Doc.Body).Items;
            Assert.Equal("images/b.png", items[1].Props.Get("src"));
            Assert.Equal("a b", items[1].Props.Get("alt"));
            Assert.Equal("images/a.png", items[7].Props.Get("src"));
            Assert.Null(items[7].Props.Get("alt"));
            Assert.Null(seat.Edit(Formats.Markdown.Format, new System.Collections.Generic.List<Formats.FindReplace> { new Formats.FindReplace("Hello", "Hi") }).Error);
        }

        // A's image "images/a.png" at 6 of "Hello world", committed as version 2.
        private static Room WithImage()
        {
            var room = new Room(Hello);
            room.Selects("A", 6, 6);
            room.At("A").Execute(Commands.Object("image", null, Props.Empty.With("src", "images/a.png")));
            return room;
        }
    }
}
