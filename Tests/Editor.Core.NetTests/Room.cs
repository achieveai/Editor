namespace Editor.Core.NetTests
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;
    using Xunit;

    // Seats A and B and an authority, joined as on the demo page. It records each committed
    // batch as its ops-log line. A stalled seat's wire keeps what the seat sends and what is
    // sent to it, in order, until it is unstalled: a slow wire, or a seat that is offline. Not
    // to be mixed up with Session.Hold, where the wire runs and the seat keeps others' ops.
    internal sealed class Room
    {
        public readonly List<string> Committed = new List<string>();

        private readonly SpecTable specs;
        private readonly Dictionary<string, Seat> seats = new Dictionary<string, Seat>();
        private readonly Authority authority;

        // more: ops of the seed batch after its text, such as a Set that makes "big" bold. A
        // "\n" in the seed starts a paragraph, as on the demo page.
        public Room(string seed, params Op[] more)
            : this(SpecTable.Standard(), seed, more)
        {
        }

        // specs: the rows every seat and the authority read, such as the standard ones and a test-only row.
        public Room(SpecTable specs, string seed, params Op[] more)
        {
            this.specs = specs;
            var caret = Sel.Caret(Doc.Body, 1);
            var items = Item.Chars(seed, Props.Empty);
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i].Text == "\n") items[i] = Item.OfBreak(Props.Empty);
            }

            var ops = new List<Op> { new InsertOp(Doc.Body, 1, items) };
            ops.AddRange(more);
            this.authority = new Authority(new Doc(), 0, this.specs);
            this.authority.Submit(new Batch("seed#1", "seed", "seed", 0, ops.ToArray(), caret, caret, "seed"));

            foreach (var name in new[] { "A", "B" })
            {
                var seat = new Seat(new Session(name, "user-" + name, this.authority.Doc.Clone(), this.authority.Version, this.specs));
                seat.Session.Outgoing += batch => this.Send(seat, batch);
                this.seats.Add(name, seat);
            }

            this.authority.Committed += (batch, version) =>
            {
                var ops = new List<string>();
                foreach (var op in batch.Ops) ops.Add(op.Describe());
                this.Committed.Add(batch.Id + " " + batch.BaseVersion + "→" + version + " " + string.Join("; ", ops));

                foreach (var seat in this.seats.Values)
                {
                    if (seat.Session.Seat != batch.Seat) Deliver(seat, () => seat.Session.Receive(batch, version));
                }
            };
            this.authority.Acked += (id, version) =>
            {
                var seat = this.seats[id.Substring(0, id.IndexOf('#'))];
                Deliver(seat, () => seat.Session.Ack(id, version));
            };
        }

        /// <summary>The seat's session, to run a command on it or to read its selection.</summary>
        public Session At(string name)
        {
            return this.seats[name].Session;
        }

        /// <summary>
        /// A third seat, such as C, that joins now with the authority's document, as a new tab does:
        /// from its snapshot (DocDump.Write, then DocJson.Read).
        /// </summary>
        public Session Join(string name)
        {
            var snapshot = DocJson.Read(DocDump.Write(this.authority.Doc));
            var seat = new Seat(new Session(name, "user-" + name, snapshot, this.authority.Version, this.specs));
            seat.Session.Outgoing += batch => this.Send(seat, batch);
            this.seats.Add(name, seat);
            return seat.Session;
        }

        /// <summary>The last batch the seat sent, stalled or not.</summary>
        public Batch Sent(string name)
        {
            return this.seats[name].Sent;
        }

        public void Stall(string name)
        {
            this.seats[name].Stalled = true;
        }

        // What was sent to the seat arrives first, then what it sent leaves.
        public void Unstall(string name)
        {
            var seat = this.seats[name];
            seat.Stalled = false;
            foreach (var arrive in seat.Down) arrive();
            seat.Down.Clear();
            foreach (var batch in seat.Up) this.authority.Submit(batch);
            seat.Up.Clear();
        }

        // The seat's first paragraph now reads this, with the caret at its end.
        public void Reads(string name, string text)
        {
            this.Reads(name, text, text.Length);
        }

        // The seat's first paragraph now reads this, with the caret this many characters into it.
        public void Reads(string name, string text, int caret)
        {
            this.At(name).ReadBack(Doc.Body, 0, text, caret);
        }

        // The seat's user puts the selection here. A caret when both are the same.
        public void Selects(string name, int from, int to)
        {
            this.At(name).Select(new Sel(new Pos(Doc.Body, from, Bias.Before), new Pos(Doc.Body, to, Bias.Before)));
        }

        public void SendAgain(string name)
        {
            this.authority.Submit(this.seats[name].Sent);
        }

        // Both seats and the authority hold the same document at this version, and no seat waits
        // for an answer. The text is every paragraph, with a ¶ between two.
        public void AllRead(string text, int version)
        {
            var truth = DocDump.Write(this.authority.Doc);
            Assert.Equal(text, this.Text(this.authority.Doc));
            Assert.Equal(version, this.authority.Version);
            foreach (var seat in this.seats.Values)
            {
                Assert.Equal(truth, DocDump.Write(seat.Session.Doc));
                Assert.Equal(version, seat.Session.Version);
                Assert.Null(seat.Session.InFlight);
            }
        }

        // The text that shows struck, in the authority's document. AllRead says the seats hold the same.
        public string Struck()
        {
            var text = "";
            foreach (var item in this.authority.Doc.Open(Doc.Body).Items)
            {
                if (this.specs.IsStruck(item.Props)) text += item.Text;
            }

            return text;
        }

        // The text that shows bold, in the authority's document.
        public string Bold()
        {
            var text = "";
            foreach (var item in this.authority.Doc.Open(Doc.Body).Items)
            {
                if (ParaText.IsText(item, this.specs) && item.Props.Get(SpecTable.Bold) != null) text += item.Text;
            }

            return text;
        }

        // Each object of the authority's body as "id state text": live, struck or hidden, then the
        // first paragraph of the flow it owns ("-" for none): "A.1 struck note!". Opens no flow.
        public string Notes()
        {
            var doc = this.authority.Doc;
            var notes = new List<string>();
            foreach (var item in doc.Open(Doc.Body).Items)
            {
                if (item.Kind != ItemKind.Object) continue;
                var state = this.specs.IsStruck(item.Props) ? "struck" : this.specs.IsHidden(item.Props) ? "hidden" : "live";
                var owned = doc.Flows.Find(f => f.Path == Doc.Body + "/" + item.Id);
                notes.Add(item.Id + " " + state + " " + (owned == null ? "-" : ParaText.Text(owned, 0, this.specs)));
            }

            return string.Join("; ", notes);
        }

        // Runs of one property over the authority's body after the first break, as "from..to value",
        // "-" for none: "1..7 -; 7..10 blue; 10..16 -".
        public string Runs(string key)
        {
            var items = this.authority.Doc.Open(Doc.Body).Items;
            var runs = new List<string>();
            var start = 1;
            for (var i = 1; i <= items.Count; i++)
            {
                if (i < items.Count && items[i].Props.Get(key) == items[start].Props.Get(key)) continue;
                runs.Add(start.ToString() + ".." + i.ToString() + " " + (items[start].Props.Get(key) ?? "-"));
                start = i;
            }

            return string.Join("; ", runs);
        }

        // A paragraph property of each paragraph of the authority's body, "-" for none, as
        // "bullet; -". The line ahead of a hidden first break has its shape on that break, the
        // flow's first break.
        public string Shapes(string key)
        {
            var flow = this.authority.Doc.Open(Doc.Body);
            var first = flow.Items.FindIndex(item => item.Kind == ItemKind.Break);
            var shapes = new List<string>();
            foreach (var start in ParaText.Starts(flow, this.specs)) shapes.Add(flow.Items[start < 0 ? first : start].Props.Get(key) ?? "-");
            return string.Join("; ", shapes);
        }

        // The characters that show: ParaText.Text counts a note as U+FFFC (slice 5), which Notes reads instead.
        private string Text(Doc doc)
        {
            var flow = doc.Open(Doc.Body);
            var paragraphs = new List<string>();
            foreach (var start in ParaText.Starts(flow, this.specs)) paragraphs.Add(ParaText.Text(flow, start, this.specs).Replace(ParaText.Island, ""));
            return string.Join("¶", paragraphs);
        }

        private void Send(Seat seat, Batch batch)
        {
            seat.Sent = batch;
            if (seat.Stalled) seat.Up.Add(batch);
            else this.authority.Submit(batch);
        }

        private static void Deliver(Seat seat, Action arrive)
        {
            if (seat.Stalled) seat.Down.Add(arrive);
            else arrive();
        }

        private sealed class Seat
        {
            public readonly Session Session;
            public readonly List<Batch> Up = new List<Batch>();
            public readonly List<Action> Down = new List<Action>();
            public bool Stalled;
            public Batch Sent;

            public Seat(Session session)
            {
                this.Session = session;
            }
        }
    }
}
