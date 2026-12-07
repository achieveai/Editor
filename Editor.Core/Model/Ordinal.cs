namespace Editor.Core.Model
{
    /// <summary>
    /// Strings by UTF-16 unit, the same on both runtimes. On .NET, string.Compare and
    /// string.IndexOf(string) go by culture (a soft hyphen is passed over), and Trim takes U+0085
    /// and U+00A0; a browser compares and searches unit by unit, and its trim takes U+00A0 and
    /// U+FEFF. Core compares, searches and trims with these.
    /// </summary>
    public static class Ordinal
    {
        public static int Compare(string a, string b)
        {
            var shared = a.Length < b.Length ? a.Length : b.Length;
            for (var i = 0; i < shared; i++)
            {
                var d = a[i] - b[i];
                if (d != 0) return d;
            }

            return a.Length - b.Length;
        }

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
    /// the square of its length (seconds for a 60 KB file on the silo); this copies it once per
    /// 256 units. Browsers join strings without the copy.
    /// </summary>
    public sealed class Chunks
    {
        private string done = "";
        private string part = "";

        public string Text { get { return this.done + this.part; } }

        public void Add(string text) { this.part += text; if (this.part.Length < 256) return; this.done += this.part; this.part = ""; }
    }
}
