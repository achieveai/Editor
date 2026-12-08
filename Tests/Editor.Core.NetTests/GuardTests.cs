namespace Editor.Core.NetTests
{
    using System;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Contract "what cannot be placed is refused out loud, and changes nothing": a seat takes
    // versions one by one and acks only for its batch in flight, the authority takes a batch
    // made on a version it holds, and an op stays inside its flow. A late batch is not one of
    // these: TwoSeatTests shows it is made current.
    public class GuardTests
    {
        [Fact]
        [Trait("Priority", "P1")]
        public void A_version_out_of_order_an_ack_for_no_batch_and_an_op_outside_its_flow_are_refused_and_change_nothing()
        {
            var specs = SpecTable.Standard();
            var caret = Sel.Caret(Doc.Body, 1);
            var typed = new Op[] { new InsertOp(Doc.Body, 1, Item.Chars("x", Props.Empty)) };

            // A seat at version 3 is given version 5, then version 3 again, then an ack it does not wait for.
            var seat = new Session("A", "user-A", new Doc(), 3, specs);
            var theirs = new Batch("B#1", "B", "user-B", 3, typed, caret, caret, Origins.Typed);
            var gap = Assert.Throws<ArgumentException>(() => seat.Receive(theirs, 5));
            Assert.Equal("Seat A is at version 3 and was given version 5.", gap.Message);
            Assert.Throws<ArgumentException>(() => seat.Receive(theirs, 3));
            var ack = Assert.Throws<ArgumentException>(() => seat.Ack("A#7", 4));
            Assert.Equal("Ack for batch A#7, which is not in flight at seat A.", ack.Message);
            Assert.Equal(DocDump.Write(new Doc()), DocDump.Write(seat.Doc));
            Assert.Equal(3, seat.Version);

            // An authority that started on version 3 is given a batch made on 2, and one made on 4.
            var authority = new Authority(new Doc(), 3, specs);
            foreach (var made in new[] { 2, 4 })
            {
                var refused = Assert.Throws<ArgumentException>(
                    () => authority.Submit(new Batch("B#1", "B", "user-B", made, typed, caret, caret, Origins.Typed)));
                Assert.Equal("Batch B#1 was made on version " + made + ". The authority holds versions 3 to 3.", refused.Message);
            }

            Assert.Equal(DocDump.Write(new Doc()), DocDump.Write(authority.Doc));
            Assert.Equal(3, authority.Version);

            // A new document holds one item, the body's break. No op reaches past it, and none
            // changes a part of its range before it is refused.
            var doc = new Doc();
            var flow = doc.Open(Doc.Body);
            Assert.Throws<ArgumentException>(() => new InsertOp(Doc.Body, 2, Item.Chars("x", Props.Empty)).Apply(doc, specs, null));
            Assert.Throws<ArgumentException>(() => new SetOp(Doc.Body, 0, 2, SpecTable.Bold, SpecTable.On).Apply(doc, specs, null));
            Assert.Throws<ArgumentException>(() => new SetOp(Doc.Body, 1, 0, SpecTable.Bold, SpecTable.On).Apply(doc, specs, null));
            Assert.Throws<ArgumentException>(() => ParaText.ToModel(flow, 0, 1, specs));
            Assert.Equal(DocDump.Write(new Doc()), DocDump.Write(doc));
        }

        // PR #229 review: the authority applied a batch's ops one by one, so one that threw left the
        // ones before it applied with no version, and sending the batch again applied them twice.
        // Fails if a batch whose last op does not apply changes the document or the version, or if
        // the same batch with that op fixed does not commit once.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_batch_whose_last_op_does_not_apply_commits_none_of_its_ops()
        {
            var specs = SpecTable.Standard();
            var caret = Sel.Caret(Doc.Body, 1);
            var typed = new InsertOp(Doc.Body, 1, Item.Chars("x", Props.Empty));
            var authority = new Authority(new Doc(), 0, specs);
            var empty = DocDump.Write(authority.Doc);
            foreach (var set in new[] { new SetOp(Doc.Body, 0, 9, SpecTable.Bold, SpecTable.On), new SetOp(Doc.Body, 2, 1, SpecTable.Bold, SpecTable.On) })
            {
                Assert.Throws<ArgumentException>(() => authority.Submit(new Batch("B#1", "B", "user-B", 0, new Op[] { typed, set }, caret, caret, Origins.Typed)));
                Assert.Equal(empty, DocDump.Write(authority.Doc));
                Assert.Equal(0, authority.Version);
            }

            authority.Submit(new Batch("B#1", "B", "user-B", 0, new Op[] { typed, new SetOp(Doc.Body, 1, 2, SpecTable.Bold, SpecTable.On) }, caret, caret, Origins.Typed));
            Assert.Equal(1, authority.Version);
            Assert.Equal("x", ParaText.Text(authority.Doc.Open(Doc.Body), 0, specs));
        }

        // PR #229 review (GuardTests.cs:53): a Move whose target lies strictly inside its own block
        // has nowhere to go. Apply refuses it before it takes the block out; a target at either
        // edge of the block is no move and applies. Fails if Apply moves any item, or throws for
        // an edge.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_move_into_its_own_block_is_refused_and_changes_nothing()
        {
            var specs = SpecTable.Standard();
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("abcdef", Props.Empty)).Apply(doc, specs, null);
            var before = DocDump.Write(doc);

            foreach (var target in new[] { 3, 4 })
            {
                Assert.Throws<ArgumentException>(() => new MoveOp(Doc.Body, 2, 5, target).Apply(doc, specs, null));
                Assert.Equal(before, DocDump.Write(doc));
            }

            new MoveOp(Doc.Body, 2, 5, 2).Apply(doc, specs, null);
            new MoveOp(Doc.Body, 2, 5, 5).Apply(doc, specs, null);
            Assert.Equal(before, DocDump.Write(doc));
        }

        // PR #229 review (SetOp.cs:157): an empty Set made current over an insert at its offset
        // mapped its start after the insert and its end before it, so it came out reversed and
        // Apply threw. Equal ends stay equal. Fails if the moved Set is reversed, or does not apply.
        [Fact]
        [Trait("Priority", "P1")]
        public void An_empty_set_over_an_insert_at_its_offset_stays_empty_and_applies()
        {
            var specs = SpecTable.Standard();
            var doc = new Doc();
            new InsertOp(Doc.Body, 1, Item.Chars("ab", Props.Empty)).Apply(doc, specs, null);
            var insert = new InsertOp(Doc.Body, 2, Item.Chars("xyz", Props.Empty));
            var empty = new SetOp(Doc.Body, 2, 2, SpecTable.Bold, SpecTable.On);

            var moved = (SetOp)empty.Moved(insert)[0];
            var crossed = new System.Collections.Generic.List<Op>();
            OpLists.Cross(new System.Collections.Generic.List<Op> { insert }, new System.Collections.Generic.List<Op> { empty }, crossed, specs);
            Assert.Equal(moved.From, moved.To);
            Assert.Single(crossed);
            Assert.Equal(((SetOp)crossed[0]).From, ((SetOp)crossed[0]).To);
            insert.Apply(doc, specs, null);
            var before = DocDump.Write(doc);
            moved.Apply(doc, specs, null);
            foreach (var op in crossed) op.Apply(doc, specs, null);
            Assert.Equal(before, DocDump.Write(doc));
        }

        // PR #229 review: a host refuses a batch by what it would leave (the server, a file over the size
        // limit). Accepts sees the staged document with the batch applied; a refusal throws, commits
        // nothing and tells no seat. Fails if Accepts is asked of anything but that staged copy, or if a
        // refused batch changes the document, the version, or raises Committed or Acked.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_batch_the_host_does_not_accept_commits_nothing_and_tells_no_seat()
        {
            var specs = SpecTable.Standard();
            var caret = Sel.Caret(Doc.Body, 1);
            var authority = new Authority(new Doc(), 0, specs);
            var empty = DocDump.Write(authority.Doc);
            var heard = 0;
            authority.Committed += (b, v) => heard++;
            authority.Acked += (id, v) => heard++;
            string seen = null;
            authority.Accepts = staged =>
            {
                seen = ParaText.Text(staged.Open(Doc.Body), 0, specs);
                return seen.Length < 3;
            };

            Assert.Throws<InvalidOperationException>(() => authority.Submit(new Batch("B#1", "B", "user-B", 0,
                new Op[] { new InsertOp(Doc.Body, 1, Item.Chars("xyz", Props.Empty)) }, caret, caret, Origins.Typed)));
            Assert.Equal("xyz", seen);
            Assert.Equal(empty, DocDump.Write(authority.Doc));
            Assert.Equal(0, authority.Version);
            Assert.Equal(0, heard);

            authority.Submit(new Batch("B#2", "B", "user-B", 0, new Op[] { new InsertOp(Doc.Body, 1, Item.Chars("xy", Props.Empty)) }, caret, caret, Origins.Typed));
            Assert.Equal(1, authority.Version);
            Assert.Equal(2, heard);
        }
    }
}
