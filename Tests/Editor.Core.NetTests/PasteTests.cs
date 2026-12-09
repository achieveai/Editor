namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Xunit;

    // Contract "a paste is one edit": Session.Paste
    // reads the html, else the plain text, and runs one command; Status names what the last paste
    // did not keep. The page's paste listener only hands the clipboard's two types to Paste.
    public class PasteTests
    {
        // Rows 4-8, an img only (an unsafe src: a safe one is
        // an image now), status. Fails if Status keeps an older paste's losses, is not "" for
        // a paste that kept all, does not say a reader is missing, or if a paste that brings
        // nothing still makes a batch; or if a paste is not one Insert after the caret, or Pasted
        // does not name what was read.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_paste_is_one_Insert_and_Status_names_only_what_the_last_paste_did_not_keep()
        {
            var room = new Room("ab");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            var kinds = new List<string>();
            seat.Pasted += kind => kinds.Add(kind);
            room.Selects("A", 3, 3);

            seat.Paste("<p><small>c</small></p>", "c");
            Assert.Equal("size not kept", seat.Status);
            seat.Paste("<p>d</p>", null);
            Assert.Equal("", seat.Status);
            seat.Paste("<img src=\"https://other.example/a.png\">", "");
            Assert.Equal("image src not kept", seat.Status);
            seat.Paste(null, "e");
            Assert.Equal("", seat.Status);
            seat.Html = null;
            seat.Paste("<p>f</p>", "f");
            Assert.Equal("formatting not kept: no html reader", seat.Status);

            Assert.Equal(new List<string> { "html", "html", "html", "text", "text" }, kinds);
            Assert.Equal(
                new List<string> { "A#1 1→2 Insert b@3 \"c\"", "A#2 2→3 Insert b@4 \"d\"", "A#3 3→4 Insert b@5 \"e\"", "A#4 4→5 Insert b@6 \"f\"" },
                room.Committed);
            room.AllRead("abcdef", 5);
        }

        // PR #229 review: a pasted image whose alt cleans to nothing (a CR) kept alt "", which
        // Markdown reads back as no alt, so every later Markdown Edit was refused; a pasted link
        // whose href decodes to a blank line kept it, and its Markdown link split into two
        // paragraphs. Fails if the alt is "" rather than off, if the link keeps a tab or a line
        // break (a browser's URL parser drops them), or if a Markdown Edit after the paste is refused.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_pasted_alt_that_cleans_to_nothing_is_off_and_a_pasted_link_drops_its_line_breaks()
        {
            var room = new Room("ab");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            room.Selects("A", 3, 3);
            seat.Paste("<p><img src=\"images/a.png\" alt=\"&#13;\"><a href=\"https://e.com/a&#10;&#10;b&#9;c\">x</a></p>", null);

            var items = seat.Doc.Open(Model.Doc.Body).Items;
            Assert.Equal("images/a.png", items[3].Props.Get("src"));
            Assert.Null(items[3].Props.Get("alt"));
            Assert.Equal("https://e.com/abc", items[4].Props.Get(SpecTable.Link));
            Assert.Equal("ab![](images/a.png)[x](https://e.com/abc)", Markdown.Write(seat.Doc.Open(Model.Doc.Body), SpecTable.Standard(), seat.Doc).Text);
            Assert.Null(seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("ab![", "AB![") }).Error);
        }

        // PR #249 review (thread at PasteTests.cs:57): the case above pastes only a tab and line feeds. Any other C0
        // control character and DEL go from a pasted link too (Html reads it through SpecTable.NoControls). Fails if
        // the link keeps U+0001 or DEL, or its Markdown does not read back.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_pasted_link_drops_every_C0_control_character_and_DEL()
        {
            var room = new Room("ab");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            room.Selects("A", 3, 3);
            seat.Paste("<p><a href=\"https://e.com/a&#1;b&#127;c\">x</a></p>", null);

            Assert.Equal("https://e.com/abc", seat.Doc.Open(Model.Doc.Body).Items[3].Props.Get(SpecTable.Link));
            Assert.Equal("ab[x](https://e.com/abc)", Markdown.Write(seat.Doc.Open(Model.Doc.Body), SpecTable.Standard(), seat.Doc).Text);
            Assert.Null(seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("ab[", "AB[") }).Error);
        }

        // Over the selection, the first pasted block joins the caret's
        // paragraph and keeps its type; the caret's tail joins the last block. On a line with no
        // text the first block's shape is Set in the same batch, so a heading line pasted with a
        // bullet is a bullet, not a bulleted heading (row m6-heading); a first block with no shape
        // leaves the line's. Fails if the first block brings its own break, the
        // tail stays behind, the selection is not hidden, the paste sets nothing, leaves the heading or
        // spends a second batch, or clears the line's bullet.
        [Fact]
        [Trait("Priority", "P1")]
        public void The_first_pasted_block_joins_the_caret_line_and_an_empty_line_takes_its_shape()
        {
            var room = new Room("abcd");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            room.Selects("A", 3, 4);
            seat.Paste("<p>X</p><h1>Y</h1><ul><li>Z</li></ul>", null);
            room.AllRead("abX¶Y¶Zd", 2);
            Assert.Equal("-; 1; -", room.Shapes(SpecTable.Heading));
            Assert.Equal("-; -; bullet", room.Shapes(SpecTable.List));
            Assert.Equal(8, seat.Selection.From);
            Assert.EndsWith("; Set b 8..9 deleted:A.1=1", room.Committed[0]);

            var heading = new Room("ab\n");
            var line = heading.At("A");
            line.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            heading.Selects("A", 4, 4);
            line.Execute(Commands.Block(SpecTable.Heading, "1"));
            line.Paste("<ul><li>One</li><li>Two</li></ul>", null);
            heading.AllRead("ab¶One¶Two", 3);
            Assert.Equal("-; -; -", heading.Shapes(SpecTable.Heading));
            Assert.Equal("-; bullet; bullet", heading.Shapes(SpecTable.List));
            Assert.EndsWith("; Set b 3..7 heading=null; Set b 3..7 list=bullet", heading.Committed[1]);

            var bullet = new Room("ab\n");
            var item = bullet.At("A");
            item.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            bullet.Selects("A", 4, 4);
            item.Execute(Commands.Block(SpecTable.List, "bullet"));
            item.Paste("<span>phrase</span>", "phrase");
            bullet.AllRead("ab¶phrase", 3);
            Assert.Equal("-; bullet", bullet.Shapes(SpecTable.List));
            Assert.Equal("A#2 2→3 Insert b@4 \"phrase\"", bullet.Committed[1]);
        }

        // Plain-text lines: each line feed starts a paragraph whose shape
        // continues the caret's (a bullet goes on); the characters take the caret's look, as
        // typing does; a carriage return is dropped and a tab is a space (Clean). Fails if the new
        // lines are plain paragraphs, the text is not bold, or a \r lands.
        [Fact]
        [Trait("Priority", "P1")]
        public void Plain_text_pastes_one_paragraph_per_line_in_the_carets_look()
        {
            var room = new Room("abcd");
            var seat = room.At("A");
            room.Selects("A", 1, 5);
            seat.Execute(Commands.Toggle(SpecTable.Bold));
            seat.Execute(Commands.Block(SpecTable.List, "bullet"));
            room.Selects("A", 3, 3);
            seat.Paste(null, "one\r\ntwo\tx");
            room.AllRead("abone¶two xcd", 4);
            Assert.Equal("abonetwo xcd", room.Bold());
            Assert.Equal("bullet; bullet", room.Shapes(SpecTable.List));
            Assert.Equal("", seat.Status);
        }

        // PR #229 review (DocJson.cs:327): a plain paste committed a vertical tab, which the
        // snapshot reader refuses, so the next tab could not join. Clean is the one text contract
        // of paste, submit and load: it leaves no character DocJson refuses in text Markdown writes
        // (U+0000 to U+001F, U+00A0). A tab, a vertical tab, a form feed and a no-break space are
        // spaces; every other control character is dropped. Fails if any pasted control character
        // lands (plain or HTML), or the new tab's join throws.
        [Fact]
        [Trait("Priority", "P0")]
        public void Pasted_control_characters_are_cleaned_so_the_next_tab_joins()
        {
            var room = new Room("x");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            room.Selects("A", 2, 2);
            seat.Paste(null, "a\u0001\u0008b\vc\fd\u000E\u001B\u001Fe\u00A0f\0g");
            seat.Paste("<p>h\u000Bi\u0001j</p>", "unused");
            room.AllRead("xab c de fgh ij", 3);

            var c = room.Join("C");
            c.Select(Sel.Caret(Doc.Body, 1));
            c.Execute(Commands.Type("z"));
            room.AllRead("zxab c de fgh ij", 4);
        }

        // The one text rule, for a host's own batch check (EditorDocument.Refusal): every character
        // DocJson refuses in text Markdown writes is one Clean changes, and Clean leaves every other
        // BMP unit as it is. Fails if Clean lets a refused character through or changes another one.
        [Fact]
        [Trait("Priority", "P0")]
        public void Clean_changes_exactly_the_characters_a_snapshot_refuses()
        {
            for (var code = 0; code <= 0xFFFF; code++)
            {
                if (code >= 0xD800 && code <= 0xDFFF) continue;
                var unit = ((char)code).ToString();
                var refused = code < 0x20 || code == 0xA0;
                Assert.True(refused == (Surface.ParaText.Clean(unit) != unit), "U+" + code.ToString("X4"));
                Assert.True(Surface.ParaText.Clean(unit).Length == 0 || Surface.ParaText.Clean(unit) == " " || !refused, "U+" + code.ToString("X4"));
            }
        }

        // PR #229 review round 3 (PasteTests.cs:171): the loop above skips the surrogate units, so
        // nothing showed that Clean keeps them. It keeps each one alone and a pair as it is, and a
        // pasted emoji (a pair) and a lone surrogate land as written, plain or HTML, and a new
        // tab's join takes them. Fails if Clean drops or changes a surrogate unit, if a paste
        // loses or splits one, or if the dump a new tab reads refuses it.
        [Fact]
        [Trait("Priority", "P1")]
        public void Clean_keeps_surrogates_and_a_pasted_pair_or_lone_one_round_trips()
        {
            for (var code = 0xD800; code <= 0xDFFF; code++)
            {
                var unit = ((char)code).ToString();
                Assert.True(Surface.ParaText.Clean(unit) == unit, "U+" + code.ToString("X4"));
            }

            Assert.Equal("a😀b", Surface.ParaText.Clean("a😀b"));

            var room = new Room("x");
            var seat = room.At("A");
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard());
            room.Selects("A", 2, 2);
            seat.Paste(null, "a😀\uD800b");
            seat.Paste("<p>\uDE00c😁</p>", "unused");
            room.AllRead("xa😀\uD800b\uDE00c😁", 3);

            var c = room.Join("C");
            c.Select(Sel.Caret(Doc.Body, 1));
            c.Execute(Commands.Type("z"));
            room.AllRead("zxa😀\uD800b\uDE00c😁", 4);
        }
    }
}
