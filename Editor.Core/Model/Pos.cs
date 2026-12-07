namespace Editor.Core.Model
{
    /// <summary>The item a position stays with when new items land exactly on it.</summary>
    public enum Bias
    {
        Before,
        After,
    }

    /// <summary>
    /// A place between two items of one flow. The offset counts every item, hidden ones too.
    /// </summary>
    public sealed class Pos
    {
        public readonly string Path;
        public readonly int Offset;
        public readonly Bias Bias;

        public Pos(string path, int offset, Bias bias)
        {
            this.Path = path;
            this.Offset = offset;
            this.Bias = bias;
        }
    }
}
