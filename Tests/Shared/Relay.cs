namespace Editor.Tests.Shared
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Sync;

    /// <summary>
    /// Seats and an authority on a pretend wire: a queue each way per seat. The caller hands
    /// over one message at a time, in any order, so a batch can be late and what is sent to a
    /// seat can wait on the wire. Seats A and B are two seats of one user. Every batch crosses the
    /// wire as JSON both ways (DocDump.WriteBatch, DocJson.ReadBatch), as it does between a tab and the server.
    /// </summary>
    public sealed class Relay
    {
        public readonly SpecTable Specs = SpecTable.Standard();
        public readonly Authority Authority;
        public readonly List<Session> Seats = new List<Session>();

        private readonly List<List<Action>> up = new List<List<Action>>();
        private readonly List<List<Action>> down = new List<List<Action>>();

        /// <param name="seed">The text every seat starts with, a line feed as a paragraph break. Empty for an empty document.</param>
        /// <param name="seats">How many seats, up to four.</param>
        public Relay(string seed, int seats)
        {
            this.Authority = new Authority(new Doc(), 0, this.Specs);
            if (seed.Length > 0)
            {
                var caret = Sel.Caret(Doc.Body, 1);
                this.Authority.Submit(new Batch(
                    "seed#1", "seed", "seed", 0, new Op[] { new InsertOp(Doc.Body, 1, Items(seed)) }, caret, caret, "seed"));
            }

            for (var i = 0; i < seats; i++) this.Join(i);
            this.Authority.Committed += this.OnCommitted;
            this.Authority.Acked += this.OnAcked;
        }

        // The seed as items: a line feed is a break, any other character itself.
        private static Item[] Items(string seed)
        {
            var items = new Item[seed.Length];
            for (var i = 0; i < seed.Length; i++)
            {
                var unit = seed.Substring(i, 1);
                items[i] = unit == "\n" ? Item.OfBreak(Props.Empty) : Item.OfChar(unit, Props.Empty);
            }

            return items;
        }

        /// <summary>Hands the authority the seat's oldest batch on the wire. False when there is none.</summary>
        public bool StepUp(int seat)
        {
            return Step(this.up[seat]);
        }

        /// <summary>Hands the seat the oldest message on its way down to it. False when there is none.</summary>
        public bool StepDown(int seat)
        {
            return Step(this.down[seat]);
        }

        /// <summary>Hands over everything, until no queue holds a message.</summary>
        public void Drain()
        {
            var moved = true;
            while (moved)
            {
                moved = false;
                for (var i = 0; i < this.Seats.Count; i++)
                {
                    if (this.StepUp(i)) moved = true;
                    if (this.StepDown(i)) moved = true;
                }
            }
        }

        /// <summary>
        /// Null when every seat holds the authority's document, compared as dump strings, at
        /// its version, with nothing left to send. Else what differs.
        /// </summary>
        public string Verdict()
        {
            var truth = DocDump.Write(this.Authority.Doc);
            for (var i = 0; i < this.Seats.Count; i++)
            {
                var seat = this.Seats[i];
                if (DocDump.Write(seat.Doc) != truth) return "seat " + seat.Seat + " differs from the authority";
                if (seat.InFlight != null || seat.Waiting != 0 || seat.Version != this.Authority.Version) return "seat " + seat.Seat + " has not caught up";
            }

            return null;
        }

        // A method of its own, like Deliver and Ack below, so each message closes over its own seat.
        private void Join(int index)
        {
            var seat = new Session("ABCD".Substring(index, 1), "user-" + (index < 2 ? 0 : index).ToString(),this.Authority.Doc.Clone(), this.Authority.Version, this.Specs);
            var queue = new List<Action>();
            this.Seats.Add(seat);
            this.up.Add(queue);
            this.down.Add(new List<Action>());
            seat.Outgoing += batch => queue.Add(() => this.Authority.Submit(OnWire(batch)));
        }

        private void OnCommitted(Batch batch, int version)
        {
            for (var i = 0; i < this.Seats.Count; i++)
            {
                if (this.Seats[i].Seat != batch.Seat) this.Deliver(i, batch, version);
            }
        }

        private void OnAcked(string id, int version)
        {
            var sender = id.Substring(0, id.IndexOf("#"));
            for (var i = 0; i < this.Seats.Count; i++)
            {
                if (this.Seats[i].Seat == sender) this.Ack(i, id, version);
            }
        }

        private void Deliver(int index, Batch batch, int version)
        {
            var seat = this.Seats[index];
            this.down[index].Add(() => seat.Receive(OnWire(batch), version));
        }

        private void Ack(int index, string id, int version)
        {
            var seat = this.Seats[index];
            this.down[index].Add(() => seat.Ack(id, version));
        }

        // The batch as the other end reads it. Its JSON must read back as itself: written again, it is the same text.
        private static Batch OnWire(Batch batch)
        {
            var sent = DocDump.WriteBatch(batch);
            var read = DocJson.ReadBatch(sent);
            if (DocDump.WriteBatch(read) != sent) throw new Exception("Batch " + batch.Id + " does not cross the wire as itself.");
            return read;
        }

        private static bool Step(List<Action> queue)
        {
            if (queue.Count == 0) return false;

            var next = queue[0];
            queue.RemoveAt(0);
            next();
            return true;
        }
    }
}
