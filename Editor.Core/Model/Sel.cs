namespace Editor.Core.Model
{
    /// <summary>One range in one flow, from the anchor to the head. A caret has both at one place.</summary>
    public sealed class Sel
    {
        public readonly Pos Anchor;
        public readonly Pos Head;

        public Sel(Pos anchor, Pos head)
        {
            this.Anchor = anchor;
            this.Head = head;
        }

        public string Path { get { return this.Head.Path; } }

        /// <summary>Where the range starts in the flow, whichever way it was made.</summary>
        public int From { get { return this.Anchor.Offset < this.Head.Offset ? this.Anchor.Offset : this.Head.Offset; } }

        /// <summary>Where the range ends in the flow.</summary>
        public int To { get { return this.Anchor.Offset < this.Head.Offset ? this.Head.Offset : this.Anchor.Offset; } }

        /// <summary>A caret that stays put when another seat inserts exactly on it.</summary>
        public static Sel Caret(string path, int offset)
        {
            var at = new Pos(path, offset, Bias.Before);
            return new Sel(at, at);
        }

        /// <summary>True when both name the same two places.</summary>
        public bool SameAs(Sel other)
        {
            return this.Path == other.Path && this.Anchor.Offset == other.Anchor.Offset && this.Head.Offset == other.Head.Offset;
        }
    }
}
