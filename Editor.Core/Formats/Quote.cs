namespace Editor.Core.Formats
{
    using System.Collections.Generic;
    using Editor.Core.Model;

    /// <summary>
    /// Finds a quote in text unit by unit (UTF-16), never by culture (<see cref="Ordinal.IndexOf"/>):
    /// .NET's string.IndexOf(string) passes over a soft hyphen, and a browser's does not.
    /// </summary>
    public static class Quote
    {
        /// <summary>Every place a non-empty <paramref name="find"/> starts, overlapping ones too: "aa" is twice in "aaa".</summary>
        public static List<int> Matches(string text, string find)
        {
            var found = new List<int>();
            for (var at = Ordinal.IndexOf(text, find, 0); at >= 0; at = Ordinal.IndexOf(text, find, at + 1)) found.Add(at);
            return found;
        }

        /// <summary>
        /// The length of the longest start of <paramref name="find"/> that the text holds, or of
        /// its longest end when <paramref name="end"/> is true. A binary search on the length:
        /// when the text holds a start of find, it holds every shorter start too.
        /// </summary>
        public static int Longest(string text, string find, bool end)
        {
            var lo = 0;
            var hi = find.Length;
            while (lo < hi)
            {
                var length = (lo + hi + 1) >> 1;
                var part = end ? find.Substring(find.Length - length) : find.Substring(0, length);
                if (Ordinal.IndexOf(text, part, 0) >= 0) lo = length;
                else hi = length - 1;
            }

            return lo;
        }
    }
}
