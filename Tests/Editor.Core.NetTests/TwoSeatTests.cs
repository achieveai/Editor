namespace Editor.Core.NetTests
{
    using Xunit;

    // Contracts "same spot, two inserts: the committed one goes first" and "a late batch is
    // never refused, and a batch sent again changes nothing". The lines are the ones the demo
    // page's ops log showed for the same keys, with a wire delay and with seat B offline.
    public class TwoSeatTests
    {
        private const string Seed = "Hello big world";

        [Fact]
        [Trait("Priority", "P0")]
        public void Two_inserts_at_the_same_spot_both_stay_and_the_one_committed_first_goes_first()
        {
            var room = new Room(Seed);

            // As with a wire delay: neither seat has the other's key when it types its own.
            room.Stall("A");
            room.Stall("B");
            room.Reads("A", "Hello big worldx");
            room.Reads("B", "Hello big worldy");
            room.Unstall("A");
            room.Unstall("B");

            Assert.Equal(new[] { "A#1 1→2 Insert b@16 \"x\"", "B#1 1→3 Insert b@17 \"y\"" }, room.Committed);
            room.AllRead("Hello big worldxy", 3);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void A_batch_made_on_an_old_version_is_made_current_not_refused_and_sent_again_it_changes_nothing()
        {
            var room = new Room(Seed);

            // B leaves the wire. A types twice, and B types at the same spot without seeing it.
            room.Stall("B");
            room.Reads("A", "Hello big worldA");
            room.Reads("A", "Hello big worldAA");
            room.Reads("B", "Hello big worldB");
            room.Unstall("B");

            var lines = new[] { "A#1 1→2 Insert b@16 \"A\"", "A#2 2→3 Insert b@17 \"A\"", "B#1 1→4 Insert b@18 \"B\"" };
            Assert.Equal(lines, room.Committed);
            room.AllRead("Hello big worldAAB", 4);

            // The same batch again, as made on version 1.
            room.SendAgain("B");

            Assert.Equal(lines, room.Committed);
            room.AllRead("Hello big worldAAB", 4);
        }

        // PR #229 review: an Outgoing handler that threw (a dropped socket) left its batch in
        // flight with no answer to come, so the seat never sent again. The throw still reaches the
        // caller; the batch stays in flight and goes out again, same id, at the next send.
        // Fails if the next edit sends nothing, or if the two edits do not both commit.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_batch_whose_send_threw_goes_out_again_at_the_next_send()
        {
            var specs = Editor.Core.Specs.SpecTable.Standard();
            var authority = new Editor.Core.Sync.Authority(new Editor.Core.Model.Doc(), 0, specs);
            var seat = new Editor.Core.Sync.Session("A", "user-A", authority.Doc.Clone(), 0, specs);
            var sends = new System.Collections.Generic.List<string>();
            seat.Outgoing += batch =>
            {
                sends.Add(batch.Id);
                if (sends.Count == 1) throw new System.Exception("wire down");
                authority.Submit(batch);
            };
            authority.Acked += seat.Ack;

            Assert.Throws<System.Exception>(() => seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "a", 1));
            seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "ab", 2);

            Assert.Equal(new[] { "A#1", "A#1", "A#2" }, sends);
            Assert.Equal(2, authority.Version);
            Assert.Null(seat.InFlight);
        }

        // PR #229 review (TwoSeatTests.cs:69): the send that threw had already delivered its batch,
        // which the authority committed, but its ack was lost. The same id goes out again, the
        // authority answers it from its log without a second commit, and the next edit follows.
        // Fails if the retry takes a new id, either edit commits twice or not at all, or a batch
        // stays in flight.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_batch_committed_before_its_send_threw_goes_out_again_and_commits_once()
        {
            var specs = Editor.Core.Specs.SpecTable.Standard();
            var authority = new Editor.Core.Sync.Authority(new Editor.Core.Model.Doc(), 0, specs);
            var seat = new Editor.Core.Sync.Session("A", "user-A", authority.Doc.Clone(), 0, specs);
            var sends = new System.Collections.Generic.List<string>();
            var commits = new System.Collections.Generic.List<string>();
            var lost = false;
            seat.Outgoing += batch =>
            {
                sends.Add(batch.Id);
                authority.Submit(batch);
                if (sends.Count == 1) throw new System.Exception("wire down after the send");
            };
            authority.Committed += (batch, version) => commits.Add(batch.Id + "@" + version.ToString());
            authority.Acked += (id, version) =>
            {
                if (!lost)
                {
                    lost = true;
                    return;
                }

                seat.Ack(id, version);
            };

            Assert.Throws<System.Exception>(() => seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "a", 1));
            Assert.Equal("A#1", seat.InFlight);
            seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "ab", 2);

            Assert.Equal(new[] { "A#1", "A#1", "A#2" }, sends);
            Assert.Equal(new[] { "A#1@1", "A#2@2" }, commits);
            Assert.Equal(2, seat.Version);
            Assert.Null(seat.InFlight);
            Assert.Equal(Editor.Core.Formats.DocDump.Write(authority.Doc), Editor.Core.Formats.DocDump.Write(seat.Doc));
        }

        // PR #229 review (Session.cs): the send of A#1 delivers it, and its ack sends A#2 from inside
        // that handler; A#2's send throws. The outer send then failed too and kept A#1, no longer
        // in flight, as the batch to send again, so A#2 never went out again and the seat stalled.
        // Only the batch still in flight is kept. Fails if the next edit does not send A#2 again,
        // or a batch stays in flight.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_nested_send_that_threw_keeps_the_newer_batch_for_the_retry()
        {
            var specs = Editor.Core.Specs.SpecTable.Standard();
            var authority = new Editor.Core.Sync.Authority(new Editor.Core.Model.Doc(), 0, specs);
            var seat = new Editor.Core.Sync.Session("A", "user-A", authority.Doc.Clone(), 0, specs);
            var sends = new System.Collections.Generic.List<string>();
            seat.Outgoing += batch =>
            {
                sends.Add(batch.Id);
                if (sends.Count == 1) seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "ab", 2);
                if (sends.Count == 2) throw new System.Exception("wire down");
                authority.Submit(batch);
            };
            authority.Acked += seat.Ack;

            Assert.Throws<System.Exception>(() => seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "a", 1));
            Assert.Equal("A#2", seat.InFlight);
            seat.ReadBack(Editor.Core.Model.Doc.Body, 0, "abc", 3);

            Assert.Equal(new[] { "A#1", "A#2", "A#2", "A#3" }, sends);
            Assert.Equal(3, authority.Version);
            Assert.Null(seat.InFlight);
            Assert.Equal(Editor.Core.Formats.DocDump.Write(authority.Doc), Editor.Core.Formats.DocDump.Write(seat.Doc));
        }
    }
}
