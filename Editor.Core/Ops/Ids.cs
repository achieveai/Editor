namespace Editor.Core.Ops
{
    using System;

    /// <summary>Hands out ids no other seat can make: the seat's name, a dot, and a count.</summary>
    public sealed class Ids
    {
        /// <summary>
        /// The highest count: nine digits, the most a seat that restores a dump reads back as an id
        /// it made (Session.Highest). Past it Next throws, so no id is made twice, and counts
        /// the throw in <see cref="Refused"/>.
        /// </summary>
        public const int Max = 999999999;

        private readonly string seat;
        private int last;

        public Ids(string seat)
            : this(seat, 0)
        {
        }

        /// <summary>Ids that go on past <paramref name="last"/>: a seat opened on a document that holds ids of its own.</summary>
        public Ids(string seat, int last)
        {
            this.seat = seat;
            this.last = last;
        }

        /// <summary>
        /// How many times Next was asked past <see cref="Max"/>. A caller that sees it grow while it
        /// plans an action knows the throw was running out of ids, and refuses the action (Session.Run).
        /// </summary>
        public int Refused { get; private set; }

        public string Next()
        {
            if (this.last >= Max)
            {
                this.Refused++;
                throw new NotSupportedException("Seat " + this.seat + " has no ids left: its count is at " + Max.ToString() + ".");
            }

            this.last++;
            // ToString, not a bare number: NScript boxes a number joined to a string, and the box
            // prints as a number only while some code in the bundle calls int.ToString().
            return this.seat + "." + this.last.ToString();
        }
    }
}
