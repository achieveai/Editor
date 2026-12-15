namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using System.IO;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "a save keeps the file's layout": a file read into
    // the editor and saved with no edit comes back byte for byte; an edit changes only the lines of
    // the block it edited. The goldens are real Markdown files of this repo and sandbox-plugins.
    public class FileLayoutTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        public static IEnumerable<object[]> Goldens()
        {
            foreach (var path in Directory.GetFiles(Path.Combine(System.AppContext.BaseDirectory, "Goldens", "md"), "*.md"))
            {
                yield return new object[] { Path.GetFileName(path) };
            }
        }

        // One load per golden (a load of the largest takes seconds on .NET).
        // Fails if a block nobody edited is written in the editor's own Markdown instead of the
        // file's bytes, if the reader turns a block the writer would mangle into items
        // instead of a raw block, if an edit of one paragraph moves a byte of any other
        // block, or if it leaves the edited paragraph wrapped over several lines (one edited
        // paragraph is one line).
        [Theory]
        [MemberData(nameof(Goldens))]
        [Trait("Priority", "P0")]
        public void A_golden_saves_byte_identical_and_one_edit_changes_only_its_block_s_lines(string name)
        {
            var text = Golden(name);
            var seat = Loaded(text);
            Assert.Equal(text, Layout.Save(text, seat.Doc, Specs));

            var read = Markdown.ReadFile(text);
            var word = "";
            var block = -1;
            var written = Markdown.Write(seat.Doc.Open(Doc.Body), Specs, seat.Doc).Text;
            var b = 0;
            for (var i = 0; i + 1 < read.Items.Count && block < 0; i++)
            {
                if (read.Items[i].Kind != ItemKind.Break) continue;
                b++;
                if (read.Items[i + 1].Kind != ItemKind.Char) continue;
                var end = b < read.BlockAt.Count ? read.BlockAt[b] : text.Length;
                foreach (var token in text.Substring(read.BlockAt[b - 1], end - read.BlockAt[b - 1]).Split(' ', '\n'))
                {
                    if (block < 0 && token.Length >= 6 && IsWord(token) && Count(text, token) == 1 && Count(written, token) == 1)
                    {
                        word = token;
                        block = b;
                    }
                }
            }
            Assert.True(block > 0, name + ": no word to edit");
            var edit = seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace(word, word + "Q") });
            Assert.Null(edit.Error);
            var saved = Layout.Save(text, seat.Doc, Specs);

            var from = read.BlockAt[block - 1];
            var to = block < read.BlockAt.Count ? read.BlockAt[block] : text.Length;
            var head = text.Substring(0, from);
            var tail = text.Substring(to);
            Assert.StartsWith(head, saved);
            Assert.EndsWith(tail, saved);
            var middle = saved.Substring(head.Length, saved.Length - head.Length - tail.Length).TrimEnd('\n');
            Assert.Contains(word + "Q", middle);
            Assert.DoesNotContain("\n", middle);
        }

        // PR #284 review (thread at Markdown.cs:1193): only a & that starts a digit's reference (&#48; to &#57;) is
        // escaped. Fails if the writer escapes any & before a # again: "a &#x;" would write "a \&#x;", so the block
        // would read as raw text (locked) and a save of another block would still have to keep it byte-exact.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_ampersand_hash_that_is_no_digit_reference_stays_editable_and_byte_exact()
        {
            foreach (var text in new[] { "a &#x;\n", "a &#;\n", "a & # b\n" })
            {
                Assert.Equal("text", Shown(text, 1));
                Assert.Equal(text, Saved(text, null, null));
                Assert.Equal(text.Replace("a ", "a ZZ "), Saved(text, "a ", "a ZZ "));
            }

            Assert.Equal("a ZZ \\&#50;\n", Saved("a \\&#50;\n", "a ", "a ZZ "));
        }

        // PR #284 review round 3 (thread at Markdown.cs:1219): the previous writer escaped every & before a #, so its
        // files hold "a \&#x;". Fails if that spelling locks the block, or a save with no edit changes its bytes; an edit
        // writes the writer's own spelling, which reads as the same text.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_older_writers_escaped_ampersand_hash_stays_editable_and_byte_exact()
        {
            var text = "a \\&#x;\n";
            Assert.Equal("text", Shown(text, 1));
            Assert.Equal(text, Saved(text, null, null));
            Assert.Equal("a ZZ &#x;\n", Saved(text, "a ", "a ZZ "));
            Assert.Equal("a ZZ &#x;", ParaText.Text(Loaded("a ZZ &#x;\n").Doc.Open(Doc.Body), 0, Specs));
        }

        // PR #284 review round 3 (thread at Commands.cs:653): bullets made numbered above a numbered list save the next
        // list's restart line, which reopens as an editable block, saves byte-exact, and keeps the lists apart.
        // Fails if the restart line locks its block or is lost on a save.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_restarted_list_saves_its_line_and_reopens_editable()
        {
            var saved = Entered("- A\n\n- B\n\n1. C\n\n1. D\n", 1, Commands.Commands.ListStyle("number"));
            Assert.Equal("1. A\n\n1. B\n\n<!-- list: restart -->\n1. C\n\n1. D\n", saved);
            Assert.Equal("text", Shown(saved, 3));
            Assert.Equal(saved, Saved(saved, null, null));
            Assert.Equal(saved.Replace("C", "C2"), Saved(saved, "C", "C2"));
        }

        // PR #284 review round 5 (thread at Markdown.cs:719): a restart line right above "- - -" (a horizontal line, not a
        // list item) is a paragraph of its text, and the list after the line does not restart. Fails if the reader takes
        // the line for its list item (the open throws, or A restarts), or the file does not save byte-exact.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_restart_line_above_a_horizontal_line_stays_text_and_saves_byte_exact()
        {
            var text = "<!-- list: restart -->\n- - -\n\n1. A\n";
            var flow = Loaded(text).Doc.Open(Doc.Body);
            var starts = ParaText.Starts(flow, Specs);
            Assert.Equal(3, starts.Count);
            Assert.Equal("<!-- list: restart -->", ParaText.Text(flow, 0, Specs));
            Assert.Equal(Markdown.Rule, flow.Items[ParaText.Head(flow, starts[1], Specs) + 1].Type);
            Assert.Equal("number", flow.Items[ParaText.Head(flow, starts[2], Specs)].Props.Get(SpecTable.List));
            Assert.Null(flow.Items[ParaText.Head(flow, starts[2], Specs)].Props.Get(SpecTable.Restart));
            Assert.Equal(text, Saved(text, null, null));
            Assert.Equal(text.Replace("A", "A2"), Saved(text, "A", "A2"));
        }

        // PR #284 review round 5 (thread at Markdown.cs:1262): typed "<!-- list: legal -->" (or a heading's style comment)
        // with only its space after "<!--" in bold writes no ** there (no emphasis opens at a space), so its < is escaped
        // as when it has no bold. Fails if the item reopens as Legal or the heading as a Title, with the comment's text
        // gone.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("1. A\n", " <!-- list: legal -->", "1. A \\<!-- list: legal -->\n")]
        [InlineData("# A\n", " <!-- style: title -->", "# A \\<!-- style: title -->\n")]
        public void A_typed_comment_with_a_bold_space_stays_text(string file, string typed, string expected)
        {
            var seat = Loaded(file);
            seat.Select(Sel.Caret(Doc.Body, 2));
            seat.Execute(Commands.Commands.Type(typed));
            seat.Select(new Sel(new Pos(Doc.Body, 7, Bias.Before), new Pos(Doc.Body, 8, Bias.Before)));
            seat.Execute(Commands.Commands.Toggle(SpecTable.Bold));
            Assert.Equal(SpecTable.On, seat.Doc.Open(Doc.Body).Items[7].Props.Get(SpecTable.Bold));
            var saved = Layout.Save(file, seat.Doc, Specs);
            Assert.Equal(expected, saved);

            var flow = Loaded(saved).Doc.Open(Doc.Body);
            Assert.Equal("A" + typed, ParaText.Text(flow, 0, Specs));
            Assert.Equal(file[0] == '1' ? "number" : null, flow.Items[0].Props.Get(SpecTable.List));
            Assert.Equal(file[0] == '#' ? "1" : null, flow.Items[0].Props.Get(SpecTable.Heading));
            Assert.Equal("text", Shown(saved, 1));
            Assert.Equal(saved, Saved(saved, null, null));
        }

        // PR #284 review round 3 (thread at Markdown.cs:803): text typed as "<!-- list: legal -->" at the end of a
        // numbered item, after a Shift+Enter or on its one line, is text: the writer escapes its <, so it never reads
        // back as the item's style. Fails if the item reopens as Legal or the comment leaves its text.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData(true, "1. Scope\\\nNotice \\<!-- list: legal -->\n")]
        [InlineData(false, "1. Scope Notice \\<!-- list: legal -->\n")]
        public void A_typed_list_comment_in_a_numbered_item_stays_text(bool broken, string expected)
        {
            var typed = Commands.Commands.Type((broken ? "" : " ") + "Notice <!-- list: legal -->");
            var saved = broken ? Entered("1. Scope\n", 6, Commands.Commands.Type(ParaText.Line), typed) : Entered("1. Scope\n", 6, typed);
            Assert.Equal(expected, saved);

            var back = Loaded(saved);
            var flow = back.Doc.Open(Doc.Body);
            Assert.Equal("Scope" + (broken ? ParaText.Line : " ") + "Notice <!-- list: legal -->", ParaText.Text(flow, 0, Specs));
            Assert.Equal("number", flow.Items[0].Props.Get(SpecTable.List));
            Assert.Equal("text", Shown(saved, 1));
            Assert.Equal(saved, Layout.Save(saved, back.Doc, Specs));
        }

        // PR #284 review round 4 (threads at Markdown.cs:1216, 1365 and 436): a typed comment with a mark inside, a Legal
        // item that holds a typed Legal comment, a typed heading style, and an older writer's plain paragraph that ends in a
        // style comment all reopen editable, as their text, and save byte-exact; an edit keeps the bold. Fails if the
        // writer escapes a comment the reader never takes (the bold one locks), the reader stops at the first comment
        // (the Legal item reopens as 1.), or a typed heading style becomes the heading's.
        [Fact]
        [Trait("Priority", "P1")]
        public void Literal_comments_beside_real_ones_stay_text_editable_and_byte_exact()
        {
            var bold = "See <!-- **list**: legal -->\n";
            Assert.Equal("text", Shown(bold, 1));
            Assert.Equal(bold, Saved(bold, null, null));
            var edited = Saved(bold, "See", "See it");
            Assert.Equal("See it <!-- **list**: legal -->\n", edited);
            var flow = Loaded(edited).Doc.Open(Doc.Body);
            Assert.Equal("See it <!-- list: legal -->", ParaText.Text(flow, 0, Specs));
            Assert.Equal(SpecTable.On, flow.Items[ParaText.Starts(flow, Specs)[0] + 1 + "See it <!-- ".Length].Props.Get(SpecTable.Bold));

            var legal = "1. A \\<!-- list: legal --> <!-- list: legal -->\n";
            flow = Loaded(legal).Doc.Open(Doc.Body);
            Assert.Equal("A <!-- list: legal -->", ParaText.Text(flow, 0, Specs));
            Assert.Equal(SpecTable.Legal, flow.Items[0].Props.Get(SpecTable.List));
            Assert.Equal("text", Shown(legal, 1));
            Assert.Equal(legal, Saved(legal, null, null));

            var heading = Entered("# T\n", 2, Commands.Commands.Type(" <!-- style: title -->"));
            Assert.Equal("# T \\<!-- style: title -->\n", heading);
            flow = Loaded(heading).Doc.Open(Doc.Body);
            Assert.Equal("1", flow.Items[0].Props.Get(SpecTable.Heading));
            Assert.Equal("T <!-- style: title -->", ParaText.Text(flow, 0, Specs));
            Assert.Equal(heading, Saved(heading, null, null));

            var older = "See <!-- style: title -->\n";
            Assert.Equal("text", Shown(older, 1));
            Assert.Equal(older, Saved(older, null, null));
        }

        // PR #284 review (thread at Commands.cs:573): a list item's style comment ends the item's last line, so after a
        // Shift+Enter it follows the line the break starts. Fails if the reader looks for it on the item's first line
        // only: a Legal item with a line break would reopen as "1." with the comment in its text (and a locked block).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_styled_list_item_with_a_line_break_reopens_with_its_style_level_and_text()
        {
            var file = "1. Scope <!-- list: legal -->\n\n  1. Terms <!-- list: legal -->\n";
            var saved = Entered(file, 12, Commands.Commands.Type(ParaText.Line), Commands.Commands.Type("Notice"));
            Assert.Equal("1. Scope <!-- list: legal -->\n\n  1. Terms\\\nNotice <!-- list: legal -->\n", saved);

            var back = Loaded(saved);
            var flow = back.Doc.Open(Doc.Body);
            var starts = ParaText.Starts(flow, Specs);
            Assert.Equal("Terms" + ParaText.Line + "Notice", ParaText.Text(flow, starts[1], Specs));
            Assert.Equal(SpecTable.Legal, flow.Items[ParaText.Head(flow, starts[1], Specs)].Props.Get(SpecTable.List));
            Assert.Equal("2", flow.Items[ParaText.Head(flow, starts[1], Specs)].Props.Get(SpecTable.Level));
            Assert.Equal("text", Shown(saved, 2));
            Assert.Equal(saved, Layout.Save(saved, back.Doc, Specs));
            Assert.Equal(saved.Replace("Notice", "Notice two"), Saved(saved, "Notice", "Notice two"));
        }

        // PR #284 review (thread at TableGrid.cs:447): a pipe table under a style comment the writer spells otherwise (a
        // shorthand, the options in another order, the default look spelled out) stays editable, and a save with no edit
        // keeps its bytes; an edit writes the writer's own line. Fails if such a comment locks the table, as it did when
        // the block had to match the writer's line exactly.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("<!-- table style: grid -->", "<!-- table style: grid header-row banded-rows -->\n")]
        [InlineData("<!-- table style: grid banded-rows header-row -->", "<!-- table style: grid header-row banded-rows -->\n")]
        [InlineData("<!-- table style: header header-row banded-rows -->", "")]
        [InlineData("<!-- table cols: 2* auto; style: plain -->", "<!-- table cols: 2* auto; style: plain header-row banded-rows -->\n")]
        [InlineData("<!-- table cols: 2* auto; style: plain none -->", "<!-- table cols: 2* auto; style: plain none -->\n")]
        public void A_pipe_table_under_a_style_comment_the_reader_knows_stays_editable(string comment, string written)
        {
            var text = "Intro\n\n" + comment + "\n| A | B |\n| --- | --- |\n| 1 | 2 |\n";
            Assert.Equal("text", Shown(text, 2));
            Assert.Equal(text, Saved(text, null, null));
            Assert.Equal("Intro\n\n" + written + "| A | B |\n| --- | --- |\n| 1 | 22 |\n", Saved(text, "| 1 | 2 |", "| 1 | 22 |"));
        }

        // The same comment over a body the writer would change (an aligned delimiter), or naming a word the style reader
        // does not know, still locks the table, so a save never drops what it cannot read.
        [Theory]
        [Trait("Priority", "P1")]
        [InlineData("<!-- table style: grid -->\n| A | B |\n| :-- | --- |\n| 1 | 2 |\n")]
        [InlineData("<!-- table style: fancy -->\n| A | B |\n| --- | --- |\n| 1 | 2 |\n")]
        [InlineData("<!-- table style: grid header-row zebra -->\n| A | B |\n| --- | --- |\n| 1 | 2 |\n")]
        [InlineData("<!-- table style: grid grid -->\n| A | B |\n| --- | --- |\n| 1 | 2 |\n")]
        [InlineData("<!-- table style: grid; style: grid zebra -->\n| A | B |\n| --- | --- |\n| 1 | 2 |\n")]
        [InlineData("<!-- table style: grid zebra; style: grid -->\n| A | B |\n| --- | --- |\n| 1 | 2 |\n")]
        [InlineData("<!-- table style: grid; style: grid -->\n| A | B |\n| --- | --- |\n| 1 | 2 |\n")]
        public void A_pipe_table_under_a_style_comment_with_what_the_reader_cannot_keep_stays_locked(string table)
        {
            var text = "Intro\n\n" + table;
            Assert.StartsWith("raw:", Shown(text, 2));
            Assert.Equal(text, Saved(text, null, null));
        }

        // Line breaks in a file (PR #229): two spaces that end a line, a \ and an inline <br> (or
        // <br/>) read as Shift+Enter's break and keep the block editable, code spans too. An edited
        // block writes a break as a \ that ends the line; in a heading, and at a block's end, as
        // <br>. Fails if any of them locks its block, reads as a space or as the text <br>, or a
        // heading's break does not survive a save.
        [Fact]
        [Trait("Priority", "P0")]
        public void Line_breaks_in_a_file_read_as_breaks_and_stay_editable()
        {
            Assert.Equal("text", Shown("one  \ntwo\n", 1));
            Assert.Equal("text", Shown("one<br>two<br/>three<br>\n", 1));
            Assert.Equal("text", Shown("# Title<br>sub\n", 1));
            Assert.Equal("text", Shown("Use `x<br>y` and <br>\n", 1));
            Assert.Equal("one\\\ntwo ZZ\n", Saved("one  \ntwo\n", "two", "two ZZ"));
            Assert.Equal("# Title<br>sub ZZ\n", Saved("# Title<br>sub\n", "sub", "sub ZZ"));
            Assert.Equal("alpha\\\nbravo ZZ<br>\n", Saved("alpha<br>\nbravo<br>\n", "bravo", "bravo ZZ"));

            var seat = Loaded("# Title<br>sub\n\nUse `x`  \nnext\n");
            Assert.Equal("Title" + ParaText.Line + "sub", ParaText.Text(seat.Doc.Open(Doc.Body), 0, Specs).Substring(0, 9));
            Assert.Contains("x" + ParaText.Line + "next", ParaText.Text(seat.Doc.Open(Doc.Body), ParaText.Starts(seat.Doc.Open(Doc.Body), Specs)[1], Specs));
        }

        // PR #229 review (Markdown.cs, two trailing breaks and a break before spaces): a break
        // followed only by spaces wrote a \ that ended the block once the file's trailing spaces
        // went, so it read back as a literal backslash in a locked block; a break followed by
        // spaces and text wrote that line's indent, which the reader drops, so the block locked on
        // load. Breaks followed by spaces only write as <br>, and a line that follows a \ break
        // loses its indent in the keep check, as the reader joins it. Each block saves, loads
        // editable (the spaces gone, as trailing spaces are), and saves again byte for byte.
        // Fails if any row loads raw, gains a backslash, or a second save moves a byte.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData("a\u2028  ", "a\u2028")]
        [InlineData("a\u2028 \u2028", "a\u2028\u2028")]
        [InlineData("a\u2028\u2028", "a\u2028\u2028")]
        [InlineData("a\u2028  b", "a\u2028b")]
        [InlineData("a \u2028 b", "a \u2028b")]
        public void A_line_break_before_spaces_saves_a_block_that_loads_editable(string typed, string loaded)
        {
            var file = "alpha\n\nnext\n";
            var seat = Loaded(file);
            seat.ReadBack(Doc.Body, 0, typed, typed.Length);
            var saved = Layout.Save(file, seat.Doc, Specs);

            Assert.Equal("text", Shown(saved, 1));
            var again = Loaded(saved);
            Assert.Equal(loaded, ParaText.Text(again.Doc.Open(Doc.Body), 0, Specs));
            Assert.Equal(saved, Layout.Save(saved, again.Doc, Specs));
        }

        // PR #229 review round 4 (Markdown.cs:671): in a file, "a", Shift+Enter, then " b" typed live
        // (text after the space, not trailing spaces) wrote "a\" and " b", and the file reader trims
        // the line after a \ (as CommonMark drops those spaces), so the view no longer read back
        // and a later Edit was refused. The writer leaves the spaces out, as after a <br>: they stay
        // in the model, mapped to nothing. Fails if an Edit elsewhere or one of that line is
        // refused, or the save does not load back as the text it shows.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_space_typed_after_a_line_break_before_text_keeps_later_Edits_in_a_file()
        {
            var file = "alpha\n\nnext\n";
            var seat = Loaded(file);
            seat.ReadBack(Doc.Body, 0, "a" + ParaText.Line + " b", 4);
            Assert.Equal("a\\\nb\n\nnext", seat.Read(Markdown.File).Text);

            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("next", "nest") }).Error);
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("a\\\nb", "a\\\nbc") }).Error);
            var saved = Layout.Save(file, seat.Doc, Specs);
            Assert.Equal("a\\\nbc\n\nnest\n", saved);
            Assert.Equal("a" + ParaText.Line + "bc", ParaText.Text(Loaded(saved).Doc.Open(Doc.Body), 0, Specs));
        }

        // PR #229 review (Markdown.cs:740): an equation between two typed backticks was written
        // inside a code span ("a`$x$`b"), which reads back as code text, and the saved file kept
        // that text. The first backtick is escaped, so the equation saves as math and the backticks
        // as text. Fails if the save writes a code span around the object, or the reload loses it.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_equation_between_two_backticks_saves_as_math_and_reads_back()
        {
            var file = "alpha\n\nnext\n";
            var seat = Loaded(file);
            seat.ReadBack(Doc.Body, 0, "a``b", 4);
            seat.Select(Sel.Caret(Doc.Body, 3));
            seat.Execute(Editor.Core.Commands.Commands.Object(Markdown.Equation, "x"));
            var saved = Layout.Save(file, seat.Doc, Specs);

            Assert.Equal("a\\`$x$`b\n\nnext\n", saved);
            var again = Loaded(saved);
            var flow = again.Doc.Open(Doc.Body);
            Assert.Equal("a`" + ParaText.Island + "`b", ParaText.Text(flow, 0, Specs));
            Assert.Equal("x", ParaText.Source(again.Doc, Doc.Body, flow.Items.Find(item => item.Kind == ItemKind.Object), Specs));
        }

        // PR #229 review: a block whose writer's text only spells the same read otherwise
        // stays editable: a _ the writer escapes (one before a space or at the end), a code span
        // whose fence is longer than it needs or unpadded, and a line break inside a code span
        // (the writer closes the span before it and opens it again after). A save with no edit
        // keeps the bytes; an edit writes the writer's spelling. Fails if any of them locks, or a
        // save moves a byte of a block nobody edited.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_block_the_writer_only_spells_otherwise_stays_editable()
        {
            foreach (var file in new[] { "a x_ b\n", "end_\n", "Use ``x`` here\n", "Use ``a`b`` here\n", "Use `` x `` here\n", "Use `a  \nb` here\n", "Use `a\\\nb` here\n" })
            {
                Assert.Equal("text", Shown(file, 1));
                Assert.Equal(file, Saved(file, null, null));
            }

            Assert.Equal("a x\\_ b ZZ\n", Saved("a x_ b\n", " b", " b ZZ"));
            Assert.Equal("Use `x` here ZZ\n", Saved("Use ``x`` here\n", "here", "here ZZ"));
            Assert.Equal("Use `` a`b `` here ZZ\n", Saved("Use ``a`b`` here\n", "here", "here ZZ"));
            Assert.Equal("Use `a`\\\n`b` here ZZ\n", Saved("Use `a  \nb` here\n", "here", "here ZZ"));
            Assert.Equal("raw:A *lone star", Shown("A *lone star\n", 1));
        }

        // PR #229 review question: Type and Paste refuse a locked block; a look over a range that
        // holds one now goes around it (one Set per side), so the block stays atomic while the text
        // beside it takes the look. Fails if bold, a colour or a sup that takes sub off lands on
        // the locked block, or if the text around it is not changed, or the block's bytes move.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_look_over_a_locked_block_goes_around_it()
        {
            var text = "Para\n\n```\ncode\n```\n\nTail\n";
            var seat = Loaded(text);
            var body = seat.Doc.Open(Doc.Body);
            seat.Select(new Sel(new Pos(Doc.Body, 0, Bias.Before), new Pos(Doc.Body, body.Items.Count, Bias.Before)));
            seat.Execute(Commands.Commands.Toggle(SpecTable.Bold));
            seat.Execute(Commands.Commands.Mark(SpecTable.Color, "red"));
            seat.Execute(Commands.Commands.Toggle(SpecTable.Sub));
            seat.Execute(Commands.Commands.Toggle(SpecTable.Super));
            var locked = 0;
            foreach (var item in body.Items)
            {
                if (item.Type != Markdown.Raw) continue;
                locked++;
                Assert.Equal(1, item.Props.Count);
            }

            Assert.Equal(1, locked);
            Assert.Equal(SpecTable.On, body.Items[1].Props.Get(SpecTable.Bold));
            Assert.Equal(SpecTable.On, body.Items[body.Items.Count - 1].Props.Get(SpecTable.Super));
            Assert.Equal("<sup>**Para**</sup>\n\n```\ncode\n```\n\n<sup>**Tail**</sup>\n", Layout.Save(text, seat.Doc, Specs));
        }

        // A block stays editable only when the writer
        // writes it back as its own text, soft wraps joined. Fails if a fence, front matter, a block
        // whose read drops a look (a javascript: link), a * that opens nothing (the writer
        // escapes it), a * bullet (an edit writes it as -, which splits the
        // list) or an ordered item that starts a list at 2 reads as items, or if a wrapped
        // paragraph, a - item, an ordered item that continues a numbered list, *italic* or a lone ~
        // reads as raw.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_block_the_writer_would_change_reads_as_one_locked_raw_block_with_its_text()
        {
            Assert.Equal("text", Shown("See [ADR-0001](ADR-0001-architecture-overview.md) and [x](../a/b.md).\n", 1));
            Assert.Equal("raw:See [x](javascript:y).", Shown("See [x](javascript:y).\n", 1));
            Assert.Equal("raw:See [x](//evil.example/y).", Shown("See [x](//evil.example/y).\n", 1));

            // PR #249 review: a link holding DEL read as a link, which no snapshot loads (DocJson.Read), so the file
            // stayed on "Opening...". It is no link now (SpecTable.FirstControl in the reader), kept as locked text.
            Assert.Equal("raw:See [x](https://e.com/a\u007Fb).", Shown("See [x](https://e.com/a\u007Fb).\n", 1));

            Assert.Equal("raw:A *lone star", Shown("A *lone star\n", 1));
            Assert.Equal("text", Shown("A *italic* word\n", 1));
            Assert.Equal("text", Shown("See ~/x and a~b\n", 1));
            Assert.Equal("text", Shown("<u>~~both~~</u> and ~~*x*~~ and <mark>**y**</mark>\n", 1));
            Assert.Equal("raw:* star", Shown("* star\n\n2. two\n", 1));
            Assert.Equal("raw:2. two", Shown("* star\n\n2. two\n", 2));
            Assert.Equal("text", Shown("1. one\n2. two\n", 2));
            Assert.Equal("raw:```js\nvar x;\n\ny();\n```", Shown("Intro\n\n```js\nvar x;\n\ny();\n```\n\nEnd\n", 2));
            Assert.Equal("raw:---\ntitle: T\n---", Shown("---\ntitle: T\n---\n\n# Head\n", 1));
            Assert.Equal("text", Shown("Hello\nwrapped\nworld\n", 1));
            Assert.Equal("text", Shown("# Head\n\n- a\n- b\n", 3));
        }

        // The writer's own SMILES fence reads back as a SMILES object, not a locked raw block, and a
        // save keeps it byte for byte. Fails if the layout check joins the fence's lines (the
        // structure then reloads as code that cannot be edited).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_smiles_fence_the_writer_wrote_reads_back_as_a_smiles_object()
        {
            var text = "Intro\n\n```smiles\nCC(=O)Oc1ccccc1C(=O)O\n```\n";
            Assert.Equal("text", Shown(text, 2));
            var read = Markdown.ReadFile(text);
            Assert.Contains(read.Items, item => item.Type == Markdown.Smiles && item.Text == "CC(=O)Oc1ccccc1C(=O)O");
            Assert.Equal(text, Saved(text, null, null));
            Assert.Equal("raw:```smiles\nCCO\nCCN\n```", Shown("Intro\n\n```smiles\nCCO\nCCN\n```\n", 2));
        }

        // A file's pictures live in the resources block at its end (Amendment 2, critic round 3). A save writes a new
        // picture as a label and one definition; an edit elsewhere keeps every other byte, the block too; a block
        // another tool wrote with its own label keeps its definition (R3-2); lines appended after the block leave the
        // pictures readable, and a save keeps the block where it is (R3-3, review F-001); a picture written inline before the
        // block existed stays editable; a hand-written reference with no block saves as it is. Fails if any of these
        // moves a byte other than the edit's, drops a definition the text still names, or locks one of those blocks.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_files_pictures_save_in_its_resources_block_and_every_other_byte_stays()
        {
            const string Red = "data:image/png;base64,UkVE";
            const string Blue = "data:image/png;base64,QkxVRQ==";
            var file = Saved("Intro\n\nOutro\n", "Outro", "![p](" + Red + ")\n\nOutro");
            var label = file.Substring(file.IndexOf("![p]", System.StringComparison.Ordinal) + 4, file.IndexOf("\n\nOutro", System.StringComparison.Ordinal) - file.IndexOf("![p]", System.StringComparison.Ordinal) - 4);
            Assert.Equal("Intro\n\n![p]" + label + "\n\nOutro\n\n<!-- resources -->\n" + label + ": " + Red + "\n", file);
            Assert.Equal("text", Shown(file, 2));
            Assert.Equal(file.Replace("Intro", "Intro!"), Saved(file, "Intro", "Intro!"));

            var two = Saved(file, "Intro", "Intro\n\n![q](" + Blue + ")");
            var blue = two.Substring(two.IndexOf("![q]", System.StringComparison.Ordinal) + 4, two.IndexOf("\n\n![p]", System.StringComparison.Ordinal) - two.IndexOf("![q]", System.StringComparison.Ordinal) - 4);
            Assert.Equal(file, two.Replace("![q]" + blue + "\n\n", "").Replace(blue + ": " + Blue + "\n", ""));

            var mine = "Intro\n\n![p][img-mine]\n\nOutro\n\n<!-- resources -->\n[img-mine]: " + Red + "\n";
            Assert.StartsWith("raw:", Shown(mine, 2));
            Assert.Equal(mine.Replace("Outro", "Outro!"), Saved(mine, "Outro", "Outro!"));

            Assert.Equal("text", Shown(file + "Appended\n", 2));
            Assert.Equal((file + "Appended\n").Replace("Intro", "Intro!"), Saved(file + "Appended\n", "Intro", "Intro!"));

            var inline = "Intro\n\n![p](" + Red + ")\n\nOutro\n";
            Assert.Equal("text", Shown(inline, 2));
            Assert.Equal(inline.Replace("Outro", "Outro!"), Saved(inline, "Outro", "Outro!"));

            var logo = "Top\n\nSee ![logo][logo]\n\n[logo]: images/x.png\n";
            Assert.Equal(logo.Replace("Top", "Top!"), Saved(logo, "Top", "Top!"));
        }

        // Review F-001, F-002, F-012: a save rebuilt the resources block (sorted, at the end, orphans dropped) even for a
        // file nobody edited, and took a marker line inside a code fence for the block. An unedited file saves byte for
        // byte (definitions out of order, one no picture names, lines after the block); an edit elsewhere keeps the
        // block's lines as they are; a marker in a fence is the fence's text, and the block after it still gives the
        // pictures; deleting a picture drops its definition. Fails if Layout rebuilds an unchanged block, if Unresourced
        // reads a fenced marker, or if Resourced keeps a definition the text no longer names.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_unedited_resources_block_saves_as_it_is_and_a_marker_in_a_fence_is_code()
        {
            const string Red = "data:image/png;base64,UkVE";
            const string Blue = "data:image/png;base64,QkxVRQ==";
            var made = Saved("Intro\n\nOutro\n", "Outro", "![p](" + Red + ")\n\n![q](" + Blue + ")\n\nOutro");
            var block = made.Substring(made.IndexOf("<!-- resources -->", System.StringComparison.Ordinal));
            var lines = block.TrimEnd('\n').Split('\n');
            Assert.Equal(3, lines.Length);
            var pictures = made.Substring(0, made.IndexOf("<!-- resources -->", System.StringComparison.Ordinal));
            var swapped = pictures + lines[0] + "\n" + lines[2] + "\n" + lines[1] + "\n";
            var orphan = pictures + block + "[img-1-2]: " + Red + "\n";
            var after = pictures + block + "Appended\n";
            var fenced = pictures + block + "\n```\n<!-- resources -->\n[img-3-4]: " + Blue + "\n```\n";
            foreach (var file in new[] { swapped, orphan, after, fenced })
            {
                Assert.Equal("text", Shown(file, 2));
                Assert.Equal(file, Saved(file, null, null));
                Assert.Equal(file.Replace("Intro", "Intro!"), Saved(file, "Intro", "Intro!"));
            }

            // Review round 2 (r2-correctness:1): a fence-like line in YAML front matter opens no fence.
            var front = "---\nnote: |\n  ```\n---\n\n" + made;
            Assert.Equal("text", Shown(front, 3));
            Assert.Equal(front.Replace("Intro", "Intro!"), Saved(front, "Intro", "Intro!"));

            var code = "Intro\n\n```\n<!-- resources -->\n[img-3-4]: " + Blue + "\n```\n";
            Assert.Equal("raw:```\n<!-- resources -->\n[img-3-4]: " + Blue + "\n```", Shown(code, 2));
            Assert.Equal(code, Saved(code, null, null));

            var q = made.Substring(made.IndexOf("![q]", System.StringComparison.Ordinal), made.IndexOf("\n\nOutro", System.StringComparison.Ordinal) - made.IndexOf("![q]", System.StringComparison.Ordinal));
            var gone = Saved(swapped, "\n\n" + q, "");
            Assert.DoesNotContain(Blue, gone);
            var qLine = lines[1].StartsWith(q.Substring(4), System.StringComparison.Ordinal) ? lines[1] : lines[2];
            Assert.StartsWith(q.Substring(4) + ": " + Blue, qLine);
            Assert.Equal(made.Replace("\n\n" + q, "").Replace(qLine + "\n", ""), gone);
        }

        // Review round 2 (r2-correctness:0, r2-tests:1): a resources block mid-file, lines after it, with and without a
        // final line feed. Deleting every line after it, editing one, adding a picture and deleting one each change only
        // those lines (and the definitions), and the block stays where it is. Fails if a kept block is joined as if it
        // ended the file (null without a final line feed, a moved blank line with one), or if a changed block moves to
        // the end.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_resources_block_mid_file_stays_put_through_edits_around_it()
        {
            const string Red = "data:image/png;base64,UkVE";
            const string Blue = "data:image/png;base64,QkxVRQ==";
            const string Green = "data:image/png;base64,R1JFRU4=";
            var made = Saved("Intro\n\nOutro\n", "Outro", "![p](" + Red + ")\n\n![q](" + Blue + ")\n\nOutro");
            var at = made.IndexOf("<!-- resources -->", System.StringComparison.Ordinal);
            var pictures = made.Substring(0, at);
            var block = made.Substring(at);
            var q = made.Substring(made.IndexOf("![q]", System.StringComparison.Ordinal), made.IndexOf("\n\nOutro", System.StringComparison.Ordinal) - made.IndexOf("![q]", System.StringComparison.Ordinal));
            var qLine = block.Substring(block.IndexOf(q.Substring(4) + ": ", System.StringComparison.Ordinal));
            qLine = qLine.Substring(0, qLine.IndexOf('\n') + 1);
            foreach (var end in new[] { "\n", "" })
            {
                var file = pictures + block + "Appended" + end;
                Assert.Equal("text", Shown(file, 2));
                Assert.Equal(pictures + block.Substring(0, block.Length - 1) + end, Saved(file, "Outro\n\nAppended", "Outro"));
                Assert.Equal(file.Replace("Appended", "Appended!"), Saved(file, "Appended", "Appended!"));
                Assert.Equal(file.Replace("\n\n" + q, "").Replace(qLine, ""), Saved(file, "\n\n" + q, ""));

                var added = Saved(file, "Intro", "Intro\n\n![r](" + Green + ")");
                var r = added.Substring(added.IndexOf("![r]", System.StringComparison.Ordinal) + 4, added.IndexOf("\n\n![p]", System.StringComparison.Ordinal) - added.IndexOf("![r]", System.StringComparison.Ordinal) - 4);
                Assert.Equal(file, added.Replace("![r]" + r + "\n\n", "").Replace(r + ": " + Green + "\n", ""));
            }
        }

        // Review F-001(d): a picture over 32,768 units (another tool's, or a demo page's) cannot load, so its block stays
        // locked as text; one beside it that fits loads editable. An unedited save keeps every byte, and an edit
        // elsewhere keeps the block and both definitions. Fails if the save rebuilds or drops the big one's definition.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_locked_picture_over_the_cap_beside_a_small_one_keeps_its_bytes()
        {
            const string Red = "data:image/png;base64,UkVE";
            var big = "data:image/png;base64," + new string('A', 40000);
            Assert.False(SpecTable.SafeImage(big));
            var file = "Intro\n\n![b][" + Label(big) + "]\n\n![s][" + Label(Red) + "]\n\nOutro\n\n<!-- resources -->\n[" + Label(big) + "]: " + big + "\n[" + Label(Red) + "]: " + Red + "\n";
            Assert.StartsWith("raw:![b]", Shown(file, 2));
            Assert.Equal("text", Shown(file, 3));
            Assert.Equal(file, Saved(file, null, null));
            Assert.Equal(file.Replace("Outro", "Outro!"), Saved(file, "Outro", "Outro!"));
        }

        // Markdown's label of a picture (Markdown.Label): "img-" and two hashes of its data.
        private static string Label(string src)
        {
            double a = 0;
            double b = 0;
            for (var i = 0; i < src.Length; i++)
            {
                a = ((a * 31) + src[i]) % 1000000007;
                b = ((b * 37) + src[i]) % 1000000007;
            }

            return "img-" + a.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + b.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // Review F-003: the reader took no level comment above a line that starts with "|", so a level-2 paragraph that
        // starts with one wrote a level its read did not give back: it lost its level on a reload, and an Edit beside
        // it was refused. Only a pipe table's first line refuses the comment now. Fails if the reader checks the "|".
        [Fact]
        [Trait("Priority", "P1")]
        public void A_leveled_paragraph_that_starts_with_a_pipe_keeps_its_level_and_an_edit_beside_it_applies()
        {
            var text = "<!-- level: 2 -->\n|x| y\n\nplain\n";
            var seat = Loaded(text);
            var first = seat.Doc.Open(Doc.Body).Items[0];
            Assert.Equal("2", first.Props.Get(SpecTable.Level));
            Assert.Equal(text, Markdown.Write(seat.Doc.Open(Doc.Body), Specs, seat.Doc).Text + "\n");
            Assert.Equal("text", Shown(text, 1));
            Assert.Null(seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("plain", "plain!") }).Error);
            Assert.Equal(text.Replace("plain", "plain!"), Saved(text, "plain", "plain!"));

            var table = "<!-- level: 2 -->\n| a |\n| --- |\n";
            Assert.Equal("raw:<!-- level: 2 -->", Shown(table, 1));
        }

        // The level of a paragraph, a heading or a quote that is no list item is a comment line above it (D-R2-1,
        // Amendment 2b): it writes with no loss, loads editable with the same shapes, and an edit elsewhere keeps its
        // bytes. A level comment above a list item stays text (R3-4). Fails if the level is lost on a reload (the
        // tester's D-R2-1), if such a block loads locked, or if the comment takes a list item's level.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_paragraphs_level_saves_as_a_comment_line_above_it_and_loads_back()
        {
            var text = "<!-- level: 2 -->\none\\\ntwo\n\n<!-- level: 3 -->\n## Head\n\n<!-- level: 2 -->\n> quote\n\nplain\n";
            var seat = Loaded(text);
            var written = Markdown.Write(seat.Doc.Open(Doc.Body), Specs, seat.Doc);
            Assert.Empty(written.Losses);
            Assert.Equal(text, written.Text + "\n");
            var levels = "";
            foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Kind == ItemKind.Break) levels += (item.Props.Get(SpecTable.Level) ?? "-") + " ";
            Assert.Equal("2 3 2 - ", levels.Substring(levels.Length - 8));
            for (var b = 1; b <= 4; b++) Assert.Equal("text", Shown(text, b));
            Assert.Equal(text.Replace("plain", "plain!"), Saved(text, "plain", "plain!"));

            var listed = "<!-- level: 2 -->\n- item\n";
            var list = Markdown.ReadFile(listed);
            Assert.Null(list.Items[list.Items.Count - 5].Props.Get(SpecTable.Level));
            Assert.Equal("bullet", list.Items[list.Items.Count - 5].Props.Get(SpecTable.List));

            // Review F-013: the comment itself stays, as text of its own, through a save.
            Assert.Equal("raw:<!-- level: 2 -->", Shown(listed, 1));
            Assert.Equal(listed.Replace("item", "item!"), Saved(listed, "item", "item!"));
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void A_CRLF_file_stays_CRLF_an_edited_paragraph_is_one_line_and_list_spacing_stays()
        {
            var crlf = "# T\r\n\r\nOne\r\ntwo  \r\n\r\n- a\r\n- b\r\n";
            Assert.Equal(crlf, Saved(crlf, null, null));
            Assert.Equal("# T\r\n\r\nUno two\r\n\r\n- a\r\n- b\r\n", Saved(crlf, "One", "Uno"));

            Assert.Equal("- a\n- bX\n- c\n", Saved("- a\n- b\n- c\n", "- b", "- bX"));
            Assert.Equal("- a\n\n- bX\n\n- c\n", Saved("- a\n\n- b\n\n- c\n", "- b", "- bX"));
        }

        // Two defects where a no-edit save changed bytes. One: a line of only spaces and
        // tabs was not blank, so it joined a paragraph, or a loose list read tight. Two: a lone CR or
        // a NUL in a raw block was dropped from its stored source, so the block no longer matched.
        // Fails if any of these files saves with no edit as other bytes, or y reads as raw.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_tab_only_line_is_blank_and_a_raw_block_keeps_a_lone_CR_or_a_NUL()
        {
            foreach (var file in new[] { "x\n\t\n", "\t\n", "x\n\n\t\n", "x\n \t \n\ny\n", "- a\n\t\n- b\n", "x\n\n\t\ny\n", "A\rB\n", "a\u0000b\n", "```\na\rb\u0000c\n```\n" })
            {
                Assert.Equal(file, Saved(file, null, null));
            }

            Assert.Equal("text", Shown("x\n\n\t\ny\n", 2));
        }

        // PR #229 review: a block whose first line is only control characters, wrapped onto a second
        // line, trimmed its normal text to nothing and indexed past its end, so the load threw. Fails
        // if the file does not load, if the block is not raw with its own source (the editor drops a
        // control character), or if a save, with no edit or with the neighbour edited, changes it.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_block_whose_first_line_is_control_characters_loads_raw_and_saves_byte_for_byte()
        {
            var file = "\u0001\u0002\nb\n\nNeighbour para.\n";
            Assert.Equal("raw:\u0001\u0002\nb", Shown(file, 1));
            Assert.Equal(file, Saved(file, null, null));
            Assert.Equal(file.Replace("Neighbour", "Next"), Saved(file, "Neighbour", "Next"));
        }

        // PR #229 review round 3 (Layout.cs:112): Save matched old blocks against new ones with a
        // table as large as both counts multiplied, whatever their size, and the demo page hands it
        // any file and any document. Over Layout.MaxChars or Layout.MaxLines, a file on disk is
        // refused (null) and the editor's Markdown comes back as it is, with no layout work (the
        // product's size check refuses that text). Fails if Save lays out either: the wrapped
        // paragraph keeps its file bytes, or an oversized file gets a save text. The editor's side
        // is over in lines here: Markdown 256 KiB long takes the writer itself over a second.
        [Fact]
        [Trait("Priority", "P0")]
        public void Save_lays_out_no_text_over_its_bounds()
        {
            var file = "Para one\nwrapped\n";
            var seat = Loaded(file);
            Assert.Equal(file, Layout.Save(file, seat.Doc, Specs));

            // 2,501 one-letter paragraphs after it, each a line and a blank line: over MaxLines.
            var many = Appended(Loaded(file).Doc, (Layout.MaxLines / 2) + 1, 1);
            var now = Markdown.Write(many.Open(Doc.Body), Specs, many).Text;
            Assert.StartsWith("Para one wrapped", now, System.StringComparison.Ordinal);
            Assert.Equal(now, Layout.Save(file, many, Specs));

            Assert.Null(Layout.Save(file + new string('x', Layout.MaxChars), seat.Doc, Specs));
            var blocks = new System.Text.StringBuilder(file);
            for (var i = 0; i < Layout.MaxLines / 2; i++) blocks.Append("\nb\n");
            Assert.Null(Layout.Save(blocks.ToString(), seat.Doc, Specs));
        }

        // PR #229 review round 3 (found under Layout.cs:112): new blocks after a file's last block
        // took its line ending, one line feed, as their separator, so new paragraphs read as one
        // wrapped paragraph and the read-back check gave them a blank line one block per pass, each pass re-reading
        // the whole text: 400 paragraphs took 3 s, and EditorDocument.Fits runs Save on every
        // browser batch. Fails if the save of 1,000 new paragraphs reads its whole result back more
        // than once (it took a pass per paragraph before; round 4 counts passes, not milliseconds),
        // or if the save text of a small case differs by a byte from what the old one-per-pass loop
        // made (list items and headings joined by one line feed, paragraphs by a blank line, CR LF kept).
        [Fact]
        [Trait("Priority", "P0")]
        public void New_paragraphs_at_a_files_end_save_in_one_pass_with_the_same_bytes()
        {
            var file = "Para one\nwrapped\n";
            var many = Appended(Loaded(file).Doc, 1000, 1);
            int passes;
            var saved = Layout.Save(file, many, Specs, out passes);
            Assert.Equal(file + "\n" + string.Join("\n\n", System.Linq.Enumerable.Repeat("x", 1000)) + "\n", saved);
            Assert.Equal(1, passes);

            Assert.Equal("A\n\nB\n\nx\n\ny\n", Added("A\n\nB\n", "x|y"));
            Assert.Equal("- a\n\n- b\n- c\n", Added("- a\n", "- b|- c"));
            Assert.Equal("- a\n\nx\n\ny\n", Added("- a\n", "x|y"));
            Assert.Equal("# T\n\n# U\nx\n- l\n- m\n", Added("# T\n", "# U|x|- l|- m"));
            Assert.Equal("Para\r\n\r\nx\r\n\r\ny\r\n", Added("Para\r\n", "x|y"));
        }

        // The save of the file after an Edit adds blocks (| between them) after its last block.
        private static string Added(string file, string blocks)
        {
            var seat = Loaded(file);
            var last = file.TrimEnd('\r', '\n');
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace(last, last + "\n\n" + blocks.Replace("|", "\n\n")) }).Error);
            return Layout.Save(file, seat.Doc, Specs);
        }

        // The doc with that many paragraphs of that many x at the end of its body.
        private static Doc Appended(Doc doc, int paragraphs, int length)
        {
            var items = new List<Item>();
            for (var p = 0; p < paragraphs; p++)
            {
                items.Add(Item.OfBreak(Props.Empty));
                items.AddRange(Item.Chars(new string('x', length), Props.Empty));
            }

            new Ops.InsertOp(Doc.Body, doc.Open(Doc.Body).Items.Count, items.ToArray()).Apply(doc, Specs, null);
            return doc;
        }

        // PR #229 review round 3 (Markdown.cs:633): a line of three backticks whose info string holds
        // a backtick opened a fence, which ran to the end of the file and locked every block after
        // it as raw text. CommonMark: such a line opens no fence. A tilde fence may hold a backtick
        // in its info string. Fails if the paragraph after the line is not its own editable block,
        // if a save is not the file byte for byte, or if the tilde fence stops being one block.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_backtick_fence_whose_info_string_holds_a_backtick_opens_no_fence()
        {
            var file = "```js`x\n\nbravo para.\n\nNeighbour para.\n";
            Assert.Equal("raw:```js`x", Shown(file, 1));
            Assert.Equal("text", Shown(file, 2));
            Assert.Equal("text", Shown(file, 3));
            Assert.Equal(file, Saved(file, null, null));
            Assert.Equal(file.Replace("bravo", "bravo ZZ"), Saved(file, "bravo para.", "bravo ZZ para."));

            var tilde = "~~~js`x\ncode\n~~~\n\nNeighbour para.\n";
            Assert.Equal("raw:~~~js`x\ncode\n~~~", Shown(tilde, 1));
            Assert.Equal(tilde, Saved(tilde, null, null));
        }

        // The tester's construct sweep (67 cases): one construct and a
        // neighbour paragraph per file. Fails if (a) a save with no edit is not the file byte for
        // byte, (c) an edit of the neighbour changes anything else, or (b) an edit inside the
        // construct neither leaves it locked (the agent's edit lands verbatim) nor comes out as the
        // file with the edit, or as the case's own text where only layout moves (a joined wrap, the
        // writer's - or 1.).
        [Theory]
        [MemberData(nameof(Sweep))]
        [Trait("Priority", "P0")]
        public void A_construct_saves_byte_for_byte_and_an_edit_inside_locks_or_is_exact(string name, string text, string find, string edited)
        {
            Assert.True(name.Length > 0);
            Assert.Equal(text, Saved(text, null, null));
            Assert.Equal(text.Replace("Neighbour para.", "Neighbour ZZ para."), Saved(text, "Neighbour para.", "Neighbour ZZ para."));
            var at = text.IndexOf(find, System.StringComparison.Ordinal);
            var read = Markdown.ReadFile(text);
            var plain = text.Substring(0, at) + find + " ZZ" + text.Substring(at + find.Length);
            Assert.True(edited == null || !IsRaw(read, read.BlockOf(at)), "a case with its own edited text reads as text");
            Assert.Equal(IsRaw(read, read.BlockOf(at)) || edited == null ? plain : edited, Saved(text, find, find + " ZZ"));
        }

        public static IEnumerable<object[]> Sweep()
        {
            return SweepCases;
        }

        private static readonly object[][] SweepCases =
        {
            new object[] { "indented code", "Intro alpha.\n\n    code bravo\n    more\n\nNeighbour para.\n", "bravo", null },
            new object[] { "indented code (tab)", "Intro alpha.\n\n\tcode bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "HTML block div", "<div class=\"x\">\nbravo inside\n</div>\n\nNeighbour para.\n", "bravo", null },
            new object[] { "HTML comment block", "<!-- bravo comment -->\n\nNeighbour para.\n", "bravo", null },
            new object[] { "inline HTML", "Text with <span class=\"k\">bravo</span> inline charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "inline HTML br", "Line one<br>line two charlie.\n\nNeighbour para.\n", "charlie", "Line one\\\nline two charlie ZZ.\n\nNeighbour para.\n" },
            new object[] { "ref link full", "See [bravo][r1] and charlie.\n\n[r1]: https://example.com \"T\"\n\nNeighbour para.\n", "charlie", null },
            new object[] { "ref link shortcut", "See [bravo] and charlie.\n\n[bravo]: https://e.com\n\nNeighbour para.\n", "charlie", null },
            new object[] { "ref definition itself", "See [bravo] here.\n\n[bravo]: https://e.com/delta\n\nNeighbour para.\n", "delta", null },
            new object[] { "autolink url", "Visit <https://example.com> and charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "autolink email", "Mail <a@b.co> and charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "bare url", "Visit https://example.com and charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "inline link w/ title", "A [bravo](http://x.y \"t\") charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "entity refs", "Fish &amp; chips &copy; &#35; &#x22; charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "nbsp entity", "Keep&nbsp;together charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "backslash escapes", "Not \\*em\\* and \\[x\\] charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "plus bullets", "+ alpha\n+ bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "star bullets", "* alpha\n* bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "ordered start 3", "3. alpha\n4. bravo\n\nNeighbour para.\n", "bravo", "3. alpha\n1. bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "ordered start 0", "0. alpha\n1. bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "ordered N)", "1) alpha\n2) bravo\n\nNeighbour para.\n", "bravo", "1) alpha\n1) bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "styled list", "1) alpha <!-- list: a) -->\n2) bravo <!-- list: a) -->\n\nNeighbour para.\n", "bravo", "1) alpha <!-- list: a) -->\n1) bravo ZZ <!-- list: a) -->\n\nNeighbour para.\n" },
            new object[] { "lazy para continuation", "alpha line\n   lazy bravo\n\nNeighbour para.\n", "bravo", "alpha line lazy bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "lazy list continuation", "- alpha item\nlazy bravo\n\nNeighbour para.\n", "bravo", "- alpha item lazy bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "lazy quote continuation", "> alpha quote\nlazy bravo\n\nNeighbour para.\n", "bravo", "> alpha quote lazy bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "nested quote", "> outer alpha\n>\n> > inner bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "quote with list", "> - alpha\n> - bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "break ***", "alpha para.\n\n***\n\nNeighbour para.\n", "alpha", null },
            new object[] { "break ___", "alpha para.\n\n___\n\nNeighbour para.\n", "alpha", null },
            new object[] { "break - - -", "alpha para.\n\n- - -\n\nNeighbour para.\n", "alpha", null },
            new object[] { "table no leading pipe", "a | b\n--|--\nbravo | c\n\nNeighbour para.\n", "bravo", null },
            new object[] { "table alignment", "| a | b | c |\n|:--|:-:|--:|\n| bravo | x | y |\n\nNeighbour para.\n", "bravo", null },
            new object[] { "table escaped pipe", "| a | b |\n|---|---|\n| bravo \\| x | y |\n\nNeighbour para.\n", "bravo", null },
            new object[] { "image", "An image ![alt bravo](x.png) and charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "image alone", "![alt bravo](x.png)\n\nNeighbour para.\n", "bravo", null },
            new object[] { "code span backtick inside", "Use `` a`b `` and charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "code span plain", "Use `bravo()` and charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "__strong__ _em_", "Some __bravo__ and _delta_ charlie.\n\nNeighbour para.\n", "charlie", "Some **bravo** and *delta* charlie ZZ.\n\nNeighbour para.\n" },
            new object[] { "*em* **strong**", "Some **bravo** and *delta* charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "intraword underscore", "snake_case_word charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "strikethrough", "Some ~~bravo~~ charlie.\n\nNeighbour para.\n", "charlie", null },
            new object[] { "task list", "- [ ] alpha\n- [x] bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "setext h1 (K3)", "Title bravo\n===========\n\nNeighbour para.\n", "bravo", null },
            new object[] { "closed atx (K4)", "## Head bravo ##\n\nNeighbour para.\n", "bravo", null },
            new object[] { "hard break 2sp (K6)", "one bravo  \ntwo\n\nNeighbour para.\n", "two", "one bravo\\\ntwo ZZ\n\nNeighbour para.\n" },
            new object[] { "hard break bs (K6)", "one bravo\\\ntwo\n\nNeighbour para.\n", "two", null },
            new object[] { "footnote", "Text[^1] charlie.\n\n[^1]: note bravo\n\nNeighbour para.\n", "charlie", null },
            new object[] { "fence in list item", "- item alpha\n\n  ```\n  code\n  ```\n\n- item bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "heading with inline code", "## Use `x` bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "html entity in heading", "## Fish &amp; bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "long wrapped para", "alpha one\ntwo three\nfour bravo\n\nNeighbour para.\n", "bravo", "alpha one two three four bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "K1 tab-blank in list", "- a\n\t\n- b\n\nNeighbour para.\n", "- b", null },
            new object[] { "K2 lone CR", "A\rB bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "K7 list continuation indent", "- item one\n  continues bravo\n\nNeighbour para.\n", "bravo", "- item one continues bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "K8 spaces separator", "alpha bravo\n   \nNeighbour para.\n", "bravo", null },
            new object[] { "star list 3 items edit middle", "* alpha\n* bravo\n* delta\n\nNeighbour para.\n", "bravo", null },
            new object[] { "ordered N. renumbered", "1. alpha\n1. bravo\n1. delta\n\nNeighbour para.\n", "bravo", null },
            new object[] { "emphasis star in para", "Some *delta* word bravo.\n\nNeighbour para.\n", "bravo", null },
            new object[] { "link para relative", "See [ADR](docs/a.md) bravo.\n\nNeighbour para.\n", "bravo", null },
            new object[] { "table in list", "- item alpha\n\n  | a | b |\n  |---|---|\n  | bravo | 2 |\n\nNeighbour para.\n", "bravo", null },
            new object[] { "table in quote", "> | a | b |\n> |---|---|\n> | bravo | 2 |\n\nNeighbour para.\n", "bravo", null },
            new object[] { "ragged table", "| a | b |\n|---|---|\n| bravo |\n| 1 | 2 | 3 |\n\nNeighbour para.\n", "bravo", null },
            new object[] { "deep nest edit", "- a\n  - b\n    - c\n      - bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "nested fence (K24)", "````md\n```inner bravo\n```\n````\n\nx\n\n\n\n   \nNeighbour para.\n", "bravo", null },
            new object[] { "fence closed with text after (K24)", "```\ncode bravo\n``` not a close\n```\n\nNeighbour para.\n", "bravo", null },
            new object[] { "wrap before a code span (cause 1)", "Alpha said\n`Code` bravo.\n\nNeighbour para.\n", "bravo", "Alpha said `Code` bravo ZZ.\n\nNeighbour para.\n" },
            new object[] { "wrap before bold (cause 1)", "Alpha said\n**Done:** bravo.\n\nNeighbour para.\n", "bravo", "Alpha said **Done:** bravo ZZ.\n\nNeighbour para.\n" },
            new object[] { "wrap before a number with no space (cause 1)", "Alpha said\n2.5 bravo.\n\nNeighbour para.\n", "bravo", "Alpha said 2.5 bravo ZZ.\n\nNeighbour para.\n" },
            new object[] { "code spans keep their text (cause 2)", "Use `a[0]*b_c`, `` x`y `` and `\\d` bravo.\n\nNeighbour para.\n", "bravo", "Use `a[0]*b_c`, `` x`y `` and `\\d` bravo ZZ.\n\nNeighbour para.\n" },
            new object[] { "numbered heading (cause 4)", "### 1. What bravo\n\nNeighbour para.\n", "bravo", "### 1. What bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "line that starts a list stays (cause 1)", "Alpha said\n- bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "line that starts a heading stays (cause 1)", "Alpha said\n# bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "two tables edit 2nd", "| a |\n|---|\n| 1 |\n\n| b |\n|---|\n| bravo |\n\nNeighbour para.\n", "bravo", null },
            new object[] { "heading then lazy", "# Head\nbravo para\n\nNeighbour para.\n", "bravo", null },
            new object[] { "list item two paras", "- alpha\n\n  second bravo\n- delta\n\nNeighbour para.\n", "bravo", null },
            new object[] { "ordered wrapped item", "1. alpha\n   wraps bravo\n\nNeighbour para.\n", "bravo", "1. alpha wraps bravo ZZ\n\nNeighbour para.\n" },
            new object[] { "quote wrapped lazy", "> alpha\n> wraps bravo\n\nNeighbour para.\n", "bravo", null },
            new object[] { "one CRLF line in an LF file (K32)", "Intro alpha.\n\nbravo line\r\n\nNeighbour para.\n", "bravo", null },
            new object[] { "one LF line in a CRLF file (K32)", "Intro alpha.\r\n\r\nbravo line\n\r\nNeighbour para.\r\n", "bravo", null },
            new object[] { "mixed endings, wrapped paragraph edited (K32)", "# T\r\n\r\nalpha line\nwraps bravo\r\n\r\n- item\n- two\r\n\nNeighbour para.\n", "bravo", "# T\r\n\r\nalpha line wraps bravo ZZ\r\n\r\n- item\n- two\r\n\nNeighbour para.\n" },
            new object[] { "mixed endings, list item edited (K32)", "# T\r\n\r\nalpha line\nwraps here\r\n\r\n- item\n- two\r\n\nNeighbour para.\n", "two", null },
        };

        // A save never writes a misread file. Fails if a paragraph typed after
        // a fence with no closing line is saved inside the code, or if the fence gets a closing
        // line while nothing follows it. Also fails if a paragraph typed after the file's last
        // block (front matter here) follows it without a blank line (advisory, same scenario), or
        // if the file's ending is written twice, after that block and at the end.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_paragraph_after_an_unclosed_fence_closes_the_fence_first()
        {
            Assert.Equal("# Head\n\nPara\n\n```js\nvar x = 1;\nno close\n```\n\nHello ZZ\n", TypedAtEnd("# Head\n\nPara\n\n```js\nvar x = 1;\nno close\n"));
            Assert.Equal("---\ntitle: x\n---\n\nHello ZZ\n", TypedAtEnd("---\ntitle: x\n---\n"));
            Assert.Equal("Last\n\nHello ZZ\n\n\n", TypedAtEnd("Last\n\n\n"));
            Assert.Equal("   \n\nHello ZZ\n\n  \n\t\n", TypedAtEnd("   \n\n  \n\t\n"));
        }

        // The file saved after Enter and "Hello ZZ" at its end; a save before that must be the file.
        private static string TypedAtEnd(string file)
        {
            var seat = Loaded(file);
            Assert.Equal(file, Layout.Save(file, seat.Doc, Specs));
            var end = seat.Doc.Open(Doc.Body).Items.Count;
            seat.Select(new Sel(new Pos(Doc.Body, end, Bias.Before), new Pos(Doc.Body, end, Bias.Before)));
            seat.Execute(Commands.Commands.Enter);
            seat.Execute(Commands.Commands.Type("Hello ZZ"));
            return Layout.Save(file, seat.Doc, Specs);
        }

        // A block's trailing whitespace is layout. A seat typing
        // "word " leaves a trailing space a file reads as nothing. Fails if the file lane's Edit
        // then throws or refuses instead of applying, or if the edit takes the typed space away.
        // Also fails if text a format truly cannot hold (a locked source, read as plain Markdown)
        // throws instead of refusing (not_kept, with why).
        [Fact]
        [Trait("Priority", "P0")]
        public void An_edit_applies_while_a_paragraph_ends_in_a_typed_space()
        {
            var file = "Hello\n\nNext para.\n";
            var seat = Loaded(file);
            seat.Select(new Sel(new Pos(Doc.Body, 6, Bias.Before), new Pos(Doc.Body, 6, Bias.Before)));
            seat.Execute(Commands.Commands.Type(" word "));
            var edit = seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("Next para.", "Next ZZ para.") });
            Assert.Null(edit.Error);

            var fenced = Loaded("```js\nvar x = 1;\n```\n");
            var refused = TextEdit.Plan(fenced.Doc.Open(Doc.Body), Specs, new Ops.Ids(""), new List<FindReplace> { new FindReplace("x = 1", "x = 7") }, Markdown.Instance, fenced.Doc);
            Assert.Equal(EditResult.NotKept, refused.Error);
            Assert.Contains("does not read back as", refused.Lost[0]);
            Assert.Equal("Hello word \n\nNext ZZ para.\n", Layout.Save(file, seat.Doc, Specs));
        }

        // A locked island is atomic, and typing over one types nothing. Fails if typing
        // over a selection that holds a locked fence changes anything or says nothing, if deleting it leaves an empty paragraph (a <br>), or
        // if Backspace or Delete beside it joins text onto its lines: the first press selects it,
        // the second deletes it whole (as editors treat images). Also fails if the plain markdown lane throws on a doc that holds a locked block.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_locked_block_is_atomic_and_text_never_joins_onto_its_lines()
        {
            var file = "# T\n\nBefore para.\n\n```js\nvar x = 1;\n```\n\nAfter para.\n";
            var gone = "# T\n\nBefore para.\n\nAfter para.\n";
            Assert.Equal(file, Pressed(file, 0, 1, Commands.Commands.Type("Q")));
            Assert.Equal(gone, Pressed(file, 0, 1, Commands.Commands.Backspace));
            Assert.Equal(file, Pressed(file, 2, 2, Commands.Commands.Backspace));
            Assert.Equal(gone, Pressed(file, 2, 2, Commands.Commands.Backspace, Commands.Commands.Backspace));
            Assert.Equal(file, Pressed(file, -1, -1, Commands.Commands.Delete));
            Assert.Equal(gone, Pressed(file, -1, -1, Commands.Commands.Delete, Commands.Commands.Delete));

            // A caret in the block's own paragraph, just before or after it, picks it first too.
            Assert.Equal(file, Pressed(file, 0, 0, Commands.Commands.Delete));
            Assert.Equal(file, Pressed(file, 1, 1, Commands.Commands.Backspace));
            Assert.Equal(gone, Pressed(file, 1, 1, Commands.Commands.Backspace, Commands.Commands.Backspace));
            Assert.Equal("```js\nvar x = 1;\n```\n\nNext\n", Pressed("```js\nvar x = 1;\n```\n\nNext\n", 0, 1, Commands.Commands.Type("Q")));

            // Typing over a selection that holds a locked block types nothing and says why.
            var typed = Loaded(file);
            var o = typed.Doc.Open(Doc.Body).Items.FindIndex(item => item.Props.Get(SpecTable.Locked) != null);
            typed.Select(new Sel(new Pos(Doc.Body, o - 5, Bias.Before), new Pos(Doc.Body, o + 3, Bias.Before)));
            var depth = typed.UndoDepth;
            typed.Execute(Commands.Commands.Type("Q"));
            Assert.Equal("Locked block in the selection", typed.Status);
            Assert.Equal(depth, typed.UndoDepth);
            Assert.Equal(file, Layout.Save(file, typed.Doc, Specs));

            // A paste over it follows typing.
            typed.Paste(null, "PASTED");
            Assert.Equal("Locked block in the selection", typed.Status);
            Assert.Equal(file, Layout.Save(file, typed.Doc, Specs));
            Assert.Equal("Next\n", Pressed("```js\nvar x = 1;\n```\n\nNext\n", 0, 1, Commands.Commands.Backspace));

            var seat = Loaded(file);
            var edit = seat.Edit(Markdown.Format, new List<FindReplace> { new FindReplace("var x = 1;", "var x = 7;") });
            Assert.Null(edit.Error);
            Assert.Equal(file.Replace("var x = 1;", "var x = 7;"), Layout.Save(file, seat.Doc, Specs));
        }

        // Narrowed: an outside write deletes the text just before a tab's caret
        // (" pending") and appends a fence. The tab's next letters, anchored after the hidden text,
        // stay in their paragraph, whether they cross the write in flight or come after it. Fails
        // if the new block is placed ahead of the hidden run, so the letters land in the fence.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData(true)]
        [InlineData(false)]
        public void Text_typed_after_text_an_outside_write_deleted_stays_out_of_the_block_it_appended(bool inFlight)
        {
            var relay = new Editor.Tests.Shared.Relay("", 2);
            var tab = relay.Seats[0];
            tab.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", "# Agent\n\nOne para\n\nThree para\n") });
            tab.Edit(Markdown.File, new List<FindReplace> { new FindReplace("Three para", "Three para pending") });
            relay.Drain();
            tab.Select(Sel.Caret(Doc.Body, tab.Doc.Open(Doc.Body).Items.Count));

            relay.Seats[1].Edit(Markdown.File, new List<FindReplace> { new FindReplace("Three para pending", "Three para\n\n```\nunclosed fence") });
            relay.StepUp(1);
            if (!inFlight) relay.Drain();
            tab.Execute(Commands.Commands.Type(" more"));
            relay.Drain();

            var text = tab.Read(Markdown.File).Text;
            Assert.True(text.StartsWith("# Agent\n\nOne para\n\nThree para more\n\n```\nunclosed fence", System.StringComparison.Ordinal), text);
            Assert.Null(relay.Verdict());
        }

        // The file saved after commands over body items from..to, counted from its locked object.
        // In the file lane an empty paragraph is layout. Fails if Enter at a
        // paragraph's end, once or twice, saves a "<br>" line into the file, if the save is refused,
        // or if a "<br>" line the file already had is not kept byte for byte.
        [Fact]
        [Trait("Priority", "P0")]
        public void An_empty_paragraph_saves_as_nothing_and_a_br_the_file_had_stays()
        {
            var file = "alpha\n\nbravo\n";
            Assert.Equal(file, Entered(file, 6, Commands.Commands.Enter));
            Assert.Equal(file, Entered(file, 6, Commands.Commands.Enter, Commands.Commands.Enter));
            Assert.Equal("alpha\n\nx\n\nbravo\n", Entered(file, 6, Commands.Commands.Enter, Commands.Commands.Type("x")));
            Assert.Equal("bravo\n", Entered(file, 6, Commands.Commands.Backspace, Commands.Commands.Backspace, Commands.Commands.Backspace, Commands.Commands.Backspace, Commands.Commands.Backspace));

            Assert.Equal("\n", Entered("alpha\n", 6, Commands.Commands.Backspace, Commands.Commands.Backspace, Commands.Commands.Backspace, Commands.Commands.Backspace, Commands.Commands.Backspace));

            var br = "alpha\n\n<br>\n\nbravo\n";
            Assert.Equal(br, Layout.Save(br, Loaded(br).Doc, Specs));
            Assert.Equal("alpha\n\n<br>\n\nbravo Z\n", Saved(br, "bravo", "bravo Z"));
        }

        // The reader is more lenient than CommonMark: "**word **para" is
        // no bold to CommonMark, but the reader reads it as bold. Its block must lock rather than
        // show a bold the file does not have, and the writer never makes one. Fails if it reads as text.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_bold_with_a_space_inside_its_markers_locks()
        {
            Assert.StartsWith("raw:**word **para", Shown("**word **para\n\nNext\n", 1));
            Assert.Equal("text", Shown("**word** para\n\nNext\n", 1));
        }

        // Shrink, not refuse. A range that ends at a locked block's
        // paragraph, as a triple-click on the paragraph above leaves it, or starts just past it,
        // loses the break between: the command acts on the text, and the block stays alone, its
        // file bytes kept. A range that holds only that break, or reaches into the block, or a paste
        // at a caret in its own paragraph is still refused (or, Delete on the break, picks it).
        // The agent's Edit never leaves one beside text either. Fails if a save writes
        // "Before ```js", pulls "After para." into the fence, or refuses a triple-click's typing.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_range_that_ends_at_a_locked_block_or_starts_after_it_joins_nothing_onto_its_lines()
        {
            var file = "# T\n\nBefore para.\n\n```js\nvar x = 1;\n```\n\nAfter para.\n";
            Commands.Command delete = Commands.Commands.Delete, type = Commands.Commands.Type("Z"), paste = Commands.Commands.PasteText("Z");
            void Check(int from, int to, Commands.Command command, string find, string replace)
            {
                var seat = Loaded(file);
                var o = seat.Doc.Open(Doc.Body).Items.FindIndex(item => item.Props.Get(SpecTable.Locked) != null);
                seat.Select(new Sel(new Pos(Doc.Body, o + from, Bias.Before), new Pos(Doc.Body, o + to, Bias.Before)));
                seat.Execute(command);
                var label = "[o" + from + ", o" + to + ") " + (command == delete ? "Delete" : command == type ? "Type" : "PasteText");
                Assert.True(LockedAlone(seat.Doc), label + " leaves the block beside text");
                Assert.True((find.Length == 0 ? file : file.Replace(find, replace)) == Layout.Save(file, seat.Doc, Specs), label + " saved:\n" + Layout.Save(file, seat.Doc, Specs));
                if (find.Length == 0) Assert.True(seat.Status == Commands.Commands.LockedSelection || (seat.Selection.From == o && seat.Selection.To == o + 1), label + " neither says why nor picks the block (K10)");
            }

            // The triple-click shape, from the paragraph's start to the block's paragraph.
            Check(-13, 0, type, "Before para.", "Z");
            Check(-13, 0, paste, "Before para.", "Z");
            Check(-13, 0, delete, "Before para.\n\n", "");
            Check(-5, 0, delete, "Before para.", "Before p");
            Check(-5, 0, type, "Before para.", "Before pZ");
            Check(-6, 0, paste, "Before para.", "Before Z");

            // The mirror: from just past the block's paragraph into the next one.
            Check(1, 3, delete, "After para.", "fter para.");
            Check(1, 3, type, "After para.", "Zfter para.");
            Check(1, 3, paste, "After para.", "Zfter para.");

            // Still refused, or picked: the break alone, a range into the block, a paste beside it.
            Check(-1, 0, delete, "", "");
            Check(-1, 0, type, "", "");
            Check(-1, 0, paste, "", "");
            Check(-5, 1, type, "", "");
            Check(0, 0, paste, "", "");
            Check(1, 1, paste, "", "");

            // The agent lane: its text is read back as a file is, so a block it quotes verbatim
            // stands alone in what it reads; an Edit never leaves one beside other text.
            var pairs = new[] { "para.\n\n```js", "```js", "```\n\nAfter", "```After", "para.\n\n```js", "para. ```js", "```\n\nAfter", "```\nAfter", "para.\n\n```js\nvar x = 1;\n```", "```js\nvar x = 1;\n```" };
            for (var p = 0; p < pairs.Length; p += 2)
            {
                var seat = Loaded(file);
                var edit = seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace(pairs[p], pairs[p + 1]) });
                Assert.True(edit.Error != null || (LockedAlone(seat.Doc) && Layout.Save(file, seat.Doc, Specs) != null), "Edit " + pairs[p] + ": " + edit.Error + ", now:\n" + seat.Read(Markdown.File).Text);
            }
        }

        // PR #249 review round 4 (threads at Commands.cs:823 and :829): Backspace at the text after a locked block that is
        // the flow's first block picks the block, as after any other; and on an empty line after a locked block it takes
        // the line away, joining no text. Fails if the first block's break goes (the save would join "After para." onto
        // the fence) or the empty line's Backspace is refused.
        [Fact]
        [Trait("Priority", "P1")]
        public void Backspace_after_a_first_locked_block_picks_it_and_on_an_empty_line_after_one_takes_the_line()
        {
            var first = "```js\nvar x = 1;\n```\n\nAfter para.\n";
            var seat = Loaded(first);
            var o = seat.Doc.Open(Doc.Body).Items.FindIndex(item => item.Props.Get(SpecTable.Locked) != null);
            Assert.Equal(1, o);
            seat.Select(Sel.Caret(Doc.Body, o + 2));
            seat.Execute(Commands.Commands.Backspace);
            Assert.True(seat.Selection.From == o && seat.Selection.To == o + 1, "picks the first block: " + seat.Selection.From + ".." + seat.Selection.To);
            Assert.Equal(first, Layout.Save(first, seat.Doc, Specs));

            var file = "Before para.\n\n```js\nvar x = 1;\n```\n\nAfter para.\n";
            seat = Loaded(file);
            o = seat.Doc.Open(Doc.Body).Items.FindIndex(item => item.Props.Get(SpecTable.Locked) != null);
            seat.Select(new Sel(new Pos(Doc.Body, o + 2, Bias.Before), new Pos(Doc.Body, o + 13, Bias.Before)));
            seat.Execute(Commands.Commands.Delete);
            seat.Select(Sel.Caret(Doc.Body, o + 2));
            seat.Execute(Commands.Commands.Backspace);
            Assert.Equal("", seat.Status);
            Assert.True(Specs.IsHidden(seat.Doc.Open(Doc.Body).Items[o + 1].Props), "the empty line's break is hidden");
            Assert.True(LockedAlone(seat.Doc), "the block stays alone");
            Assert.Equal("Before para.\n\n```js\nvar x = 1;\n```\n", Layout.Save(file, seat.Doc, Specs));
        }

        // PR #249 review (Commands.cs:774): B deletes the text under a fence, A takes the empty line
        // with Backspace, then B undoes its delete. The undo brings B's text back, in the fence's
        // paragraph; the save writes the fence on lines of its own, then the text, then the paragraph
        // after it (round 6: no extra fence before that one), and it reloads as it was. When B types in
        // that line while A takes it (neither has heard the other), A's delete meets the insert and its
        // break shows struck, so B's text keeps a paragraph of its own. A fence the file left open is
        // closed before text that shares its paragraph. Fails if the undo leaves B's text hidden, the
        // writer puts text on or inside a fence, or a later paragraph reloads as code.
        [Fact]
        [Trait("Priority", "P0")]
        public void Two_seats_never_save_text_onto_a_fences_line_after_an_undo_or_a_concurrent_edit()
        {
            var file = "```js\nvar x = 1;\n```\n\nAfter para.\n\nNext para.\n";
            var room = Seeded(file);
            var o = room.At("A").Doc.Open(Doc.Body).Items.FindIndex(item => item.Props.Get(SpecTable.Locked) != null);
            room.Selects("B", o + 2, o + 13);
            room.At("B").Execute(Commands.Commands.Delete);
            room.Selects("A", o + 2, o + 2);
            room.At("A").Execute(Commands.Commands.Backspace);
            room.At("B").Undo();
            Assert.False(LockedAlone(room.At("B").Doc), "the undo brings B's text back, beside the fence");
            Assert.Equal(file, Layout.Save(file, room.At("A").Doc, Specs));
            Assert.Equal(file, Layout.Save(file, room.At("B").Doc, Specs));
            var back = Loaded(file);
            Assert.True(LockedAlone(back.Doc), "the save reloads with the fence alone");
            Assert.Equal(file.Replace("After para.", "After it."), Saved(file, "After para.", "After it."));

            room = Seeded(file);
            room.Selects("B", o + 2, o + 13);
            room.At("B").Execute(Commands.Commands.Delete);
            room.Stall("A");
            room.Selects("A", o + 2, o + 2);
            room.At("A").Execute(Commands.Commands.Backspace);
            room.Selects("B", o + 2, o + 2);
            room.At("B").Execute(Commands.Commands.Type("New"));
            room.Unstall("A");
            var saved = Layout.Save(file, room.At("A").Doc, Specs);
            Assert.Equal(saved, Layout.Save(file, room.At("B").Doc, Specs));
            Assert.Equal("```js\nvar x = 1;\n```\n\nNew\n\nNext para.\n", saved);

            // A fence the file left open, then text in its paragraph and a paragraph after. A last line of
            // the fence's run and one more character ("```!", round 8) closes nothing either.
            foreach (var open in new[] { "```js\nvar x = 1;\n", "```js\nvar x = 1;\n```!\n" })
            {
                var joined = Loaded(open).Doc;
                var body = joined.Open(Doc.Body);
                var tail = new List<Item> { Item.OfBreak(Props.Empty.With(Specs.HideKey("Z.1"), SpecTable.On)) };
                tail.AddRange(Item.Chars("After", Props.Empty));
                tail.Add(Item.OfBreak(Props.Empty));
                tail.AddRange(Item.Chars("Next", Props.Empty));
                new InsertOp(Doc.Body, body.Items.Count, tail.ToArray()).Apply(joined, Specs, null);
                Assert.False(LockedAlone(joined), "the text shares the open fence's paragraph");
                saved = Layout.Save(open, joined, Specs);
                Assert.Equal(open + "```\n\nAfter\n\nNext\n", saved);
                back = Loaded(saved);
                Assert.True(LockedAlone(back.Doc), "it reloads with the fence alone");
                Assert.Equal(saved, Layout.Save(saved, back.Doc, Specs));
                Assert.Equal(open + "```\n\nAfter\n\nNext two\n", Saved(saved, "Next", "Next two"));
            }
        }

        // PR #249 review round 7 (Markdown.cs:1057): the writer looked for fences inside front matter, so a
        // YAML value holding a fence-like line made it close a fence that was never open, before the text
        // after the front matter. Such a file was refused on open, and text added after a front matter on
        // its own reloaded as locked code. Fails if a fence-like line in front matter changes the bytes
        // written after it, or text after it reloads locked. For both closers the reader takes (round 8).
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData("---")]
        [InlineData("...")]
        public void A_fence_like_line_in_front_matter_never_closes_a_fence_after_it(string closer)
        {
            var head = "---\nnote: |\n  ```\n" + closer + "\n";
            var file = head + "\nAfter para.\n";
            Assert.Equal(file, Layout.Save(file, Loaded(file).Doc, Specs));
            Assert.Equal(head + "\nAfter it.\n", Saved(file, "After para.", "After it."));

            // Text typed after a front matter on its own, as a new paragraph and (another seat's undo)
            // in the front matter's own paragraph.
            foreach (var hidden in new[] { false, true })
            {
                var doc = Loaded(head).Doc;
                var body = doc.Open(Doc.Body);
                var tail = new List<Item> { Item.OfBreak(hidden ? Props.Empty.With(Specs.HideKey("Z.1"), SpecTable.On) : Props.Empty) };
                tail.AddRange(Item.Chars("After", Props.Empty));
                tail.Add(Item.OfBreak(Props.Empty));
                tail.AddRange(Item.Chars("Next", Props.Empty));
                new InsertOp(Doc.Body, body.Items.Count, tail.ToArray()).Apply(doc, Specs, null);
                var saved = Layout.Save(head, doc, Specs);
                Assert.Equal(head + "\nAfter\n\nNext\n", saved);
                var back = Loaded(saved);
                Assert.True(LockedAlone(back.Doc), "the text reloads as text, apart from the front matter");
                Assert.Equal(head + "\nAfter\n\nNext two\n", Saved(saved, "Next", "Next two"));
            }
        }

        // Two seats on the document a file reads as: each of its flows (the body, a block's source) seeds the room.
        private static Room Seeded(string file)
        {
            var doc = Loaded(file).Doc;
            var ops = new List<Op>();
            foreach (var flow in doc.Flows)
            {
                if (flow.Items.Count > 1) ops.Add(new InsertOp(flow.Path, 1, flow.Items.GetRange(1, flow.Items.Count - 1).ToArray()));
            }

            return new Room("", ops.ToArray());
        }

        // True when every locked block that shows is alone in its paragraph.
        private static bool LockedAlone(Doc doc)
        {
            var flow = doc.Open(Doc.Body);
            foreach (var start in Editor.Core.Surface.ParaText.Starts(flow, Specs))
            {
                for (var i = start + 1; i < Editor.Core.Surface.ParaText.End(flow, start, Specs); i++)
                {
                    if (flow.Items[i].Props.Get(SpecTable.Locked) != null && !Specs.IsHidden(flow.Items[i].Props) && Editor.Core.Surface.ParaText.Text(flow, start, Specs) != Editor.Core.Surface.ParaText.Island) return false;
                }
            }

            return true;
        }

        // A paragraph of spaces only, as Enter then a space leaves it, reads as
        // none in a file. It must not refuse the agent's next Edit (not_kept), nor the save after it.
        [Theory]
        [Trait("Priority", "P0")]
        [InlineData(" ")]
        [InlineData("   ")]
        public void A_paragraph_of_spaces_only_does_not_refuse_an_agent_edit(string spaces)
        {
            var file = "alpha\n\nbravo\n";
            var seat = Loaded(file);
            seat.Select(Sel.Caret(Doc.Body, 6));
            seat.Execute(Commands.Commands.Enter);
            seat.Execute(Commands.Commands.Type(spaces));
            var edit = seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("bravo", "charlie") });
            Assert.Null(edit.Error);
            var saved = Layout.Save(file, seat.Doc, Specs);
            Assert.NotNull(saved);
            Assert.Equal("\nalpha\ncharlie", Editor.Core.Surface.Reconcile.Content(Markdown.ReadFile(saved).Items));

            // An outside write merges as the grain does (EditorDocument: the whole file as one Edit).
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", "alpha\n\ndelta\n") }).Error);
        }

        // The file loaded, the caret at offset at, the commands run, then saved.
        private static string Entered(string file, int at, params Commands.Command[] commands)
        {
            var seat = Loaded(file);
            seat.Select(Sel.Caret(Doc.Body, at));
            foreach (var command in commands) seat.Execute(command);
            return Layout.Save(file, seat.Doc, Specs);
        }

        private static string Pressed(string file, int from, int to, params Commands.Command[] commands)
        {
            var seat = Loaded(file);
            var o = seat.Doc.Open(Doc.Body).Items.FindIndex(item => item.Props.Get(SpecTable.Locked) != null);
            seat.Select(new Sel(new Pos(Doc.Body, o + from, Bias.Before), new Pos(Doc.Body, o + to, Bias.Before)));
            foreach (var command in commands) seat.Execute(command);
            return Layout.Save(file, seat.Doc, Specs);
        }

        // Lead ruling "the agent may edit inside raw blocks: it quotes their text verbatim". Fails
        // if an Edit that quotes a fence's text is refused, or the save rewrites other blocks.
        [Fact]
        [Trait("Priority", "P1")]
        public void The_agent_edits_inside_a_fence_by_quoting_its_text()
        {
            var text = "Intro\n\n```js\nvar x = 1;\n\ny();\n```\n\nEnd\n";
            Assert.Equal("Intro\n\n```js\nvar x = 2;\n\ny();\n```\n\nEnd\n", Saved(text, "var x = 1;", "var x = 2;"));
        }

        // The read-back check: a paragraph added after a list's last item would join that item if its slice kept
        // the item's single line feed. Fails if the save does not read as the editor's own Markdown.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_save_that_would_read_otherwise_gets_a_blank_line_at_that_spot()
        {
            var text = "- a\n- b\n";
            var seat = Loaded(text);
            Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("- b", "- b\n\nNew") }).Error);
            var now = Markdown.Write(seat.Doc.Open(Doc.Body), Specs, seat.Doc).Text;
            var saved = Layout.Save(text, seat.Doc, Specs);
            Assert.Equal("- a\n- b\n\nNew\n", saved);
            Assert.Equal(Reconcile.Content(Markdown.ReadFile(now).Items), Reconcile.Content(Markdown.ReadFile(saved).Items));
        }

        // The read-back check as a law, over random files: blocks of every shape the reader knows or
        // keeps raw, joined by one to three line feeds, LF or CRLF, then 1 to 3 random block edits
        // through the file lane. Fails, naming its seed, if a save with no edit is not the file byte
        // for byte, or if a save after the edits reads otherwise than the editor's own Markdown.
        // EDITOR_FUZZ_SEEDS=<n> runs seeds 1 to n.
        [Fact]
        [Trait("Priority", "P0")]
        public void R2_law_a_save_reads_as_the_editor_s_own_Markdown_and_with_no_edit_is_the_file()
        {
            var seeds = FuzzSeeds.Count(FuzzSeeds.Big, 60);
            var refused = new List<int>();
            for (var seed = 1; seed <= seeds; seed++)
            {
                var random = new System.Random(seed);
                var file = "";
                var blocks = 1 + random.Next(6);
                for (var b = 0; b < blocks; b++) file += (b == 0 ? "" : new[] { "\n", "\n\n", "\n\n", "\n\n\n" }[random.Next(4)]) + Block(random, b);
                file += new[] { "", "\n", "\n", "\n\n" }[random.Next(4)];
                if (random.Next(4) == 0) file = file.Replace("\n", "\r\n");

                var seat = Loaded(file);
                Assert.True(file == Layout.Save(file, seat.Doc, Specs), "seed " + seed + ": no edit, not the file");

                for (var step = 1 + random.Next(3); step > 0; step--)
                {
                    var now = seat.Read(Markdown.File).Text;
                    var starts = Markdown.ReadFile(now).BlockAt;
                    var k = random.Next(starts.Count);
                    var end = k + 1 < starts.Count ? starts[k + 1] : now.Length;
                    var pick = random.Next(3);
                    var put = pick == 0 ? "" : pick == 1 ? Block(random, 10 + step) + "\n\n" : now.Substring(starts[k], end - starts[k]) + Block(random, 20 + step) + "\n\n";
                    var text = now.Substring(0, starts[k]) + put + now.Substring(end);
                    seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", text) });
                }

                var saved = Layout.Save(file, seat.Doc, Specs);
                if (saved == null) refused.Add(seed);
                if (saved == null) continue;
                var written = Markdown.Write(seat.Doc.Open(Doc.Body), Specs, seat.Doc).Text;
                Assert.True(Key(Markdown.ReadFile(written)) == Key(Markdown.ReadFile(saved)), "seed " + seed + ": the save reads otherwise\n" + saved);
            }

            Assert.True(refused.Count == 0, "refused: " + string.Join(",", refused));
        }

        // A random block of the law's files; n keeps its words apart from other blocks'.
        private static string Block(System.Random random, int n)
        {
            var word = "w" + n + "x" + random.Next(100);
            switch (random.Next(11))
            {
                case 0: return "# Head " + word;
                case 1: return "Para " + word + "\nwrapped on" + (random.Next(2) == 0 ? "  " : "") + "\nthree lines";
                case 2: return "One line " + word;
                case 3: return "- a " + word + (random.Next(2) == 0 ? "\n- b" : "\n\n- b");
                case 4: return "* star " + word;
                case 5: return "1. one " + word + "\n2. two";
                case 6: return "> quote " + word;
                case 7: return "```\ncode " + word + "\n\nmore\n```";
                case 8: return "Some *it* " + word;
                case 9: return "| a | b |\n| --- | --- |\n| " + word + " | 2 |";
                default: return "---\nfront: " + word + "\n---";
            }
        }

        // What a read reads as, item for item: kinds, text, object types, sources and props.
        private static string Key(Parsed read)
        {
            var key = "";
            foreach (var item in read.Items)
            {
                key += "|" + item.Kind + ":" + item.Text + ":" + item.Type;
                for (var p = 0; p < item.Props.Count; p++) key += ";" + item.Props.KeyAt(p) + "=" + item.Props.ValueAt(p);
            }

            return key;
        }

        private static string Saved(string text, string find, string replace)
        {
            var seat = Loaded(text);
            if (find != null) Assert.Null(seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace(find, replace) }).Error);
            return Layout.Save(text, seat.Doc, Specs);
        }

        // Block b (from 1) of the text: "raw:" and its source, or "text".
        // PR #249 review round 2 (thread at Markdown.cs:1609): the reader lowered a refused address whole, once in
        // SafeLink and twice in LinkLoss, a unit at a time (the square of its length). It checks for controls first now,
        // SafeLink lowers only the 8 units that can make a scheme, LinkLoss only the part it names, and Lower copies the
        // runs between capitals once. Measured on the helpers: the reader of so long a paragraph is itself still slow
        // (about 3 GB for 20,000 units, with or without this change; not checked here). A short DEL link still reads as
        // locked text. Fails if a helper lowers the whole address unit by unit (hundreds of megabytes each).
        [Fact]
        [Trait("Priority", "P1")]
        public void A_long_link_with_DEL_is_refused_without_lowering_the_whole_address()
        {
            var tail = new string('A', 20000);
            Assert.Equal("raw:See [x](https://e.com/A\u007FB).", Shown("See [x](https://e.com/A\u007FB).\n", 1));

            var safe = false;
            Assert.True(Allocated(() => safe = SpecTable.SafeLink(" HTTPS://E.COM/" + tail)) < 1_000_000, "SafeLink lowers the whole address");
            Assert.True(safe);
            string loss = null;
            Assert.True(Allocated(() => loss = Html.LinkLoss(" HTTPS://E.COM/\u007F" + tail)) < 1_000_000, "LinkLoss lowers the whole address");
            Assert.Equal("link https:", loss);
            string lower = null;
            var spent = Allocated(() => lower = SpecTable.Lower(tail));
            Assert.True(spent < 20_000_000, "Lower allocated " + spent.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes");
            Assert.Equal(new string('a', 20000), lower);
            Assert.Equal("link ../a b", Html.LinkLoss("../A B"));
            Assert.Equal("abc-xyz", SpecTable.Lower("AbC-xYz"));
        }

        // PR #249 review round 3 (thread at FileLayoutTests.cs:909): a long link's cost through the reader and the entry
        // paths, not only its helpers. Each step runs at 10,000 and 20,000 units, and the larger allocates under three times
        // the smaller (twice for a cost that grows with the length, four times for its square): a file whose link holds
        // DEL right after the scheme (it reads as one locked block, and the size test sees no other path), the same with a
        // safe link written back, the Markdown a paste or an agent reads, and the text typed. Fails if a step copies its
        // text unit by unit again: ParaText.Clean and Plain, and Markdown's Unescaped, Url, Breaks and Spelling did.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_long_link_reads_writes_and_types_without_copying_its_text_per_unit()
        {
            Assert.Equal("raw:See [x](https:\u007F//e.com/AAA).", Shown("See [x](https:\u007F//e.com/AAA).\n", 1));

            void Linear(string label, System.Func<int, System.Action> make)
            {
                make(500)();
                var small = Allocated(make(10000));
                var big = Allocated(make(20000));
                Assert.True(big < 3 * small, label + " allocated " + small.ToString() + " then " + big.ToString() + " bytes");
            }

            string Link(int n, string scheme) => "See [x](" + scheme + "//e.com/" + new string('A', n) + ").";
            Linear("ReadFile of a refused link", n => () => Markdown.ReadFile(Link(n, "https:\u007F") + "\n"));
            Linear("ReadFile of a safe link", n => () => Markdown.ReadFile(Link(n, "https:") + "\n"));

            // Round 4 (thread at FileLayoutTests.cs:948): an escaped address (Unescaped, Url) and a spelling the writer
            // makes otherwise (Spelling: \_ written as _), each kept as editable text.
            string Escaped(int n) => "See [x](https://e.com/" + new string('A', n) + "\\(y\\)).";
            string Spelt(int n) => Link(n, "https:") + " snake\\_case.";
            Assert.Equal("text", Shown(Escaped(3) + "\n", 1));
            Assert.Equal("text", Shown(Spelt(3) + "\n", 1));
            Linear("ReadFile of an escaped link", n => () => Markdown.ReadFile(Escaped(n) + "\n"));
            Linear("ReadFile of a link with a spelling the writer changes", n => () => Markdown.ReadFile(Spelt(n) + "\n"));
            Linear("Read of a safe link", n => () => Markdown.Read(Link(n, "https:")));
            Linear("Write of a safe link", n =>
            {
                var flow = new Flow(Doc.Body);
                flow.Items.Clear();
                flow.Items.AddRange(Markdown.Read(Link(n, "https:")).Items);
                return () => Markdown.Write(flow, Specs, null);
            });
            // A bare seat: the test Room logs each committed op as text, which costs the square of a long one.
            Session Seat()
            {
                var seat = new Session("S", "u", new Doc(), 0, Specs);
                seat.Select(Sel.Caret(Doc.Body, 1));
                return seat;
            }

            Linear("Typing a link's text", n =>
            {
                var seat = Seat();
                var text = Link(n, "https:\u007F");
                return () => seat.Execute(Commands.Commands.Type(text));
            });
            Linear("Pasting a link's text", n =>
            {
                var seat = Seat();
                var text = Link(n, "https:\u007F");
                return () => seat.Execute(Commands.Commands.PasteText(text));
            });

            // What typing and pasting put in: the text itself, DEL and all (Clean keeps it; a link check refuses it later).
            foreach (var paste in new[] { false, true })
            {
                var seat = Seat();
                var text = Link(1000, "https:\u007F");
                seat.Execute(paste ? Commands.Commands.PasteText(text) : Commands.Commands.Type(text));
                Assert.Equal(text, ParaText.Text(seat.Doc.Open(Doc.Body), 0, Specs));
            }
        }

        private static long Allocated(System.Action run)
        {
            var before = System.GC.GetAllocatedBytesForCurrentThread();
            run();
            return System.GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static string Shown(string text, int b)
        {
            var read = Markdown.ReadFile(text);
            if (!IsRaw(read, b)) return "text";
            var n = 0;
            for (var i = 0; i < read.Items.Count; i++) if (read.Items[i].Kind == ItemKind.Break && ++n == b) return "raw:" + read.Items[i + 1].Text;
            return null;
        }

        private static bool IsRaw(Parsed read, int b)
        {
            var n = 0;
            for (var i = 0; i + 1 < read.Items.Count; i++)
            {
                if (read.Items[i].Kind == ItemKind.Break && ++n == b) return read.Items[i + 1].Type == Markdown.Raw && read.Items[i + 1].Props.Get(SpecTable.Locked) != null;
            }

            return false;
        }

        // Word-style cells (PR #229): a pipe table's cells hold inline Markdown, and a table whose
        // cells hold several paragraphs or a shaped one is an HTML table whose cells hold Markdown
        // blocks. A file of both loads into cells with their looks, saves byte for byte, and an
        // Edit inside a cell changes that cell's flow and the table block's lines only.
        // Fails if a pipe cell is read as plain text, if the HTML table is not read as a table, if
        // its cells lose a paragraph, a heading, a list or bold, or if a save rewrites either table.
        [Fact]
        [Trait("Priority", "P0")]
        public void Rich_cells_load_from_a_pipe_table_and_an_HTML_table_save_byte_identical_and_take_an_Edit()
        {
            var text = "# Plan\n\n| Task | **Owner** |\n| --- | --- |\n| [Write](https://x.example) | Ana<br>Ben |\n\n"
                + "<table>\n<tr>\n<td>\n\n## Step\n\n- one\n- two\n\n</td>\n<td></td>\n</tr>\n<tr>\n<td>\n\nplain\n\n</td>\n<td>\n\nfirst\n\nsecond **bold**\n\n</td>\n</tr>\n</table>\n\nEnd\n";
            var seat = Loaded(text);
            Assert.Equal(text, Layout.Save(text, seat.Doc, Specs));

            var tables = new List<string>();
            foreach (var item in seat.Doc.Open(Doc.Body).Items) if (item.Type == TableGrid.Type) tables.Add(Doc.Body + "/" + item.Id);
            Assert.Equal(2, tables.Count);
            var pipe = TableGrid.Of(seat.Doc, tables[0], Specs);
            var owner = seat.Doc.Open(TableGrid.Cell(tables[0], pipe.Rows[0], pipe.Cols[1]));
            Assert.Equal(SpecTable.On, owner.Items[1].Props.Get(SpecTable.Bold));
            Assert.Equal("https://x.example", seat.Doc.Open(TableGrid.Cell(tables[0], pipe.Rows[1], pipe.Cols[0])).Items[1].Props.Get(SpecTable.Link));
            Assert.Equal("Ana" + ParaText.Line + "Ben", pipe.Text(1, 1));

            var html = TableGrid.Of(seat.Doc, tables[1], Specs);
            Assert.Equal("2x2", html.Rows.Count + "x" + html.Cols.Count);
            var step = seat.Doc.Open(TableGrid.Cell(tables[1], html.Rows[0], html.Cols[0]));
            var starts = ParaText.Starts(step, Specs);
            Assert.Equal(3, starts.Count);
            Assert.Equal("2", step.Items[starts[0]].Props.Get(SpecTable.Heading));
            Assert.Equal("bullet", step.Items[starts[2]].Props.Get(SpecTable.List));
            Assert.Equal("", html.Text(0, 1));
            Assert.Equal("first" + ParaText.Line + "second bold", html.Text(1, 1));

            var edit = seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("plain", "**plain**") });
            Assert.Null(edit.Error);
            var cell = seat.Doc.Open(TableGrid.Cell(tables[1], html.Rows[1], html.Cols[0]));
            Assert.Equal(SpecTable.On, cell.Items[1].Props.Get(SpecTable.Bold));
            // The edited table is one changed block: it takes the editor's form (a blank line between
            // list items); the blocks around it keep their bytes.
            Assert.Equal(text.Replace("\nplain\n", "\n**plain**\n").Replace("- one\n- two", "- one\n\n- two"), Layout.Save(text, seat.Doc, Specs));
        }

        private static Session Loaded(string text)
        {
            var seat = new Session("D", "user-D", new Doc(), 0, Specs);
            var load = seat.Edit(Markdown.File, new List<FindReplace> { new FindReplace("", text) });
            Assert.Null(load.Error);
            return seat;
        }

        private static string Golden(string name)
        {
            return File.ReadAllText(Path.Combine(System.AppContext.BaseDirectory, "Goldens", "md", name));
        }

        private static bool IsWord(string token)
        {
            foreach (var c in token) if (!char.IsLetter(c)) return false;
            return true;
        }

        private static int Count(string text, string token)
        {
            var n = 0;
            for (var at = text.IndexOf(token, System.StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + 1, System.StringComparison.Ordinal)) n++;
            return n;
        }
    }
}
