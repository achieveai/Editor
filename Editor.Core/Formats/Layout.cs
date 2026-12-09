namespace Editor.Core.Formats
{
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// A save writes the file's own bytes back for every block nobody changed. A
    /// block's slice runs from where <see cref="Markdown.Read"/> starts it to where the next one
    /// starts, so it carries its trailing line feeds; blocks line up by what they read as.
    /// </summary>
    public static class Layout
    {
        /// <summary>The most characters a text <see cref="Save"/> lays out has: the product's 256 KiB file limit, as a character is at least a byte.</summary>
        public const int MaxChars = 262144;

        /// <summary>The most lines a text <see cref="Save"/> lays out has, counted as the product counts them: its 5,000-line file limit. A block is at least a line.</summary>
        public const int MaxLines = 5000;

        /// <summary>
        /// The text a save writes for <paramref name="doc"/>: the editor's own Markdown (now), in the
        /// layout of <paramref name="onDisk"/>, the file's text as last confirmed on disk.
        /// A block that reads as an old one, in order (the longest common run), is that old slice byte
        /// for byte. A changed or new block is its text in now and the line feeds of
        /// the old block it replaces in its gap, else of the kept block before it, else a blank line.
        /// Each block keeps its own line endings, CR LF or LF: a changed one takes those of the
        /// block it replaces or follows, and the file's ending stays. The result must read as now does,
        /// item for item; at the first block that does not, that block gets a blank line after it,
        /// and when that is not enough the save is refused (null): a save never rewrites a block
        /// nobody edited. On null the caller writes nothing, says why, and
        /// keeps the users' text for recovery.
        /// Bounded (PR #229 review: the match below takes time and memory as old blocks times new
        /// ones): a file over <see cref="MaxChars"/> characters or <see cref="MaxLines"/> lines is
        /// refused (null), and the editor's Markdown over either is returned as it is, with no layout
        /// kept, as no file may hold it: the product's size check (256 KiB, 5,000 lines) refuses
        /// text that long, and a file within it is never over them.
        /// </summary>
        public static string Save(string onDisk, Doc doc, SpecTable specs)
        {
            int passes;
            return Save(onDisk, doc, specs, out passes);
        }

        /// <summary>As <see cref="Save(string, Doc, SpecTable)"/>; <paramref name="passes"/> is how many times it read the whole result back to check it.</summary>
        internal static string Save(string onDisk, Doc doc, SpecTable specs, out int passes)
        {
            passes = 0;
            var now = Markdown.Write(doc.Open(Doc.Body), specs, doc).Text;
            if (Over(onDisk)) return null;
            if (Over(now)) return now;
            var disk = onDisk.Replace("\r\n", "\n");
            var olds = new List<string>();
            var was = new List<string>();
            var news = new List<string>();
            var keys = new List<string>();
            Blocks(disk, olds, was);
            Blocks(now, news, keys);
            var match = Match(was, keys);

            // Each old block's own bytes: at[k] is where the k-th character of disk is in onDisk.
            var at = new List<int>();
            for (var r = 0; r <= onDisk.Length; r++) if (r == onDisk.Length || onDisk[r] != '\r' || r + 1 == onDisk.Length || onDisk[r + 1] != '\n') at.Add(r);
            var raws = new List<string>();
            for (int i = olds.Count - 1, e = disk.Length; i >= 0; e -= olds[i--].Length) raws.Insert(0, onDisk.Substring(at[e - olds[i].Length], at[e] - at[e - olds[i].Length]));

            // A new empty paragraph is layout, not a "<br>" line; one the file had stays.
            for (var j = news.Count - 1; j >= 0; j--) if (match[j] < 0 && Trimmed(news[j]) == Markdown.EmptyBlock) { news.RemoveAt(j); keys.RemoveAt(j); match.RemoveAt(j); }
            var pieces = new List<string>();
            var sources = new List<int>();
            for (var j = 0; j < news.Count; j++)
            {
                var gap = j;
                while (gap > 0 && match[gap - 1] < 0) gap--;
                var before = gap > 0 ? match[gap - 1] : -1;
                var next = j;
                while (next < news.Count && match[next] < 0) next++;
                var replaced = before + 1 + j - gap;
                sources.Add(match[j] >= 0 ? match[j] : replaced < (next < news.Count ? match[next] : olds.Count) ? replaced : before);
                pieces.Add(match[j] >= 0 ? olds[match[j]] : Trimmed(news[j]) + (sources[j] >= 0 ? Feeds(olds[sources[j]]) : "\n\n"));

                // The file's last block, when a new block comes after it, ends in one blank line, not
                // the file's ending, which stays at the end.
                if (j + 1 < news.Count && (match[j] < 0 ? replaced : match[j]) == olds.Count - 1) pieces[j] = Trimmed(pieces[j]) + "\n\n";
            }

            // A new block ending in one line feed that, joined by it, reads as one block with the next
            // (a soft wrap) gets a blank line now, as the read-back check below would give it: that check gives one block a
            // pass and re-reads the whole text each time, so new paragraphs after a file's last
            // block, which take its one line feed, made a save quadratic (PR #229 review).
            for (var j = 0; j + 1 < pieces.Count; j++)
            {
                var feeds = Feeds(pieces[j]);
                var first = Ordinal.IndexOf(feeds, "\n", 0);
                if (match[j] >= 0 || first < 0 || Ordinal.IndexOf(feeds, "\n", first + 1) >= 0) continue;
                var pair = new List<string>();
                Blocks(Trimmed(pieces[j]) + feeds + Trimmed(pieces[j + 1]) + "\n", new List<string>(), pair);
                if (pair.Count < 2) pieces[j] = Trimmed(pieces[j]) + "\n\n";
            }

            var widened = new List<int>();
            while (true)
            {
                // In the old blocks' own bytes and line endings; the check reads it with LF only, as disk.
                var text = "";
                for (var j = 0; j < pieces.Count; j++) text += (sources[j] < 0 ? pieces[j] : Raw(pieces[j], olds[sources[j]], raws[sources[j]])) + (j + 1 < pieces.Count && Feeds(pieces[j]).Length == 0 ? "\n\n" : "");
                text = Trimmed(text) + Feeds(onDisk);
                var back = new List<string>();
                passes++;
                Blocks(text.Replace("\r\n", "\n"), new List<string>(), back);
                var first = 0;
                while (first < back.Count && first < keys.Count && back[first] == keys[first]) first++;
                if ((first == back.Count && first == keys.Count) || pieces.Count == 0) return text;
                if (first >= pieces.Count || widened.IndexOf(first) >= 0) return null;

                // A kept block whose neighbours changed what it reads as (a "2." no longer after a
                // "1.") is first written as the editor has it; then it gets a blank line after it.
                var fresh = match[first] >= 0 && widened.IndexOf(-1 - first) < 0;
                widened.Add(fresh ? -1 - first : first);
                pieces[first] = fresh ? Trimmed(news[first]) + Feeds(pieces[first]) : Trimmed(pieces[first]) + "\n\n";
            }
        }

        /// <summary>
        /// True for a text over <see cref="MaxChars"/> characters or <see cref="MaxLines"/> lines (its
        /// line feeds, and one more when it does not end in one): <see cref="Save"/> refuses such a
        /// file (null), as it does a layout that cannot hold the edit, and keeps no layout for such a
        /// result. A caller tells the two refusals apart with it.
        /// </summary>
        public static bool Over(string text)
        {
            if (text.Length > MaxChars) return true;
            var lines = text.Length > 0 && text[text.Length - 1] != '\n' ? 1 : 0;
            for (var i = 0; i < text.Length && lines <= MaxLines; i++) if (text[i] == '\n') lines++;
            return lines > MaxLines;
        }

        // What an item reads as: its kind, text, type and props.
        private static string Key(Item item)
        {
            var key = item.Kind == ItemKind.Break ? "\n" : item.Kind == ItemKind.Char ? item.Text : "￼" + item.Type + "\u0001" + item.Text + "\u0001";
            for (var p = 0; p < item.Props.Count; p++) key += "\u0002" + item.Props.KeyAt(p) + "=" + item.Props.ValueAt(p);
            return key + "\u0003";
        }

        // Each block of text: its slice, and what it reads as (its items, props too).
        private static void Blocks(string text, List<string> slices, List<string> keys)
        {
            var read = Markdown.ReadFile(text);
            for (var i = 0; i < read.Items.Count; i++) if (read.Items[i].Kind == ItemKind.Break) keys.Add(Key(read.Items[i])); else keys[keys.Count - 1] += Key(read.Items[i]);
            for (var b = 0; b < read.BlockAt.Count; b++) slices.Add(text.Substring(read.BlockAt[b], (b + 1 < read.BlockAt.Count ? read.BlockAt[b + 1] : text.Length) - read.BlockAt[b]));
        }

        // For each new key, the old one it keeps, or -1: the longest common run of the two lists.
        private static List<int> Match(List<string> olds, List<string> news)
        {
            var match = new List<int>();
            for (var j = 0; j < news.Count; j++) match.Add(-1);

            // lengths[i, j]: the longest common run of olds[i ..] and news[j ..].
            var n = olds.Count;
            var m = news.Count;
            var lengths = new int[(n + 1) * (m + 1)];
            for (var i = n - 1; i >= 0; i--) for (var j = m - 1; j >= 0; j--) lengths[(i * (m + 1)) + j] = olds[i] == news[j] ? lengths[((i + 1) * (m + 1)) + j + 1] + 1 : System.Math.Max(lengths[((i + 1) * (m + 1)) + j], lengths[(i * (m + 1)) + j + 1]);

            var a = 0;
            var b = 0;
            while (a < n && b < m) if (olds[a] == news[b]) match[b++] = a++; else if (lengths[((a + 1) * (m + 1)) + b] >= lengths[(a * (m + 1)) + b + 1]) a++; else b++;

            return match;
        }

        // The line feeds a slice ends with, spaces-only lines among them.
        private static string Feeds(string slice)
        {
            var at = slice.Length;
            while (at > 0 && slice[at - 1] <= ' ') at--;
            at = Ordinal.IndexOf(slice, "\n", at);
            if (at > 0 && slice[at - 1] == '\r') at--;
            return at < 0 ? "" : slice.Substring(at);
        }

        // A piece in the line endings of the old block it keeps or replaces: that block's bytes when
        // it is unchanged, else its first line's ending, and its own feeds when the piece's are the same.
        private static string Raw(string piece, string old, string raw)
        {
            if (piece == old) return raw;
            var end = raw.IndexOf('\n') > 0 && raw[raw.IndexOf('\n') - 1] == '\r' ? "\r\n" : "\n";
            return Trimmed(piece).Replace("\n", end) + (Feeds(piece) == Feeds(old) ? Feeds(raw) : Feeds(piece).Replace("\n", end));
        }

        private static string Trimmed(string slice)
        {
            return slice.Substring(0, slice.Length - Feeds(slice).Length);
        }
    }
}
