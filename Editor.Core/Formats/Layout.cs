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
            var written = Markdown.Write(doc.Open(Doc.Body), specs, doc);
            var whole = Markdown.WithResources(written.Text, written.Resources);
            if (Over(onDisk)) return null;
            if (Over(whole)) return whole;
            var disk = onDisk.Replace("\r\n", "\n");
            var olds = new List<string>();
            var was = new List<string>();
            var news = new List<string>();
            var keys = new List<string>();
            Blocks(disk, olds, was);
            Blocks(whole, news, keys);

            // The resources block is laid out apart: the blocks are the rest, and the block goes back (Resourced).
            var defs = new List<string>();
            int blockStart;
            int blockStop;
            var body = Markdown.Unresourced(onDisk, defs, out blockStart, out blockStop);
            var block = blockStart < 0 ? null : onDisk.Substring(blockStart, blockStop - blockStart);
            var match = Match(was, keys);

            // Each old block's own bytes: at[k] is where the k-th character of the old blocks is in body.
            var at = new List<int>();
            for (var r = 0; r <= body.Length; r++) if (r == body.Length || body[r] != '\r' || r + 1 == body.Length || body[r + 1] != '\n') at.Add(r);
            var raws = new List<string>();
            for (int i = olds.Count - 1, e = at.Count - 1; i >= 0; e -= olds[i--].Length) raws.Insert(0, body.Substring(at[e - olds[i].Length], at[e] - at[e - olds[i].Length]));

            // The first old block after the file's resources block (olds.Count when it ends the file).
            var ahead = olds.Count;
            for (int k = olds.Count - 1, pos = body.Length; block != null && k >= 0; k--) if ((pos -= raws[k].Length) >= blockStart) ahead = k;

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
                var place = -1;
                for (var j = 0; j < pieces.Count; j++)
                {
                    if (place < 0 && block != null && sources[j] >= ahead) place = text.Length;
                    text += (sources[j] < 0 ? pieces[j] : Raw(pieces[j], olds[sources[j]], raws[sources[j]])) + (j + 1 < pieces.Count && Feeds(pieces[j]).Length == 0 ? "\n\n" : "");
                }

                text = Resourced(text, written.Resources, defs, onDisk, body, block, blockStart, place);
                var back = new List<string>();
                passes++;
                Blocks(text.Replace("\r\n", "\n"), new List<string>(), back);
                var first = 0;
                while (first < back.Count && first < keys.Count && back[first] == keys[first]) first++;
                if ((first == back.Count && first == keys.Count) || pieces.Count == 0) return text;
                if (first >= pieces.Count || widened.IndexOf(first) >= 0) return null;

                // A line that now starts the file as "---" opens front matter when a later "---" closes it (a block
                // above it was deleted): it is written "***", as the writer writes a first line (Markdown.Write).
                if (first == 0 && Trimmed(pieces[0]) == "---")
                {
                    pieces[0] = "***" + Feeds(pieces[0]);
                    continue;
                }

                // A kept block whose neighbours changed what it reads as (a "2." no longer after a
                // "1.") is first written as the editor has it; then it gets a blank line after it.
                var fresh = match[first] >= 0 && widened.IndexOf(-1 - first) < 0;
                widened.Add(fresh ? -1 - first : first);
                pieces[first] = fresh ? Trimmed(news[first]) + Feeds(pieces[first]) : Trimmed(pieces[first]) + "\n\n";
            }
        }

        // The laid-out text with its resources block. The file's block (kept: its bytes from blockStart, or null) stays as
        // it is while it still holds what the text needs: each definition of now's is one of the file's, with its src,
        // and each of the file's that body (the old text) named is still named, and no other (review F-001: definitions
        // out of order, one no picture names, lines after it). Else a new block takes its place, in the file's line
        // ending: each definition of now's, and then of the file's, whose label the text names, once (none: no block).
        // A file's block goes where it was (place in text; -1 for after the last block, with the line feeds that were
        // before it), else after the text with a blank line; then the file's ending. A kept block may name a picture by
        // a label now's items do not hold (another tool's), and its picture stays with it.
        private static string Resourced(string text, string resources, List<string> defs, string onDisk, string body, string kept, int blockStart, int place)
        {
            var all = new List<string>();
            Markdown.Unresourced(resources, all);
            var same = kept != null;
            for (var d = 0; same && d < all.Count; d += 2)
            {
                same = false;
                for (var f = 0; !same && f < defs.Count; f += 2) same = defs[f] == all[d] && defs[f + 1] == all[d + 1];
            }

            for (var d = 0; same && d < defs.Count; d += 2) same = (Ordinal.IndexOf(text, "][" + defs[d] + "]", 0) >= 0) == (Ordinal.IndexOf(body, "][" + defs[d] + "]", 0) >= 0);
            var block = "";
            if (!same) all.AddRange(defs);
            for (var d = 0; !same && d < all.Count; d += 2)
            {
                if (Ordinal.IndexOf(text, "][" + all[d] + "]", 0) >= 0 && Ordinal.IndexOf(block, "\n[" + all[d] + "]: ", 0) < 0) block += "\n[" + all[d] + "]: " + all[d + 1];
            }

            // Review round 2: a block mid-file with every line after it gone is joined by the line feeds before it, not
            // by those that ended the file.
            var end = Ordinal.IndexOf(onDisk, "\r\n", 0) >= 0 ? "\r\n" : "\n";
            var made = same ? kept : block.Length == 0 ? "" : (Markdown.ResourcesLine + block).Replace("\n", end) + (kept == null ? "" : Feeds(kept));
            if (kept != null && place >= 0) return Trimmed(text.Substring(0, place) + made + text.Substring(place)) + Feeds(onDisk);
            if (made.Length == 0) return Trimmed(text) + Feeds(onDisk);
            return Trimmed(text) + (kept == null ? end + end : Feeds(body.Substring(0, blockStart))) + Trimmed(made) + Feeds(onDisk);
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
            text = Markdown.Unresourced(text, new List<string>());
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
