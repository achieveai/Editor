namespace Editor.Demo
{
    using System;
    using System.Collections.Generic;
    using System.Web;
    using Editor.Core.Sync;
    using Sunlight.Framework;

    /// <summary>
    /// Carries messages between the seats and the authority. Each seat has a queue each way. A
    /// message is handed over after <see cref="Delay"/>, in the order it was sent, and never
    /// while its seat is offline. The page log shows document text; the server log gets shapes
    /// only (seat, batch id, version, op kinds and lengths), never typed text.
    /// </summary>
    internal sealed class Wire
    {
        /// <summary>How long a message takes, each way, in milliseconds. 0 hands it over at once.</summary>
        public int Delay;

        private static readonly NamedLogger Log = Logger.ForCategory("Editor");

        private readonly Authority authority;
        private readonly OpsLog page;
        private readonly Action moved;
        private readonly List<Link> links = new List<Link>();
        private readonly Action<Batch, int> committed;
        private readonly Action<string, int> acked;

        /// <param name="moved">Called after each message is queued or handed over: a readout may have changed.</param>
        public Wire(Authority authority, OpsLog page, Action moved)
        {
            this.authority = authority;
            this.page = page;
            this.moved = moved;
            this.committed = this.OnCommitted;
            this.acked = this.OnAcked;
            authority.Committed += this.committed;
            authority.Acked += this.acked;
        }

        public Link Join(Session session)
        {
            var link = new Link(session, this);
            session.Outgoing += link.Send;
            this.links.Add(link);
            return link;
        }

        /// <summary>Stops carrying. Messages still on the way are dropped.</summary>
        public void Close()
        {
            this.authority.Committed -= this.committed;
            this.authority.Acked -= this.acked;
            for (var i = 0; i < this.links.Count; i++) this.links[i].Session.Outgoing -= this.links[i].Send;
            this.links.Clear();
        }

        /// <summary>Takes a seat off the wire or puts it back. Offline, its messages wait, both ways.</summary>
        public void SetOffline(Link link, bool offline)
        {
            link.Offline = offline;
            var state = offline ? "offline" : "online";
            Log.Info("Editor wire", new[] { "seat", link.Session.Seat, "state", state, "up", link.Up.Count.ToString(), "down", link.Down.Count.ToString() });
            this.page.Add(link.Session.Seat, state, "up " + link.Up.Count.ToString() + ", down " + link.Down.Count.ToString() + " waiting on the wire");
            this.Pump();
            this.moved();
        }

        private void Submit(Link link, Batch batch)
        {
            link.InFlight = batch.Id;
            Log.Info("Editor submit", Fields(batch, "base", batch.BaseVersion));
            this.page.Add(batch.Seat, "submit", batch.Id + " | base " + batch.BaseVersion.ToString() + " | " + batch.Ops.Length.ToString() + " op(s)");
            this.Post(link.Up, () => this.authority.Submit(batch));
        }

        private void OnCommitted(Batch batch, int version)
        {
            Log.Info("Editor commit", Fields(batch, "version", version));
            this.page.AddCommit(batch, version);
            for (var i = 0; i < this.links.Count; i++)
            {
                if (this.links[i].Session.Seat != batch.Seat) this.Deliver(this.links[i], batch, version);
            }
        }

        private void OnAcked(string batchId, int version)
        {
            var link = this.Sender(batchId);
            link.InFlight = null;
            this.Post(link.Down, () =>
            {
                Log.Info("Editor ack", new[] { "seat", link.Session.Seat, "batch", batchId, "version", version.ToString() });
                link.Session.Ack(batchId, version);
            });
        }

        // A method of its own, so each message closes over its own seat.
        private void Deliver(Link link, Batch batch, int version)
        {
            this.Post(link.Down, () =>
            {
                Log.Info("Editor deliver", new[] { "seat", link.Session.Seat, "batch", batch.Id, "version", version.ToString() });
                link.Session.Receive(batch, version);
            });
        }

        private Link Sender(string batchId)
        {
            for (var i = 0; i < this.links.Count; i++)
            {
                if (this.links[i].InFlight == batchId) return this.links[i];
            }

            throw new ArgumentException("No seat has batch " + batchId + " in flight.");
        }

        // A message joins the end of its queue and is due once the delay has passed.
        private void Post(List<Parcel> queue, Action deliver)
        {
            var parcel = new Parcel(deliver);
            queue.Add(parcel);
            if (this.Delay == 0) this.Arrive(parcel);
            else Globals.SetTimeout(() => this.Arrive(parcel), this.Delay);

            this.moved();
        }

        private void Arrive(Parcel parcel)
        {
            parcel.Due = true;
            this.Pump();
        }

        // Hands over every message that is due, from the front of each queue: one that is not
        // due yet, or an offline seat, holds back the ones behind it.
        private void Pump()
        {
            for (var i = 0; i < this.links.Count; i++)
            {
                this.Drain(this.links[i], this.links[i].Up);
                this.Drain(this.links[i], this.links[i].Down);
            }
        }

        private void Drain(Link link, List<Parcel> queue)
        {
            while (!link.Offline && queue.Count > 0 && queue[0].Due)
            {
                var parcel = queue[0];
                queue.RemoveAt(0);
                parcel.Deliver();
                this.moved();
            }
        }

        // What a batch looks like without its text: "Insert:1,Set:1" is one item inserted, one item set.
        private static string[] Fields(Batch batch, string name, int number)
        {
            var shape = "";
            for (var i = 0; i < batch.Ops.Length; i++)
            {
                shape += (i == 0 ? "" : ",") + batch.Ops[i].Kind + ":" + (batch.Ops[i].To - batch.Ops[i].From).ToString();
            }

            return new[] { "seat", batch.Seat, "batch", batch.Id, name, number.ToString(), "ops", shape };
        }

        /// <summary>One seat's end of the wire: its switch, and the messages on their way up to the authority and down from it.</summary>
        internal sealed class Link
        {
            public readonly Session Session;
            public readonly Action<Batch> Send;
            public readonly List<Parcel> Up = new List<Parcel>();
            public readonly List<Parcel> Down = new List<Parcel>();
            public bool Offline;

            /// <summary>The batch the authority has not committed yet. It tells which seat an ack is for.</summary>
            public string InFlight;

            public Link(Session session, Wire wire)
            {
                this.Session = session;
                this.Send = batch => wire.Submit(this, batch);
            }
        }

        internal sealed class Parcel
        {
            public readonly Action Deliver;
            public bool Due;

            public Parcel(Action deliver)
            {
                this.Deliver = deliver;
            }
        }
    }
}
