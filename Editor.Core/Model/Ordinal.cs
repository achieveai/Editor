namespace Editor.Core.Model
{
    /// <summary>
    /// Strings by UTF-16 unit, the same on both runtimes. On .NET, string.IndexOf(string) goes by
    /// culture (a soft hyphen is passed over), and Trim takes U+0085 and U+00A0; a browser searches
    /// unit by unit, and its trim takes U+00A0 and U+FEFF. Core searches and trims with these, and
    /// compares with string.CompareOrdinal, which goes by unit on both.
    /// </summary>
    public static class Ordinal
    {
        /// <summary>True when <paramref name="find"/> starts at <paramref name="at"/>.</summary>
        public static bool At(string text, string find, int at)
        {
            if (at < 0 || at + find.Length > text.Length) return false;
            for (var i = 0; i < find.Length; i++)
            {
                if (text[at + i] != find[i]) return false;
            }

            return true;
        }

        /// <summary>Where <paramref name="find"/> first starts at or after <paramref name="from"/>; -1 when it does not.</summary>
        public static int IndexOf(string text, string find, int from)
        {
            for (var at = from; at + find.Length <= text.Length; at++)
            {
                var i = 0;
                while (i < find.Length && text[at + i] == find[i]) i++;
                if (i == find.Length) return at;
            }

            return -1;
        }

        /// <summary>
        /// The text without the U+0000 to U+0020 at its ends: what a URL parser strips, and HTML's
        /// and CSS's whitespace (all of it is in that range).
        /// </summary>
        public static string Trim(string text)
        {
            var from = 0;
            var to = text.Length;
            while (from < to && text[from] <= ' ') from++;
            while (to > from && text[to - 1] <= ' ') to--;
            return text.Substring(from, to - from);
        }
    }

    /// <summary>
    /// A text built piece by piece. On .NET each += copies the whole string, so a long text costs
    /// the square of its length (seconds for a 60 KB file on the silo); this keeps pieces of 256
    /// units or more and joins them in pairs, so each unit is copied about log2(pieces) times.
    /// Browsers join strings without the copy.
    /// </summary>
    public sealed class Chunks
    {
        private readonly System.Collections.Generic.List<string> pieces = new System.Collections.Generic.List<string>();
        private string part = "";

        public string Text
        {
            get
            {
                if (this.part.Length > 0) this.pieces.Add(this.part);
                this.part = "";
                var parts = this.pieces;
                while (parts.Count > 1)
                {
                    var pairs = new System.Collections.Generic.List<string>();
                    for (var i = 0; i < parts.Count; i += 2) pairs.Add(i + 1 < parts.Count ? parts[i] + parts[i + 1] : parts[i]);
                    parts = pairs;
                }

                var text = parts.Count == 0 ? "" : parts[0];
                this.pieces.Clear();
                if (text.Length > 0) this.pieces.Add(text);
                return text;
            }
        }

        public void Add(string text) { this.part += text; if (this.part.Length < 256) return; this.pieces.Add(this.part); this.part = ""; }

        public void Clear() { this.pieces.Clear(); this.part = ""; }
    }
}
