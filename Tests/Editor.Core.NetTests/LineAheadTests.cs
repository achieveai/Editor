namespace Editor.Core.NetTests
{
    using Editor.Core.Commands;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "the -1 line is a paragraph like any other" (ParaText.Starts). Text typed at its
    // start goes in ahead of its hidden first break, at item 0, so its text does not always
    // start after that break. Each seat here holds "-" at 0, the hidden first break (a bullet) at
    // 1 and "X" at 2.
    public class LineAheadTests
    {
        private static readonly SpecTable Specs = SpecTable.Standard();

        // A delete reaches item 0 when it is text: a cut or a delete of a selection from the line's
        // start, and Backspace after that text. Backspace at the very start changes nothing and
        // keeps the caret there. A break at item 0, hidden or not, is still never hidden. Fails if
        // Commands.Hide moves every start below 1 up to 1 (the "-" stays, the caret jumps after
        // it), or if it no longer keeps a break at item 0.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_delete_on_the_line_takes_text_at_item_0_and_never_the_first_break()
        {
            var seat = Seat();
            seat.Select(new Sel(new Pos(Doc.Body, 0, Bias.Before), new Pos(Doc.Body, 1, Bias.Before)));
            seat.Execute(Commands.Delete);
            Assert.Equal("X", Line(seat));

            // Hidden now, so a Backspace that walks back to it over the hidden break hides nothing more.
            seat.Select(Sel.Caret(Doc.Body, 2));
            seat.Execute(Commands.Backspace);
            Assert.Equal(1, seat.Doc.Open(Doc.Body).Items[0].Props.Count);

            seat = Seat();
            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.Backspace);
            Assert.Equal("X", Line(seat));

            seat = Seat();
            seat.Select(Sel.Caret(Doc.Body, 0));
            seat.Execute(Commands.Backspace);
            Assert.Equal("-X", Line(seat));
            Assert.Equal(0, seat.Selection.From);

            // The break at item 0: hidden (the line before anything was typed ahead of it), and shown.
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("X", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            seat = new Session("A", "user-A", doc, 0, Specs);
            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.Backspace);
            Assert.Equal(1, seat.Doc.Open(Doc.Body).Items[0].Props.Count);

            doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("X", Props.Empty)).Apply(doc, Specs, null);
            seat = new Session("A", "user-A", doc, 0, Specs);
            seat.Select(new Sel(new Pos(Doc.Body, 0, Bias.Before), new Pos(Doc.Body, 2, Bias.Before)));
            seat.Execute(Commands.Delete);
            Assert.Equal(0, seat.Doc.Open(Doc.Body).Items[0].Props.Count);
            Assert.Equal("", ParaText.Text(seat.Doc.Open(Doc.Body), 0, Specs));
        }

        // Enter between "-" and "X": both halves stay bullets, as Enter keeps a split paragraph's
        // shape and gives the new one the rows that continue, and one undo makes one line again.
        // Fails if the -1 line's Enter puts only its new break at the caret: the first half, ahead
        // of the hidden break, then has no break to hold the bullet and reads as plain.
        [Fact]
        [Trait("Priority", "P1")]
        public void Enter_on_the_line_ahead_of_its_hidden_first_break_keeps_the_shape_on_both_halves()
        {
            var seat = Seat();
            seat.Select(Sel.Caret(Doc.Body, 1));
            seat.Execute(Commands.Enter);
            var flow = seat.Doc.Open(Doc.Body);
            var starts = ParaText.Starts(flow, Specs);
            Assert.Equal(2, starts.Count);
            Assert.Equal("-", ParaText.Text(flow, starts[0], Specs));
            Assert.Equal("X", ParaText.Text(flow, starts[1], Specs));
            Assert.Equal("bullet", Shape(flow, starts[0]));
            Assert.Equal("bullet", Shape(flow, starts[1]));
            Assert.Equal(starts[1] + 1, seat.Selection.From);

            seat.Undo();
            Assert.Equal(new[] { -1 }, ParaText.Starts(flow, Specs).ToArray());
            Assert.Equal("-X", Line(seat));
            Assert.Equal("bullet", Shape(flow, -1));
        }

        private static Session Seat()
        {
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("X", Props.Empty)).Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, SpecTable.List, "bullet").Apply(doc, Specs, null);
            new SetOp(Doc.Body, 0, 1, Specs.HideKey("t.1"), SpecTable.On).Apply(doc, Specs, null);
            var seat = new Session("A", "user-A", doc, 0, Specs);
            seat.ReadBack(Doc.Body, -1, "-X", 1);
            Assert.Equal("-", seat.Doc.Open(Doc.Body).Items[0].Text);
            return seat;
        }

        private static string Line(Session seat)
        {
            return ParaText.Text(seat.Doc.Open(Doc.Body), -1, Specs);
        }

        private static string Shape(Flow flow, int start)
        {
            var head = ParaText.Head(flow, start, Specs);
            return head < 0 ? "none" : flow.Items[head].Props.Get(SpecTable.List);
        }
    }
}
