namespace Editor.Core.Commands
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Surface;

    /// <summary>
    /// The commands. Each is composed of the two ops: an Insert, a Set that hides, or a Set of
    /// one property.
    /// </summary>
    public static class Commands
    {
        /// <summary>
        /// Enter: a break at the selection starts a new paragraph, with the paragraph rows of the
        /// one it splits that continue: a list goes on, a heading does not. At the visible start
        /// of a paragraph with text the new, empty paragraph goes above it, before its break, so
        /// the text keeps its own break. A selected range is hidden.
        /// </summary>
        public static Edit Enter(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            var flow = doc.Open(sel.Path);
            var starts = ParaText.Starts(flow, specs);
            var start = starts[ParaText.IndexAt(starts, sel.From)];
            var head = ParaText.Head(flow, start, specs);
            var shape = head < 0 ? Props.Empty : flow.Items[head].Props;
            var line = Line(flow, start, sel, shape, specs, ids);
            if (line != null) return line;
            var above = ParaText.ToVisible(flow, start, sel.From, specs) == 0 && ParaText.Text(flow, start, specs).Length > 0;
            var item = Item.OfBreak(specs.Continued(shape, true));
            if (start >= 0) return Replace(sel, above ? start : sel.From, new[] { item }, specs, ids);

            // The -1 line (ParaText.Starts): its hidden break cannot be reused, so above it the line gets a break of its own.
            var own = Item.OfBreak(specs.Paragraph(shape));
            if (above) return Replace(sel, sel.From, new[] { item, own }, specs, ids);

            // Ahead of that break, where text typed at the line's start goes, the first half
            // has no break to hold the shape: it gets its own, at item 0, after the split.
            var split = Replace(sel, sel.From, new[] { item }, specs, ids);
            if (head < 0 || head < sel.From) return split;
            split.Ops.Add(new InsertOp(sel.Path, 0, new[] { own }));
            return new Edit(split.Ops, Sel.Caret(sel.Path, sel.From + 2), null);
        }

        public const string LockedSelection = "Locked block in the selection";

        /// <summary>
        /// Typed text over the selection. It takes the pending marks, or else the look of the
        /// text it replaces or follows. Typed at a caret right after a table, an image or a SMILES
        /// alone in its paragraph, it takes a paragraph of its own: a break goes in ahead of it, in
        /// the same edit, so the object stays alone (s6 step 1 ruling). Right before one, at the
        /// paragraph's start, the new paragraph goes above, as Enter makes one: the object keeps
        /// its own break and shape.
        /// </summary>
        public static Command Type(string text)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                sel = Shrunk(flow.Items, sel, specs);

                // Typing never replaces a locked block: over one it types nothing and says so.
                if (HoldsLocked(flow, sel, specs)) return new Edit(new List<Op>(), sel, marks, LockedSelection);
                var chars = Item.Chars(ParaText.Plain(ParaText.Clean(text)), Look(flow, sel, marks, specs));
                var starts = ParaText.Starts(flow, specs);
                var start = starts[ParaText.IndexAt(starts, sel.From)];
                var left = sel.To > sel.From || !IsBlock(flow, start, specs) ? -1 : ParaText.ToVisible(flow, start, sel.From, specs);
                if (left < 0 || (left == 0 && start < 0)) return Replace(sel, sel.From, chars, specs, ids);

                var head = ParaText.Head(flow, start, specs);
                var items = new Item[chars.Length + 1];
                items[0] = Item.OfBreak(specs.Continued(head < 0 ? Props.Empty : flow.Items[head].Props, true));
                for (var i = 0; i < chars.Length; i++) items[i + 1] = chars[i];
                if (left == 1) return Replace(sel, sel.From, items, specs, ids);
                return new Edit(new List<Op> { new InsertOp(sel.Path, start, items) }, Sel.Caret(sel.Path, start + items.Length), null);
            };
        }

        // Word's typed line: Enter at the end of a plain paragraph whose text is just "---", "***" or "___" makes it a
        // horizontal line. One edit, one undo step: the characters are hidden, the line goes after them, then a break,
        // and the caret goes to the new paragraph under the line. Null for any other Enter.
        private static Edit Line(Flow flow, int start, Sel sel, Props shape, SpecTable specs, Ids ids)
        {
            var text = ParaText.Text(flow, start, specs);
            if (sel.From != sel.To || (text != "---" && text != "***" && text != "___") || ParaText.ToVisible(flow, start, sel.From, specs) != 3) return null;
            if (shape.Get(SpecTable.List) != null || shape.Get(SpecTable.Heading) != null || shape.Get(SpecTable.Quote) != null) return null;
            var ops = new List<Op>();
            for (var i = start + 1; i < sel.From; i++)
            {
                if (specs.IsHidden(flow.Items[i].Props)) continue;
                var run = i;
                while (i < sel.From && !specs.IsHidden(flow.Items[i].Props)) i++;
                ops.Add(new SetOp(sel.Path, run, i, specs.HideKey(ids.Next()), SpecTable.On));
            }

            ops.Add(new InsertOp(sel.Path, sel.From, new[] { Item.OfObject(ids.Next(), Markdown.Rule, Props.Empty), Item.OfBreak(specs.Paragraph(shape)) }));
            return new Edit(ops, Sel.Caret(sel.Path, sel.From + 2), null);
        }

        // True when the paragraph from start holds only a table, an image, a SMILES, a horizontal line or a locked object.
        private static bool IsBlock(Flow flow, int start, SpecTable specs)
        {
            if (ParaText.Text(flow, start, specs) != ParaText.Island) return false;
            var end = ParaText.End(flow, start, specs);
            for (var i = start < 0 ? 0 : start + 1; i < end; i++)
            {
                var item = flow.Items[i];
                if (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props)) return item.Type == TableGrid.Type || item.Type == "image" || item.Type == "smiles" || item.Type == Markdown.Rule || item.Props.Get(SpecTable.Locked) != null;
            }

            return false;
        }

        /// <summary>
        /// Pasted blocks over the selection, as a Read gives them, without their first break: the
        /// first block joins the caret's paragraph and the caret's tail joins the last. On a line
        /// with no visible characters the first block's shape is Set too, in the same edit, one Set
        /// per paragraph row that differs; a first block with no shape leaves the line's.
        /// Each object comes in as a new one, with its source; a table with its cells (Reconcile.Take),
        /// in the body or in a cell alike. Nothing to paste changes nothing; a table that would go deeper than
        /// <see cref="TableGrid.Deepest"/> changes nothing either, with the note <see cref="TooDeep"/>.
        /// </summary>
        public static Command Paste(List<Item> items)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                // Nor goes beside one in its paragraph.
                var flow = doc.Open(sel.Path);
                sel = Shrunk(flow.Items, sel, specs);
                if (HoldsLocked(flow, sel, specs) || Borders(flow.Items, sel.From, sel.To, specs)) return new Edit(new List<Op>(), sel, marks, LockedSelection);
                var owned = new List<Op>();
                var kept = new List<Item>();
                for (var i = 1; i < items.Count; i++) kept.Add(items[i].Kind == ItemKind.Object ? Reconcile.Take(sel.Path, items[i], ids, owned) : items[i]);
                if (kept.Count == 0) return new Edit(new List<Op>(), sel, marks);
                var deep = TableGrid.TooDeep(sel.Path, kept.ToArray());
                for (var i = 0; i < owned.Count; i++) deep = deep || (owned[i] is InsertOp && TableGrid.TooDeep(owned[i].Path, ((InsertOp)owned[i]).Items));
                if (deep) return new Edit(new List<Op>(), sel, marks, TooDeep);

                // A table or a horizontal line stands alone in its paragraph: one that would start or end the
                // pasted run beside the caret paragraph's text gets a paragraph of its own. The text after the run is
                // the tail of the paragraph the selection ends in, which may be a later one.
                var starts = ParaText.Starts(flow, specs);
                var start = starts[ParaText.IndexAt(starts, sel.From)];
                var tail = starts[ParaText.IndexAt(starts, sel.To)];
                var at = ParaText.ToVisible(flow, start, sel.From, specs);
                if ((kept[0].Type == TableGrid.Type || kept[0].Type == Markdown.Rule) && at > 0) kept.Insert(0, Item.OfBreak(Props.Empty));
                if ((kept[kept.Count - 1].Type == TableGrid.Type || kept[kept.Count - 1].Type == Markdown.Rule) && ParaText.ToVisible(flow, tail, sel.To, specs) < ParaText.Text(flow, tail, specs).Length) kept.Add(Item.OfBreak(Props.Empty));
                var pasted = kept.ToArray();
                var shape = specs.Paragraph(items[0].Props);
                var edit = Replace(sel, sel.From, pasted, specs, ids);
                edit.Ops.AddRange(owned);
                if (shape.Count == 0 || ParaText.Text(flow, start, specs).Length > 0) return edit;

                // Over the line's break to its end once the items are in, as Block does.
                var head = ParaText.Head(flow, start, specs);
                var now = head < 0 ? Props.Empty : specs.Paragraph(flow.Items[head].Props);
                var cut = 0;
                while (cut < pasted.Length && pasted[cut].Kind != ItemKind.Break) cut++;
                var to = cut < pasted.Length ? sel.From + cut : ParaText.End(flow, start, specs) + pasted.Length;
                for (var i = 0; i < now.Count; i++)
                {
                    if (shape.Get(now.KeyAt(i)) == null) edit.Ops.Add(new SetOp(sel.Path, Math.Max(start, 0), to, now.KeyAt(i), null));
                }

                for (var i = 0; i < shape.Count; i++)
                {
                    if (now.Get(shape.KeyAt(i)) != shape.ValueAt(i)) edit.Ops.Add(new SetOp(sel.Path, Math.Max(start, 0), to, shape.KeyAt(i), shape.ValueAt(i)));
                }

                return edit;
            };
        }

        /// <summary>
        /// Pasted plain text over the selection: each line feed starts a paragraph. The characters
        /// take the look typed text would, and each new break the paragraph rows of the caret's
        /// paragraph that continue, as Enter gives them. No text changes nothing.
        /// </summary>
        public static Command PasteText(string text)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                sel = Shrunk(flow.Items, sel, specs);
                if (HoldsLocked(flow, sel, specs) || Borders(flow.Items, sel.From, sel.To, specs)) return new Edit(new List<Op>(), sel, marks, LockedSelection);
                var starts = ParaText.Starts(flow, specs);
                var head = ParaText.Head(flow, starts[ParaText.IndexAt(starts, sel.From)], specs);
                var shape = specs.Continued(head < 0 ? Props.Empty : flow.Items[head].Props, true);
                var look = Look(flow, sel, marks, specs);
                var lines = text.Split('\n');
                var items = new List<Item>();
                for (var l = 0; l < lines.Length; l++)
                {
                    if (l > 0) items.Add(Item.OfBreak(shape));
                    var chars = Item.Chars(ParaText.Plain(ParaText.Clean(lines[l])), look);
                    for (var c = 0; c < chars.Length; c++) items.Add(chars[c]);
                }

                if (items.Count == 0) return new Edit(new List<Op>(), sel, marks);

                // Beside a table, an image, a SMILES or a horizontal line alone in its paragraph, the text takes a
                // paragraph of its own, as typed text does (Type): after it, a break goes ahead of the text; before it,
                // the text goes above in a new paragraph; on the -1 line, the text stays there and the object gets a break.
                var start = starts[ParaText.IndexAt(starts, sel.From)];
                var left = sel.To > sel.From || !IsBlock(flow, start, specs) ? -1 : ParaText.ToVisible(flow, start, sel.From, specs);
                if (left == 1 || (left == 0 && start >= 0)) items.Insert(0, Item.OfBreak(shape));
                else if (left == 0) items.Add(Item.OfBreak(specs.Paragraph(head < 0 ? Props.Empty : flow.Items[head].Props)));
                var pasted = items.ToArray();
                if (left != 0) return Replace(sel, sel.From, pasted, specs, ids);
                if (start < 0) return new Edit(Replace(sel, sel.From, pasted, specs, ids).Ops, Sel.Caret(sel.Path, sel.From + pasted.Length - 1), null);
                return new Edit(new List<Op> { new InsertOp(sel.Path, start, pasted) }, Sel.Caret(sel.Path, start + pasted.Length), null);
            };
        }

        /// <summary>
        /// Backspace: hides the selection, or with a caret the item ahead of it. At a paragraph's start that is its break, so
        /// two paragraphs join. As in Word, a caret at the start of a list item's text first takes its list off (its level
        /// stays), and at the start of a plain paragraph past level 1 moves it a level out.
        /// </summary>
        public static Edit Backspace(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            return Lift(doc, sel, marks, specs, ids) ?? Hide(doc, sel, -1, specs, ids);
        }

        // Backspace's Word step at the start of a paragraph's text, or null when there is none.
        private static Edit Lift(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            if (sel.From != sel.To) return null;
            var flow = doc.Open(sel.Path);
            var starts = ParaText.Starts(flow, specs);
            var start = starts[ParaText.IndexAt(starts, sel.From)];
            for (var i = start + 1; i < sel.From; i++)
            {
                if (!specs.IsHidden(flow.Items[i].Props)) return null;
            }

            if (Shape(flow, start, specs, SpecTable.List) == null)
            {
                return SpecTable.LevelOf(Shape(flow, start, specs, SpecTable.Level)) > 1 ? Indent(-1)(doc, sel, marks, specs, ids) : null;
            }

            var ops = new List<Op>();
            ops.Add(new SetOp(flow.Path, Math.Max(start, 0), ParaText.End(flow, start, specs), SpecTable.List, null));
            if (Shape(flow, start, specs, SpecTable.ListOutline) != null) ops.Add(new SetOp(flow.Path, Math.Max(start, 0), ParaText.End(flow, start, specs), SpecTable.ListOutline, null));
            // Taking the list off ends its restart too, so numbering put back later never starts a list again unasked (PR #284 round 9).
            // Sent even when there is none here: another seat's Tab may be writing one (round 10).
            ops.Add(new SetOp(flow.Path, Math.Max(start, 0), ParaText.End(flow, start, specs), SpecTable.Restart, null));
            return new Edit(ops, sel, marks);
        }

        /// <summary>Delete: hides the selection, or with a caret the item after it.</summary>
        public static Edit Delete(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            return Hide(doc, sel, 1, specs, ids);
        }

        /// <summary>
        /// Turns a property on over the selection, or off when all its text has it. With a
        /// caret the document stays as it is: the next typed text takes the change. Superscript
        /// on takes subscript off, and the other way round, in the same edit.
        /// </summary>
        public static Command Toggle(string key)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var on = sel.From == sel.To ? Look(flow, sel, marks, specs).Get(key) == null : Lacks(flow, sel, key, specs);
                var edit = Mark(key, on ? SpecTable.On : null)(doc, sel, marks, specs, ids);
                var other = key == SpecTable.Super ? SpecTable.Sub : key == SpecTable.Sub ? SpecTable.Super : null;
                if (!on || other == null) return edit;
                if (sel.From == sel.To) return new Edit(edit.Ops, sel, edit.Marks.With(other, null));
                if (Any(flow, sel, other, specs)) Around(flow, sel, other, null, specs, edit.Ops);
                return edit;
            };
        }

        /// <summary>
        /// Clear formatting: takes every mark (<see cref="SpecTable.Marks"/>) and the colour off the
        /// selection, one Set for each the selection has (in pieces around a locked block); a link
        /// and the paragraph's shape stay. With a caret, the next typed text is plain.
        /// </summary>
        public static Edit Clear(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            var flow = doc.Open(sel.Path);
            var keys = new List<string>(SpecTable.Marks);
            keys.Add(SpecTable.Color);
            var ops = new List<Op>();
            var look = sel.From == sel.To ? Look(flow, sel, marks, specs) : null;
            for (var k = 0; k < keys.Count; k++)
            {
                if (look != null) look = look.With(keys[k], null);
                else if (Any(flow, sel, keys[k], specs)) Around(flow, sel, keys[k], null, specs, ops);
            }

            return new Edit(ops, sel, look);
        }

        // True when some text of the selection has the property.
        private static bool Any(Flow flow, Sel sel, string key, SpecTable specs)
        {
            for (var i = sel.From; i < sel.To; i++)
            {
                if (ParaText.IsText(flow.Items[i], specs) && flow.Items[i].Props.Get(key) != null) return true;
            }

            return false;
        }

        /// <summary>
        /// Sets a property to <paramref name="value"/> over the selection, as one Set, or one per
        /// piece around a locked block; null takes it off. With a caret the document stays as it
        /// is: the next typed text takes the change.
        /// </summary>
        public static Command Mark(string key, string value)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var ops = new List<Op>();
                if (sel.From == sel.To) return new Edit(ops, sel, Look(flow, sel, marks, specs).With(key, value));
                Around(flow, sel, key, value, specs, ops);
                return new Edit(ops, sel, null);
            };
        }

        // A Set of the selection for each run of it that holds no locked block. A locked block is
        // atomic (Type and Paste refuse it): a look never lands on it, and the text around it
        // still takes the look.
        private static void Around(Flow flow, Sel sel, string key, string value, SpecTable specs, List<Op> ops)
        {
            var start = sel.From;
            for (var i = sel.From; i <= sel.To; i++)
            {
                if (i < sel.To && !Locked(flow.Items[i], specs)) continue;
                if (i > start) ops.Add(new SetOp(flow.Path, start, i, key, value));
                start = i + 1;
            }
        }

        public const string TypeAddress = "Type a link address";
        public const string SafeOnly = "Links must start with http://, https:// or mailto:, or be a relative path";
        public const string SelectText = "Select the text to link";

        /// <summary>
        /// Links the selection to <paramref name="address"/> less the ASCII white space around it and
        /// any control character inside it (<see cref="SpecTable.NoControls"/>: a browser's URL parser
        /// drops tabs and line breaks, and so does the HTML reader; Markdown could not keep any of them
        /// in a link), the string <see cref="SpecTable.SafeLink"/> checks, as <see cref="Mark"/> does. A blank
        /// address, one that is not safe and a caret change nothing, and the note says why: a
        /// link does not continue.
        /// </summary>
        public static Command Link(string address)
        {
            var trimmed = SpecTable.NoControls(address == null ? "" : Ordinal.Trim(address));
            var note = trimmed.Length == 0 ? TypeAddress : SpecTable.SafeLink(trimmed) ? null : SafeOnly;
            return (doc, sel, marks, specs, ids) => note == null && sel.From < sel.To
                ? Mark(SpecTable.Link, trimmed)(doc, sel, marks, specs, ids)
                : new Edit(new List<Op>(), sel, marks, note ?? SelectText);
        }

        /// <summary>
        /// Gives the paragraphs the selection touches a paragraph property, as one Set from the
        /// first one's break to the last one's end, so a break another seat adds inside them takes
        /// it too. Takes it off when every one of them has <paramref name="value"/> already.
        /// </summary>
        public static Command Block(string key, string value)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var first = ParaText.IndexAt(starts, sel.From);
                var last = ParaText.IndexAt(starts, sel.To);
                var all = true;
                for (var p = first; p <= last; p++) all = all && Shape(flow, starts[p], specs, key) == value;

                var ops = new List<Op>();
                ops.Add(new SetOp(flow.Path, Math.Max(starts[first], 0), ParaText.End(flow, starts[last], specs), key, all ? null : value));
                return new Edit(ops, sel, marks);
            };
        }

        /// <summary>
        /// The styles gallery: a paragraph style on the paragraphs the selection touches, set as Word sets one (never
        /// taken off by a second press): <paramref name="heading"/> (null for none), and the quote on (<paramref name="quote"/>
        /// 1), off (-1) or as each paragraph has it (0). One edit, so one undo step.
        /// </summary>
        public static Command ParagraphStyle(string heading, int quote)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var from = Math.Max(starts[ParaText.IndexAt(starts, sel.From)], 0);
                var to = ParaText.End(flow, starts[ParaText.IndexAt(starts, sel.To)], specs);
                var ops = new List<Op>();
                ops.Add(new SetOp(flow.Path, from, to, SpecTable.Heading, heading));
                if (quote != 0) ops.Add(new SetOp(flow.Path, from, to, SpecTable.Quote, quote > 0 ? SpecTable.On : null));
                return new Edit(ops, sel, marks);
            };
        }

        /// <summary>
        /// The input rule a space just typed at the caret makes, or null for none. When the
        /// paragraph's text before the caret is just "- " or "* " it is a bullet; a list's first marker ("1. ", "a) ",
        /// "I. ", <see cref="Marker"/>) a numbered list, and a later one ("2. ", "b) ") one that goes on from the paragraph
        /// above when that is the same list; one to six "#" and a space a heading, "> " a quote. One edit: the prefix is hidden and
        /// the paragraph's shape Set, as <see cref="Block"/> sets it, so it is its own undo step.
        /// </summary>
        public static Command InputRule(Doc doc, Sel sel, SpecTable specs)
        {
            if (Rule(doc, sel, specs) == null) return null;
            return (d, s, marks, sp, ids) =>
            {
                var flow = d.Open(s.Path);
                var starts = ParaText.Starts(flow, sp);
                var start = starts[ParaText.IndexAt(starts, s.From)];
                var row = Rule(d, s, sp);
                var ops = new List<Op>();
                if (row == null) return new Edit(ops, s, marks);

                // Each run of the prefix that shows. On the -1 line (ParaText.Starts) the prefix can
                // start at item 0, ahead of the line's hidden first break, which is left as it is.
                for (var i = start + 1; i < s.From; i++)
                {
                    if (sp.IsHidden(flow.Items[i].Props)) continue;
                    var run = i;
                    while (i < s.From && !sp.IsHidden(flow.Items[i].Props)) i++;
                    ops.Add(new SetOp(s.Path, run, i, sp.HideKey(ids.Next()), SpecTable.On));
                }

                ops.Add(new SetOp(s.Path, Math.Max(start, 0), ParaText.End(flow, start, sp), row[0], row[1]));
                return new Edit(ops, s, marks);
            };
        }

        // The rule's property and value for the text before a caret, or null. An object there is
        // not text, so it never matches.
        private static string[] Rule(Doc doc, Sel sel, SpecTable specs)
        {
            if (sel.From != sel.To) return null;
            var flow = doc.Open(sel.Path);
            var starts = ParaText.Starts(flow, specs);
            var typed = "";
            for (var i = starts[ParaText.IndexAt(starts, sel.From)] + 1; i < sel.From && typed.Length <= 7; i++)
            {
                if (!specs.IsHidden(flow.Items[i].Props)) typed += flow.Items[i].Kind == ItemKind.Char ? flow.Items[i].Text : "￼";
            }

            var level = typed.Length >= 2 && typed.Length <= 7 && "###### ".Substring(7 - typed.Length) == typed ? typed.Length - 1 : 0;
            if (typed == "- " || typed == "* ") return new[] { SpecTable.List, "bullet" };
            if (typed == "> ") return new[] { SpecTable.Quote, SpecTable.On };
            if (level > 0) return new[] { SpecTable.Heading, level.ToString() };
            var p = ParaText.IndexAt(starts, sel.From);
            var list = Marker(typed, p > 0 ? Shape(flow, starts[p - 1], specs, SpecTable.List) : null);
            return list == null ? null : new[] { SpecTable.List, list };
        }

        // The list a typed marker makes: a number, one letter, or a roman numeral, then "." or ")" and a space. Its first
        // value (1 a A i I) starts that list; a later one ("2. ", "c) ", "iv. ") only goes on from the list above, when
        // that is the same counter and suffix. "i" alone starts a roman list, as in Word; "v. " after a roman one goes on
        // with it, else it is a letter.
        private static string Marker(string typed, string above)
        {
            if (typed.Length < 3 || typed.Substring(typed.Length - 1) != " ") return null;
            var suffix = typed.Substring(typed.Length - 2, 1);
            if (suffix != "." && suffix != ")") return null;
            var mark = typed.Substring(0, typed.Length - 2);
            var counters = new List<string>();
            if (Every(mark, "0123456789")) counters.Add("1");
            if (Every(mark, "ivxlcdm")) counters.Add("i");
            if (Every(mark, "IVXLCDM")) counters.Add("I");
            if (mark.Length == 1 && Every(mark, "abcdefghijklmnopqrstuvwxyz")) counters.Add("a");
            if (mark.Length == 1 && Every(mark, "ABCDEFGHIJKLMNOPQRSTUVWXYZ")) counters.Add("A");
            foreach (var counter in counters)
            {
                if (mark == counter) return SpecTable.ListOf(counter, suffix);
            }

            foreach (var counter in counters)
            {
                if (above != null && above == SpecTable.ListOf(counter, suffix)) return above;
            }

            return null;
        }

        private static bool Every(string text, string chars)
        {
            if (text.Length == 0) return false;
            for (var i = 0; i < text.Length; i++)
            {
                if (chars.IndexOf(text.Substring(i, 1)) < 0) return false;
            }

            return true;
        }

        public const string FirstLevel = "Already at the first level";

        /// <summary>
        /// Moves the paragraphs the selection touches <paramref name="delta"/> levels in, within
        /// 1 to <see cref="SpecTable.Levels"/>; level 1 is no property. A level is written, not a step, so two seats that indent
        /// at once give one level. One Set per run of neighbouring paragraphs that get the same
        /// level, over their whole spans. A paragraph whose level does not change is left alone.
        /// An outdent that changes none of them has the note <see cref="FirstLevel"/>. A list item that moves also takes its
        /// new level's numbering, as in Word: that of the item before it at that level in the same list, else that of the
        /// list's outline (<see cref="OutlineOf"/>), else, when it has its old level's default (<see cref="LevelList"/>),
        /// the new level's default. A list item goes in at most one level below the list item right above it (as Markdown
        /// nests a list), so no item shows a level no item holds (Legal's 1.0.1.); an outdent takes the list items after
        /// the selection out with it as far as that needs.
        /// </summary>
        public static Command Indent(int delta)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var first = ParaText.IndexAt(starts, sel.From);
                var last = ParaText.IndexAt(starts, sel.To);
                var ops = new List<Op>();
                var lists = new List<Op>();
                var restarts = new List<Op>();
                var handing = new List<int>();
                var leaving = false;

                // The level of the list item right above the paragraph at hand, as it will be; 0 when that is no list item.
                var above = first > 0 && Shape(flow, starts[first - 1], specs, SpecTable.List) != null ? SpecTable.LevelOf(Shape(flow, starts[first - 1], specs, SpecTable.Level)) : 0;
                for (var p = first; p <= last; p++)
                {
                    var now = Shape(flow, starts[p], specs, SpecTable.Level);
                    var list = Shape(flow, starts[p], specs, SpecTable.List);
                    var level = Math.Max(1, Math.Min(SpecTable.Levels, SpecTable.LevelOf(now) + delta));
                    if (list != null && above > 0 && delta > 0) level = Math.Max(SpecTable.LevelOf(now), Math.Min(level, above + 1));
                    above = list != null ? level : 0;
                    var value = SpecTable.LevelValue(level);
                    if (value == now) continue;

                    Grow(ops, flow, starts[p], SpecTable.Level, value, specs);
                    if (list == null) continue;
                    leaving = leaving || now == null;
                    if (now == null && Shape(flow, starts[p], specs, SpecTable.Restart) != null) handing.Add(p);
                    var sibling = Sibling(flow, starts, first - 1, level, specs);
                    var outline = sibling == null ? OutlineOf(flow, starts, p, specs) : -1;
                    var next = sibling ?? (outline >= 0 ? SpecTable.OutlineAt(outline, level) : list == LevelList(SpecTable.LevelOf(now)) ? LevelList(level) : list);
                    if (next != list) Grow(lists, flow, starts[p], SpecTable.List, next, specs);
                }

                // An outdent takes the list items after the selection out with it as far as they must, so none sits more
                // than one level below the list item right above it (Legal's 1. then 1.0.1. for a parent no item holds).
                for (var p = last + 1; delta < 0 && above > 0 && p < starts.Count; p++)
                {
                    var list = Shape(flow, starts[p], specs, SpecTable.List);
                    var now = SpecTable.LevelOf(Shape(flow, starts[p], specs, SpecTable.Level));
                    if (list == null || now <= above + 1) break;
                    above++;
                    Grow(ops, flow, starts[p], SpecTable.Level, SpecTable.LevelValue(above), specs);
                    var sibling = Sibling(flow, starts, first - 1, above, specs);
                    var outline = sibling == null ? OutlineOf(flow, starts, p, specs) : -1;
                    var next = sibling ?? (outline >= 0 ? SpecTable.OutlineAt(outline, above) : list == LevelList(now) ? LevelList(above) : list);
                    if (next != list) Grow(lists, flow, starts[p], SpecTable.List, next, specs);
                }

                // A first-level item that starts a list of its own (SpecTable.Restart) and goes in hands that to the next
                // first-level item of its own list after the selection, so the items after it still never join the list
                // above (PR #284 round 5). With none (plain text or the end next, or another list), it keeps it: no one
                // reads a deeper item's restart, and Shift+Tab brings it back out still starting its own list (round 6).
                var handed = -1;
                foreach (var item in handing)
                {
                    var run = ListRun(flow, starts, item, specs);
                    var q = last + 1;
                    while (q <= run[1] && !Top(flow, starts[q], specs)) q++;
                    if (q > run[1]) continue;
                    Grow(restarts, flow, starts[item], SpecTable.Restart, null, specs);
                    Restarting(restarts, flow, starts[q], specs);
                    handed = q;
                }

                // The next first-level item that started a list of its own stays one when the first-level items that kept
                // it apart go in: when it would join the list above (the same value, list items between), it restarts, so
                // a decimal D after a Legal C that goes in still reads 1, not A's next number (PR #284 round 9).
                if (leaving) Boundary(restarts, flow, starts, first, last, handed, specs);

                var note = ops.Count == 0 && delta < 0 ? FirstLevel : null;
                ops.AddRange(lists);
                ops.AddRange(restarts);
                return new Edit(ops, sel, marks, note);
            };
        }

        /// <summary>A numbered list's default numbering at a level, as Word cycles it: 1. a. i., then again.</summary>
        public static string LevelList(int level)
        {
            return SpecTable.OutlineAt(0, level);
        }

        /// <summary>
        /// The Multilevel List menu: outline <paramref name="outline"/> (<see cref="SpecTable.Outlines"/>) on the
        /// paragraphs the selection touches, each its level's list value. When they are all list items, on the whole list
        /// around them too (its run of list items), as Word sets a list's multilevel numbering. Each item keeps the pick
        /// (<see cref="SpecTable.ListOutline"/>), so Tab follows it on a list with no first-level item. Below 0, no list on
        /// the selection's paragraphs, as the list menu's None.
        /// </summary>
        public static Command Outline(int outline)
        {
            if (outline < 0) return ListStyle(null);
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var first = ParaText.IndexAt(starts, sel.From);
                var last = ParaText.IndexAt(starts, sel.To);
                var whole = true;
                for (var p = first; p <= last; p++) whole = whole && Shape(flow, starts[p], specs, SpecTable.List) != null;
                if (whole)
                {
                    first = ListRun(flow, starts, first, specs)[0];
                    last = ListRun(flow, starts, last, specs)[1];
                }
                var ops = new List<Op>();
                var picks = new List<Op>();
                var name = SpecTable.OutlineName(outline);
                if (whole) Apart(ops, flow, starts, first, last, SpecTable.OutlineAt(outline, 1), specs);
                for (var p = first; p <= last; p++)
                {
                    var value = SpecTable.OutlineAt(outline, SpecTable.LevelOf(Shape(flow, starts[p], specs, SpecTable.Level)));
                    if (Shape(flow, starts[p], specs, SpecTable.List) != value) Grow(ops, flow, starts[p], SpecTable.List, value, specs);
                    if (Shape(flow, starts[p], specs, SpecTable.ListOutline) != name) Grow(picks, flow, starts[p], SpecTable.ListOutline, name, specs);
                }

                ops.AddRange(picks);
                return new Edit(ops, sel, marks);
            };
        }

        /// <summary>
        /// The outline (an index of <see cref="SpecTable.Outlines"/>) the list around paragraph <paramref name="p"/>
        /// follows: one its items carry from the Multilevel List menu (<see cref="SpecTable.ListOutline"/>) while every
        /// item fits it, else, for a list with a first-level item, the first whose value at each level is that of every
        /// item of the list (its run of list items) at that level. A list with no first-level item and no pick names
        /// none, so a deeper "A." or "1." chosen by hand keeps its style on Tab. -1 when p is no list item or no outline
        /// fits (a Circle alone).
        /// </summary>
        public static int OutlineOf(Flow flow, List<int> starts, int p, SpecTable specs)
        {
            if (Shape(flow, starts[p], specs, SpecTable.List) == null) return -1;
            var run = ListRun(flow, starts, p, specs);
            var first = run[0];
            var last = run[1];
            var top = false;
            for (var q = first; q <= last; q++)
            {
                var picked = SpecTable.OutlineNamed(Shape(flow, starts[q], specs, SpecTable.ListOutline));
                if (picked >= 0 && Fits(flow, starts, first, last, picked, specs)) return picked;
                top = top || Top(flow, starts[q], specs);
            }

            for (var t = 0; top && t < SpecTable.Outlines.Length; t++)
            {
                if (Fits(flow, starts, first, last, t, specs)) return t;
            }

            return -1;
        }

        // Whether every list item from first to last has outline t's value at its level.
        private static bool Fits(Flow flow, List<int> starts, int first, int last, int t, SpecTable specs)
        {
            for (var q = first; q <= last; q++)
            {
                if (Shape(flow, starts[q], specs, SpecTable.List) != SpecTable.OutlineAt(t, SpecTable.LevelOf(Shape(flow, starts[q], specs, SpecTable.Level)))) return false;
            }

            return true;
        }

        /// <summary>
        /// The list menu: <paramref name="value"/> on the paragraphs the selection touches. When they are all list items of
        /// one level, it also goes on that level's other items in the same list (the list items around them), as Word sets
        /// a list level's numbering; deeper and shallower items keep theirs. A list ends where a first-level item has
        /// another value (a bulleted list beside a numbered one). No list takes only the selection's paragraphs off, and their restarts. The
        /// items it sets lose a Multilevel pick (<see cref="SpecTable.ListOutline"/>): a hand-picked "A." is no outline.
        /// </summary>
        public static Command ListStyle(string value)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var first = ParaText.IndexAt(starts, sel.From);
                var last = ParaText.IndexAt(starts, sel.To);
                var level = Shape(flow, starts[first], specs, SpecTable.Level);
                var whole = value != null;
                for (var p = first; p <= last; p++)
                {
                    whole = whole && Shape(flow, starts[p], specs, SpecTable.List) != null && Shape(flow, starts[p], specs, SpecTable.Level) == level;
                }

                if (whole)
                {
                    first = ListRun(flow, starts, first, specs)[0];
                    last = ListRun(flow, starts, last, specs)[1];
                }
                var ops = new List<Op>();
                var picks = new List<Op>();
                if (whole && level == null) Apart(ops, flow, starts, first, last, value, specs);
                for (var p = first; p <= last; p++)
                {
                    if (whole && Shape(flow, starts[p], specs, SpecTable.Level) != level) continue;
                    if (Shape(flow, starts[p], specs, SpecTable.List) != value) Grow(ops, flow, starts[p], SpecTable.List, value, specs);
                    if (Shape(flow, starts[p], specs, SpecTable.ListOutline) != null) Grow(picks, flow, starts[p], SpecTable.ListOutline, null, specs);
                    // A list taken off sends its restart clear even with none here: another seat's Tab may be writing one
                    // (round 10). Plain text with none sends nothing, so None there leaves Undo and Redo alone (round 11).
                    if (value == null && (Shape(flow, starts[p], specs, SpecTable.List) != null || Shape(flow, starts[p], specs, SpecTable.Restart) != null)) Grow(picks, flow, starts[p], SpecTable.Restart, null, specs);
                }

                ops.AddRange(picks);
                return new Edit(ops, sel, marks);
            };
        }

        // The list around list item p, as its first and last paragraph: its run of list items, cut before and after the
        // first-level items whose value is not that of the first-level item p sits under (else the first one after it),
        // so a bulleted list and a numbered one that touch are two lists, as Markdown and Word have them; and before a
        // first-level item that restarts (SpecTable.Restart).
        private static int[] ListRun(Flow flow, List<int> starts, int p, SpecTable specs)
        {
            var first = p;
            var last = p;
            while (first > 0 && Shape(flow, starts[first - 1], specs, SpecTable.List) != null) first--;
            while (last < starts.Count - 1 && Shape(flow, starts[last + 1], specs, SpecTable.List) != null) last++;
            string root = null;
            for (var q = p; q >= first && root == null; q--) if (Top(flow, starts[q], specs)) root = Shape(flow, starts[q], specs, SpecTable.List);
            for (var q = p + 1; q <= last && root == null; q++) if (Top(flow, starts[q], specs)) root = Shape(flow, starts[q], specs, SpecTable.List);
            // Back to the earliest first-level item of root value before another one, with the deeper items under it; the
            // deeper items ahead of every first-level one go with it too. On to the next first-level item of another value.
            var from = p;
            for (var q = p; q >= first; q--)
            {
                if (!Top(flow, starts[q], specs))
                {
                    if (q == first) from = first;
                    continue;
                }

                if (Shape(flow, starts[q], specs, SpecTable.List) != root) break;
                from = q;
                if (Shape(flow, starts[q], specs, SpecTable.Restart) != null) break;
            }

            var to = p;
            while (to < last && !(Top(flow, starts[to + 1], specs) && (Shape(flow, starts[to + 1], specs, SpecTable.List) != root || Shape(flow, starts[to + 1], specs, SpecTable.Restart) != null))) to++;
            return new[] { from, to };
        }

        // A list command that gives the list from first to last the first-level value root keeps the lists that touch it
        // apart: when the list right below, or the one right above, has that first-level value too, the later of the two
        // starts a list of its own (SpecTable.Restart), so the shared value never joins them (PR #284 round 3).
        private static void Apart(List<Op> ops, Flow flow, List<int> starts, int first, int last, string root, SpecTable specs)
        {
            var above = first - 1;
            while (above >= 0 && Shape(flow, starts[above], specs, SpecTable.List) != null && !Top(flow, starts[above], specs)) above--;
            if (above >= 0 && Shape(flow, starts[above], specs, SpecTable.List) == root && Shape(flow, starts[first], specs, SpecTable.Restart) == null)
            {
                ops.Add(new SetOp(flow.Path, Math.Max(starts[first], 0), ParaText.End(flow, starts[first], specs), SpecTable.Restart, SpecTable.On));
            }

            if (last + 1 < starts.Count && Shape(flow, starts[last + 1], specs, SpecTable.List) == root && Shape(flow, starts[last + 1], specs, SpecTable.Restart) == null)
            {
                ops.Add(new SetOp(flow.Path, starts[last + 1], ParaText.End(flow, starts[last + 1], specs), SpecTable.Restart, SpecTable.On));
            }
        }

        // After Tab put the first-level list items from first to last deeper: the first first-level item after them (over
        // deeper list items), unless it was handed a restart, starts a list again when it started one before (its list
        // began at it) and would now join the first-level item above the selection (list items between, the same value).
        private static void Boundary(List<Op> ops, Flow flow, List<int> starts, int first, int last, int handed, SpecTable specs)
        {
            var q = last + 1;
            while (q < starts.Count && Shape(flow, starts[q], specs, SpecTable.List) != null && !Top(flow, starts[q], specs)) q++;
            if (q >= starts.Count || q == handed || Shape(flow, starts[q], specs, SpecTable.List) == null) return;
            if (Shape(flow, starts[q], specs, SpecTable.Restart) != null || ListRun(flow, starts, q, specs)[0] != q) return;
            for (var p = first; p <= last; p++) if (Shape(flow, starts[p], specs, SpecTable.List) == null) return;
            var above = first - 1;
            while (above >= 0 && Shape(flow, starts[above], specs, SpecTable.List) != null && !Top(flow, starts[above], specs)) above--;
            if (above < 0 || Shape(flow, starts[above], specs, SpecTable.List) != Shape(flow, starts[q], specs, SpecTable.List)) return;
            Restarting(ops, flow, starts[q], specs);
        }

        // Tab's restart on an item outside the selection, a Set that yields: where another seat's list removal clears it
        // (always sent, Lift and ListStyle), the clear wins in either order, so no hidden restart waits on a non-list
        // paragraph for numbering put back later (PR #284 round 10).
        private static void Restarting(List<Op> ops, Flow flow, int start, SpecTable specs)
        {
            ops.Add(new SetOp(flow.Path, Math.Max(start, 0), ParaText.End(flow, start, specs), SpecTable.Restart, SpecTable.On, true));
        }

        // A paragraph at the first level.
        private static bool Top(Flow flow, int start, SpecTable specs)
        {
            return Shape(flow, start, specs, SpecTable.Level) == null;
        }

        // The list of the nearest list item at level before paragraph p in the same list: walking back over list items, up
        // to one at a lower level (its parent). Null for none.
        private static string Sibling(Flow flow, List<int> starts, int p, int level, SpecTable specs)
        {
            for (; p >= 0; p--)
            {
                var list = Shape(flow, starts[p], specs, SpecTable.List);
                if (list == null) return null;
                var at = SpecTable.LevelOf(Shape(flow, starts[p], specs, SpecTable.Level));
                if (at == level) return list;
                if (at < level) return null;
            }

            return null;
        }

        // A Set of key to value over the paragraph at start, joined to the last one of ops when that ends where it begins
        // with the same key and value.
        private static void Grow(List<Op> ops, Flow flow, int start, string key, string value, SpecTable specs)
        {
            var from = Math.Max(start, 0);
            var to = ParaText.End(flow, start, specs);
            var before = ops.Count > 0 ? (SetOp)ops[ops.Count - 1] : null;
            if (before != null && before.To == from && before.Key == key && before.Value == value) ops[ops.Count - 1] = new SetOp(flow.Path, before.From, to, key, value);
            else ops.Add(new SetOp(flow.Path, from, to, key, value));
        }

        /// <summary>
        /// Moves the paragraphs the selection touches above the paragraph before them, as one
        /// Move. A range that ends at the very start of a paragraph's text leaves it out. At the
        /// top, nothing. The selection travels with them.
        /// </summary>
        public static Edit MoveUp(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            return Move(doc, sel, marks, specs, false);
        }

        /// <summary>As <see cref="MoveUp"/>, below the paragraph after them. At the bottom, nothing.</summary>
        public static Edit MoveDown(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            return Move(doc, sel, marks, specs, true);
        }

        private static Edit Move(Doc doc, Sel sel, Props marks, SpecTable specs, bool down)
        {
            var flow = doc.Open(sel.Path);
            var starts = ParaText.Starts(flow, specs);
            var first = ParaText.IndexAt(starts, sel.From);
            var last = ParaText.IndexAt(starts, sel.To);
            if (sel.From < sel.To && sel.To == starts[last] + 1) last--;
            var next = down ? last + 1 : first - 1;
            var ops = new List<Op>();
            // The -1 line (ParaText.Starts) is an edge: its hidden break would not split it from the line it lands by.
            if (next < 0 || next >= starts.Count || starts[first] < 0 || starts[next] < 0) return new Edit(ops, sel, marks);

            var target = down ? ParaText.End(flow, starts[next], specs) : Math.Max(starts[next], 0);
            var move = new MoveOp(flow.Path, Math.Max(starts[first], 0), ParaText.End(flow, starts[last], specs), target);
            ops.Add(move);
            return new Edit(ops, new Sel(move.MapPoint(sel.Anchor), move.MapPoint(sel.Head)), marks);
        }

        public const string ImageSource = "image source not allowed";
        public const string ImageWidth = "image width not allowed";

        /// <summary>The note when a table would go deeper than <see cref="TableGrid.Deepest"/>.</summary>
        public const string TooDeep = "Tables nest at most 5 deep";

        /// <summary>
        /// An object of <paramref name="type"/> with <paramref name="props"/> at the selection; a
        /// selected range is hidden and the caret goes after the object. Unless
        /// <paramref name="text"/> is null it owns the flow at the selection's path, "/" and its
        /// id, which holds the text. An object <paramref name="alone"/> gets a paragraph of its
        /// own: a break before it when text is ahead of it in its paragraph, and after it when
        /// text follows. A src that is not <see cref="SpecTable.SafeImage"/>, or a width that is not
        /// <see cref="SpecTable.SafeWidth"/>, changes nothing, and the note is
        /// <see cref="ImageSource"/> or <see cref="ImageWidth"/>, as <see cref="Prop"/> refuses them later. A table
        /// deeper than <see cref="TableGrid.Deepest"/> changes nothing, and the note is <see cref="TooDeep"/>.
        /// </summary>
        public static Command Object(string type, string text, Props props = null, bool alone = false)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                if (type == TableGrid.Type && TableGrid.Depth(sel.Path) >= TableGrid.Deepest) return new Edit(new List<Op>(), sel, marks, TooDeep);
                if (props != null && props.Get("src") != null && !SpecTable.SafeImage(props.Get("src"))) return new Edit(new List<Op>(), sel, marks, ImageSource);
                if (props != null && props.Get("width") != null && !SpecTable.SafeWidth(props.Get("width"))) return new Edit(new List<Op>(), sel, marks, ImageWidth);
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var start = starts[ParaText.IndexAt(starts, sel.From)];
                var end = starts[ParaText.IndexAt(starts, sel.To)];
                var before = alone && ParaText.ToVisible(flow, start, sel.From, specs) > 0;
                var after = alone && ParaText.ToVisible(flow, end, sel.To, specs) < ParaText.Text(flow, end, specs).Length;
                var head = ParaText.Head(flow, start, specs);
                var shape = specs.Continued(head < 0 ? Props.Empty : flow.Items[head].Props, true);
                var id = ids.Next();
                var obj = Item.OfObject(id, type, props == null ? Props.Empty : props.Get("alt") == null ? props : props.With("alt", ParaText.Alt(props.Get("alt"))));

                // Each break its own item: a Set changes an item's props in place.
                var edit = Replace(sel, sel.From, before && after ? new[] { Item.OfBreak(shape), obj, Item.OfBreak(shape) } : before ? new[] { Item.OfBreak(shape), obj } : after ? new[] { obj, Item.OfBreak(shape) } : new[] { obj }, specs, ids);
                if (text != null) edit.Ops.Insert(1, new InsertOp(sel.Path + "/" + id, 1, Item.Chars(ParaText.Plain(ParaText.Clean(text)), Props.Empty)));
                return new Edit(edit.Ops, Sel.Caret(sel.Path, sel.From + (before ? 2 : 1)), null);
            };
        }

        /// <summary>
        /// Word's Insert › Equation and Alt+=: an equation of <paramref name="text"/> (LaTeX; "" makes one with no
        /// source yet) at the selection. On a caret in a paragraph with no text it is a Display equation
        /// (<see cref="SpecTable.Display"/>), else inline. Its own flow comes with its first text.
        /// </summary>
        public static Command Equation(string text)
        {
            var inline = Object(Markdown.Equation, text.Length == 0 ? null : text);
            var display = Object(Markdown.Equation, text.Length == 0 ? null : text, Props.Empty.With(SpecTable.Display, SpecTable.On));
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(sel.Path);
                var starts = ParaText.Starts(flow, specs);
                var empty = sel.From == sel.To && ParaText.Text(flow, starts[ParaText.IndexAt(starts, sel.From)], specs).Length == 0;
                return (empty ? display : inline)(doc, sel, marks, specs, ids);
            };
        }

        /// <summary>
        /// Word's Change to Display / Change to Inline on the equation <paramref name="id"/> of the flow at
        /// <paramref name="path"/>: one Set of <see cref="SpecTable.Display"/>. To Display, an equation beside text gets a
        /// paragraph of its own, a break before it and after it as text is there, in the same edit; to Inline, it stays
        /// where it is. The caret goes after the equation. An equation hidden, gone or already so changes nothing.
        /// </summary>
        public static Command Display(string path, string id, bool on)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = doc.Open(path);
                var at = -1;
                for (var i = 0; i < flow.Items.Count; i++) if (flow.Items[i].Kind == ItemKind.Object && flow.Items[i].Id == id && !specs.IsHidden(flow.Items[i].Props)) at = i;
                var ops = new List<Op>();
                if (at < 0 || (flow.Items[at].Props.Get(SpecTable.Display) != null) == on) return new Edit(ops, sel, marks);
                ops.Add(new SetOp(path, at, at + 1, SpecTable.Display, on ? SpecTable.On : null));
                if (!on) return new Edit(ops, sel, marks);

                // The later break first, so the earlier index still holds.
                var starts = ParaText.Starts(flow, specs);
                var start = starts[ParaText.IndexAt(starts, at)];
                var head = ParaText.Head(flow, start, specs);
                var shape = specs.Continued(head < 0 ? Props.Empty : flow.Items[head].Props, true);
                var before = ParaText.ToVisible(flow, start, at, specs) > 0;
                var after = ParaText.ToVisible(flow, start, at + 1, specs) < ParaText.Text(flow, start, specs).Length;
                if (after) ops.Add(new InsertOp(path, at + 1, new[] { Item.OfBreak(shape) }));
                if (before) ops.Add(new InsertOp(path, at, new[] { Item.OfBreak(shape) }));
                return new Edit(ops, Sel.Caret(path, at + (before ? 2 : 1)), null);
            };
        }

        /// <summary>
        /// A table of <paramref name="rows"/> by <paramref name="cols"/>, alone in its paragraph as
        /// a SMILES is: its object, then one Insert of its row and column objects into the
        /// flow it owns. No cell is made: a cell's flow comes with its first text. The caret
        /// goes after the table.
        /// </summary>
        public static Command Table(int rows, int cols)
        {
            var table = Object(TableGrid.Type, null, null, true);
            return (doc, sel, marks, specs, ids) =>
            {
                var edit = table(doc, sel, marks, specs, ids);
                if (edit.Ops.Count == 0) return edit;
                var made = ((InsertOp)edit.Ops[0]).Items;
                string id = null;
                for (var i = 0; i < made.Length; i++) if (made[i].Kind == ItemKind.Object) id = made[i].Id;
                var parts = new Item[rows + cols];
                for (var i = 0; i < parts.Length; i++) parts[i] = Item.OfObject(ids.Next(), i < rows ? TableGrid.Row : TableGrid.Col, Props.Empty);
                edit.Ops.Add(new InsertOp(sel.Path + "/" + id, 1, parts));
                return edit;
            };
        }

        /// <summary>
        /// A blank row above or below the row <paramref name="row"/> of the table whose flow is at
        /// <paramref name="table"/>: one Insert of one row object, beside it in the flow. A row that
        /// is hidden or gone changes nothing. The selection stays.
        /// </summary>
        public static Command AddRow(string table, string row, bool below)
        {
            return Add(table, row, below, TableGrid.Row);
        }

        /// <summary>A blank column left or right of the column <paramref name="col"/>, as <see cref="AddRow"/>.</summary>
        public static Command AddColumn(string table, string col, bool right)
        {
            return Add(table, col, right, TableGrid.Col);
        }

        /// <summary>
        /// Deletes the row <paramref name="row"/> of the table whose flow is at <paramref name="table"/>:
        /// one Set that hides its object. The only row that shows takes the table with it, one Set
        /// on the table's object. The selection stays.
        /// </summary>
        public static Command DeleteRow(string table, string row)
        {
            return Remove(table, row, true);
        }

        /// <summary>Deletes the column <paramref name="col"/>, as <see cref="DeleteRow"/>.</summary>
        public static Command DeleteColumn(string table, string col)
        {
            return Remove(table, col, false);
        }

        public const string MergeText = "Only empty cells can be merged in";
        public const string MergeEdge = "No cell there to merge in";

        /// <summary>
        /// Merges the cell at <paramref name="row"/> and <paramref name="col"/> of the table whose
        /// flow is at <paramref name="table"/> with the row of cells below it, or the column to its
        /// right, across what it spans now: one Set of <see cref="SpecTable.Span"/>
        /// and the column's id on the row, whose value names the new far corner. Refused while a cell
        /// it would cover holds text (<see cref="MergeText"/>), or with no free cell there
        /// (<see cref="MergeEdge"/>): the table's edge, or a cell another merge covers or anchors. The
        /// selection stays.
        /// </summary>
        public static Command Merge(string table, string row, string col, bool down)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var grid = TableGrid.Of(doc, table, specs);
                var r = grid.Rows.IndexOf(row);
                var c = grid.Cols.IndexOf(col);
                var at = Shown(doc, table, row, specs);
                var ops = new List<Op>();
                var last = r < 0 || c < 0 || grid.Down(r, c) == 0 ? -1 : down ? r + grid.Down(r, c) : c + grid.Right(r, c);
                if (last < 0 || last >= (down ? grid.Rows : grid.Cols).Count) return new Edit(ops, sel, marks, MergeEdge);

                var farRow = down ? last : r + grid.Down(r, c) - 1;
                var farCol = down ? c + grid.Right(r, c) - 1 : last;
                string note = null;
                for (var i = down ? last : r; i <= farRow; i++)
                {
                    for (var k = down ? c : last; k <= farCol; k++) note = grid.Down(i, k) * grid.Right(i, k) != 1 ? MergeEdge : note ?? (grid.Text(i, k).Length > 0 ? MergeText : null);
                }

                if (note == null) ops.Add(new SetOp(table, at, at + 1, SpecTable.Span + col, TableGrid.Corner(grid.Rows[farRow], grid.Cols[farCol])));
                return new Edit(ops, sel, marks, note);
            };
        }

        /// <summary>Splits the merge the cell at <paramref name="row"/> and <paramref name="col"/> anchors: one Set that clears its span. A cell with none changes nothing.</summary>
        public static Command Split(string table, string row, string col)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var at = Shown(doc, table, row, specs);
                var ops = new List<Op>();
                if (at >= 0 && doc.Open(table).Items[at].Props.Get(SpecTable.Span + col) != null) ops.Add(new SetOp(table, at, at + 1, SpecTable.Span + col, null));
                return new Edit(ops, sel, marks);
            };
        }

        private static Command Add(string table, string id, bool after, string type)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var at = Shown(doc, table, id, specs);
                var ops = new List<Op>();
                if (at >= 0) ops.Add(new InsertOp(table, after ? at + 1 : at, new[] { Item.OfObject(ids.Next(), type, Props.Empty) }));
                return new Edit(ops, sel, marks);
            };
        }

        private static Command Remove(string table, string id, bool row)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var path = table;
                var at = Shown(doc, table, id, specs);
                var grid = TableGrid.Of(doc, table, specs);
                if (at >= 0 && (row ? grid.Rows : grid.Cols).Count == 1)
                {
                    var cut = table.Length - 1;
                    while (cut > 0 && table[cut] != '/') cut--;
                    path = table.Substring(0, cut);
                    at = Shown(doc, path, table.Substring(cut + 1), specs);
                }

                var ops = new List<Op>();
                if (at >= 0) ops.Add(new SetOp(path, at, at + 1, specs.HideKey(ids.Next()), SpecTable.On));
                return new Edit(ops, sel, marks);
            };
        }

        // The index of the object id that shows in the flow at path, opening no flow; -1 when it is hidden or gone.
        private static int Shown(Doc doc, string path, string id, SpecTable specs)
        {
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                var items = doc.Flows[f].Items;
                for (var i = 0; doc.Flows[f].Path == path && i < items.Count; i++) if (items[i].Kind == ItemKind.Object && items[i].Id == id && !specs.IsHidden(items[i].Props)) return i;
            }

            return -1;
        }

        /// <summary>
        /// Sets <paramref name="key"/> of the shown object <paramref name="id"/> in the flow at
        /// <paramref name="path"/>, as one Set over it; "" takes it off. The value it has, or an
        /// object that is hidden or gone, changes nothing. So does a src that is not
        /// <see cref="SpecTable.SafeImage"/> or a width that is not a whole number from 1 to 2000,
        /// and the note is <see cref="ImageSource"/> or <see cref="ImageWidth"/>. The selection stays.
        /// </summary>
        public static Command Prop(string path, string id, string key, string value)
        {
            var set = key == "alt" ? ParaText.Alt(value) : value == "" ? null : value;
            var wide = set == null || SpecTable.SafeWidth(set);
            var note = key == "src" && !SpecTable.SafeImage(value) ? ImageSource : key == "width" && !wide ? ImageWidth : null;
            return (doc, sel, marks, specs, ids) =>
            {
                var ops = new List<Op>();
                var items = doc.Open(path).Items;
                for (var i = 0; note == null && i < items.Count; i++) if (items[i].Kind == ItemKind.Object && items[i].Id == id && !specs.IsHidden(items[i].Props) && items[i].Props.Get(key) != set) ops.Add(new SetOp(path, i, i + 1, key, set));
                return new Edit(ops, sel, marks, note);
            };
        }

        /// <summary>
        /// Makes the first paragraph of the flow at <paramref name="path"/>, such as a note's,
        /// read <paramref name="text"/>. The selection stays where it is. A flow nobody made, such
        /// as a cell nobody typed in, reads as empty and is not opened here: its Insert opens it on
        /// every seat, and no text makes no op.
        /// </summary>
        public static Command Retext(string path, string text)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var flow = new Flow(path);
                for (var i = 0; i < doc.Flows.Count; i++) if (doc.Flows[i].Path == path) flow = doc.Flows[i];
                var diff = Reconcile.Diff(ParaText.Text(flow, 0, specs), ParaText.Plain(ParaText.Clean(text)));
                return new Edit(Reconcile.ToOps(flow, 0, diff, specs, ids), sel, marks);
            };
        }

        public const string SelectStruck = "Select the struck text to accept or keep it";

        /// <summary>
        /// Accept: an ordinary delete of the struck piece at the caret. Without one, nothing, and
        /// the note <see cref="SelectStruck"/>.
        /// </summary>
        public static Edit Accept(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            var flow = doc.Open(sel.Path);
            return Resolve(flow, Piece(flow, sel, specs), true, sel, specs, ids);
        }

        /// <summary>
        /// Keep: clears the deletes that are struck over the piece at the caret, and their
        /// strikes, so it is plain live text. An older delete inside it has no strike, and stays.
        /// Without a struck piece, nothing, and the note <see cref="SelectStruck"/>.
        /// </summary>
        public static Edit Keep(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids)
        {
            var flow = doc.Open(sel.Path);
            return Resolve(flow, Piece(flow, sel, specs), false, sel, specs, ids);
        }

        /// <summary>
        /// Accept, or else Keep, of the one shown object <paramref name="id"/> in the flow at
        /// <paramref name="path"/>, such as a struck row of a table, and of nothing beside it: in a
        /// table's flow the struck piece can hold a struck column next to the row (lead ruling on
        /// step 2). The selection stays.
        /// </summary>
        public static Command Settle(string path, string id, bool accept)
        {
            return (doc, sel, marks, specs, ids) =>
            {
                var at = Shown(doc, path, id, specs);
                var piece = new Sel(new Pos(path, at, Bias.Before), new Pos(path, at + 1, Bias.Before));
                var edit = at < 0 ? new Edit(new List<Op>(), sel, marks, SelectStruck) : Resolve(doc.Open(path), piece, accept, sel, specs, ids);
                return new Edit(edit.Ops, sel, marks, edit.Note);
            };
        }

        // Accept hides the piece and puts the caret at its start; Keep clears the deletes struck
        // over it, and their strikes. A piece with no struck delete changes nothing, with the note.
        private static Edit Resolve(Flow flow, Sel piece, bool accept, Sel sel, SpecTable specs, Ids ids)
        {
            var keys = Struck(flow, piece, specs);
            var ops = new List<Op>();
            if (keys.Count == 0) return new Edit(ops, sel, null, SelectStruck);
            if (accept)
            {
                ops.Add(new SetOp(flow.Path, piece.From, piece.To, specs.HideKey(ids.Next()), SpecTable.On));
                return new Edit(ops, Sel.Caret(flow.Path, piece.From), null);
            }

            for (var i = 0; i < keys.Count; i++)
            {
                ops.Add(new SetOp(flow.Path, piece.From, piece.To, keys[i], null));
                ops.Add(new SetOp(flow.Path, piece.From, piece.To, specs.PartnerOf(keys[i]), null));
            }

            return new Edit(ops, sel, null);
        }

        // Typing over a selection: an Insert at the selection's start, or at the start of its
        // paragraph (Enter above a paragraph's text), then a Set that hides what it held. Either
        // way the caret goes to the selection's start, after the items.
        private static Edit Replace(Sel sel, int at, Item[] items, SpecTable specs, Ids ids)
        {
            var end = sel.From + items.Length;
            var ops = new List<Op>();
            ops.Add(new InsertOp(sel.Path, at, items));
            if (sel.To > sel.From) ops.Add(new SetOp(sel.Path, end, sel.To + items.Length, specs.HideKey(ids.Next()), SpecTable.On));
            return new Edit(ops, Sel.Caret(sel.Path, end), null);
        }

        private static Edit Hide(Doc doc, Sel sel, int step, SpecTable specs, Ids ids)
        {
            sel = Shrunk(doc.Open(sel.Path).Items, sel, specs);
            var items = doc.Open(sel.Path).Items;
            var from = sel.From;
            var to = sel.To;
            if (from == to)
            {
                // A caret: the nearest item that shows, on the side the key deletes.
                from = step < 0 ? from - 1 : from;
                while (from > 0 && from < items.Count && specs.IsHidden(items[from].Props)) from += step;
                to = from + 1;
            }

            // The flow's first break is never hidden, and nothing lies past the last item. Item 0 is
            // that break unless text was typed ahead of it on the -1 line (ParaText.Starts):
            // that text is hidden as any other is.
            if (from < 1 && (items[0].Kind == ItemKind.Break || specs.IsHidden(items[0].Props))) from = 1;
            from = from < 0 ? 0 : from;
            to = to > items.Count ? items.Count : to;

            // A locked block goes whole, with its break. A key on the break beside a block that stands
            // alone (a locked block, a table, a SMILES) never joins text into its paragraph, which the
            // Markdown writer would then leave the block out of; and a caret just beside one in its own
            // paragraph never deletes it at once: either selects the block, and the next press deletes
            // it (as editors treat images). A break whose paragraph shows nothing joins no text: it goes,
            // beside a block too. Another seat's undo may later show text there again, beside the block: the
            // Markdown writer writes a locked block apart from it (PR #249 review). The flow's first break
            // stays, so there the next block's break goes instead.
            var lone = to == from + 1 && items[from].Kind == ItemKind.Break;
            var shown = lone ? Shown(items, from, specs) : -1;
            var bare = lone && (shown >= items.Count || items[shown].Kind == ItemKind.Break);
            var beside = lone ? (bare ? -1 : BlockBeside(items, from, shown, specs)) : to == from + 1 && sel.From == sel.To && Alone(items[from], specs) ? from : -1;
            if (beside >= 0) return new Edit(new List<Op>(), new Sel(new Pos(sel.Path, beside, Bias.Before), new Pos(sel.Path, beside + 1, Bias.Before)), null);
            if (from > 1 && from < to && Locked(items[from], specs) && items[from - 1].Kind == ItemKind.Break) from--;
            if (from == 1 && from < to && Locked(items[1], specs) && to < items.Count && items[to].Kind == ItemKind.Break) to++;
            var ops = new List<Op>();
            if (from < to && !bare && Borders(items, from, to, specs)) return new Edit(ops, sel, null, LockedSelection);
            if (from < to) ops.Add(new SetOp(sel.Path, from, to, specs.HideKey(ids.Next()), SpecTable.On));
            return new Edit(ops, Sel.Caret(sel.Path, from), null);
        }

        /// <summary>
        /// True when the selection holds a locked block, or is a range beside one it leaves, so the
        /// text around would join its lines: typing, a paste or a cut over it does nothing.
        /// </summary>
        public static bool HoldsLocked(Flow flow, Sel sel, SpecTable specs)
        {
            sel = Shrunk(flow.Items, sel, specs);
            for (var k = sel.From; k < sel.To; k++) if (Locked(flow.Items[k], specs)) return true;
            return sel.To > sel.From && Borders(flow.Items, sel.From, sel.To, specs);
        }

        // A range that ends at a locked block's paragraph, as a triple-click on the one above leaves
        // it, or starts just past it, without the break between: the user meant the text.
        // A range of that break alone stays, for the pick or the refusal.
        private static Sel Shrunk(List<Item> items, Sel sel, SpecTable specs)
        {
            var to = sel.To - 1 > sel.From && sel.To < items.Count && Locked(items[sel.To], specs) && items[sel.To - 1].Kind == ItemKind.Break ? sel.To - 1 : sel.To;
            var from = sel.From + 1 < to && sel.From > 0 && Locked(items[sel.From - 1], specs) && items[sel.From].Kind == ItemKind.Break ? sel.From + 1 : sel.From;
            return from == sel.From && to == sel.To ? sel : new Sel(new Pos(sel.Path, from, Bias.Before), new Pos(sel.Path, to, Bias.Before));
        }

        // True when the first item that shows before from, or at or after to, is a locked block.
        private static bool Borders(List<Item> items, int from, int to, SpecTable specs)
        {
            while (from > 0 && specs.IsHidden(items[from - 1].Props)) from--;
            while (to < items.Count && specs.IsHidden(items[to].Props)) to++;
            return (from > 0 && Locked(items[from - 1], specs)) || (to < items.Count && Locked(items[to], specs));
        }

        // A locked object that shows: a block of a file the editor would misread (raw).
        private static bool Locked(Item item, SpecTable specs)
        {
            return item.Kind == ItemKind.Object && item.Props.Get(SpecTable.Locked) != null && !specs.IsHidden(item.Props);
        }

        // An object that shows and is written only alone in its paragraph: a locked block, a table, a SMILES, a horizontal line.
        private static bool Alone(Item item, SpecTable specs)
        {
            return Locked(item, specs) || (item.Kind == ItemKind.Object && !specs.IsHidden(item.Props) && (item.Type == TableGrid.Type || item.Type == "smiles" || item.Type == Markdown.Rule));
        }

        // The first item that shows after at; items.Count for none.
        private static int Shown(List<Item> items, int at, SpecTable specs)
        {
            var next = at + 1;
            while (next < items.Count && specs.IsHidden(items[next].Props)) next++;
            return next;
        }

        // The block (Alone) that hiding the break at would join text onto: the first item that shows after the break
        // (next, from Shown), or the last before it, the flow's first block too (index 1). -1 for none.
        private static int BlockBeside(List<Item> items, int at, int next, SpecTable specs)
        {
            if (next < items.Count && Alone(items[next], specs)) return next;
            var before = at - 1;
            while (before > 0 && specs.IsHidden(items[before].Props)) before--;
            return before >= 0 && Alone(items[before], specs) ? before : -1;
        }

        // A paragraph property of the paragraph at start, from the item that holds its shape (ParaText.Head).
        private static string Shape(Flow flow, int start, SpecTable specs, string key)
        {
            var head = ParaText.Head(flow, start, specs);
            return head < 0 ? null : flow.Items[head].Props.Get(key);
        }

        // The pending marks, or else the look at the selection.
        private static Props Look(Flow flow, Sel sel, Props marks, SpecTable specs)
        {
            return marks != null ? marks : ParaText.Look(flow, sel.From, sel.To, specs);
        }

        // The piece at the caret: the items around it, both ways, up to the nearest live one.
        // Struck text and the hidden items inside it are one piece, across paragraphs too.
        private static Sel Piece(Flow flow, Sel sel, SpecTable specs)
        {
            var from = sel.Head.Offset;
            var to = from;
            while (from > 0 && !IsLive(flow.Items[from - 1], specs)) from--;
            while (to < flow.Items.Count && !IsLive(flow.Items[to], specs)) to++;
            return new Sel(new Pos(flow.Path, from, Bias.Before), new Pos(flow.Path, to, Bias.Before));
        }

        private static bool IsLive(Item item, SpecTable specs)
        {
            return !specs.IsHidden(item.Props) && !specs.IsStruck(item.Props);
        }

        // The deletes the items of the piece are struck by, each once. None when all of it is hidden.
        private static List<string> Struck(Flow flow, Sel piece, SpecTable specs)
        {
            var keys = new List<string>();
            for (var i = piece.From; i < piece.To; i++)
            {
                var struck = specs.StruckBy(flow.Items[i].Props);
                for (var k = 0; k < struck.Count; k++)
                {
                    if (keys.IndexOf(struck[k]) < 0) keys.Add(struck[k]);
                }
            }

            return keys;
        }

        // True when some text of the selection does not have the property.
        private static bool Lacks(Flow flow, Sel sel, string key, SpecTable specs)
        {
            for (var i = sel.From; i < sel.To; i++)
            {
                if (ParaText.IsText(flow.Items[i], specs) && flow.Items[i].Props.Get(key) == null) return true;
            }

            return false;
        }
    }
}
