namespace Editor.Core.Sync
{
    using Editor.Core.Model;
    using Editor.Core.Ops;

    /// <summary>Where a batch came from.</summary>
    public static class Origins
    {
        public const string Typed = "typed";
        public const string Command = "command";
        public const string Undo = "undo";
        public const string Redo = "redo";
        public const string Edit = "edit";
    }

    /// <summary>
    /// The ops of one edit, as a seat sends them: made on <see cref="BaseVersion"/>, by a seat and
    /// the user behind it, with the selection before and after.
    /// </summary>
    public sealed class Batch
    {
        public readonly string Id;
        public readonly string Seat;
        public readonly string User;
        public readonly int BaseVersion;
        public readonly Op[] Ops;
        public readonly Sel SelBefore;
        public readonly Sel SelAfter;
        public readonly string Origin;

        public Batch(string id, string seat, string user, int baseVersion, Op[] ops, Sel selBefore, Sel selAfter, string origin)
        {
            this.Id = id;
            this.Seat = seat;
            this.User = user;
            this.BaseVersion = baseVersion;
            this.Ops = ops;
            this.SelBefore = selBefore;
            this.SelAfter = selAfter;
            this.Origin = origin;
        }

        /// <summary>The same batch with its ops made current. It still names the version it was made on.</summary>
        public Batch With(Op[] ops)
        {
            return new Batch(this.Id, this.Seat, this.User, this.BaseVersion, ops, this.SelBefore, this.SelAfter, this.Origin);
        }
    }
}
