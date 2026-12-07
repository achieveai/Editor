namespace Editor.Core.Ops
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>Lists of ops, in the order they apply.</summary>
    public static class OpLists
    {
        /// <summary>
        /// Two lists written on the same document cross: each is made current over the other.
        /// <paramref name="first"/> comes first in the final order. It is returned as it applies
        /// once <paramref name="later"/> is in; <paramref name="laterOut"/> receives later as it
        /// applies once first is in. The authority and every seat call this the same way round,
        /// with the committed ops first, so they all get the same ops.
        /// </summary>
        public static List<Op> Cross(List<Op> first, List<Op> later, List<Op> laterOut, SpecTable specs)
        {
            return Cross(first, later, laterOut, specs, 0);
        }

        // The guard: rules that never settle keep crossing without growing, or grow
        // without end. Either shows as this error, naming the two list sizes, not as a hang.
        private static List<Op> Cross(List<Op> first, List<Op> later, List<Op> laterOut, SpecTable specs, int depth)
        {
            var sizes = first.Count.ToString() + " ops over " + later.Count.ToString();
            if (depth > 64) throw new NotSupportedException("Cross did not settle: " + sizes + ", 64 deep.");

            var given = laterOut.Count;
            var result = new List<Op>();
            if (first.Count == 0 || later.Count == 0)
            {
                result.AddRange(first);
                laterOut.AddRange(later);
            }
            else if (first.Count == 1 && later.Count == 1)
            {
                result.AddRange(first[0].Rebase(later[0], true, specs));
                laterOut.AddRange(later[0].Rebase(first[0], false, specs));
            }
            else if (first.Count > 1)
            {
                // One half of first crosses, then the other half meets later as the first half left it.
                var half = first.Count >> 1;
                var carried = new List<Op>();
                result.AddRange(Cross(Part(first, 0, half), later, carried, specs, depth + 1));
                result.AddRange(Cross(Part(first, half, first.Count), carried, laterOut, specs, depth + 1));
            }
            else
            {
                // The one op crosses half of later, then what it became crosses the other half.
                var half = later.Count >> 1;
                var carried = Cross(first, Part(later, 0, half), laterOut, specs, depth + 1);
                result.AddRange(Cross(carried, Part(later, half, later.Count), laterOut, specs, depth + 1));
            }

            var made = result.Count + laterOut.Count - given;
            if (made > 8 * (first.Count + later.Count) + 8) throw new NotSupportedException("Cross did not settle: " + sizes + " gave " + made.ToString() + ".");
            return result;
        }

        /// <summary>
        /// Adds an op to the end of a list. An insert that carries on where the last insert
        /// ended joins it, so a typed word is one op.
        /// </summary>
        public static void Append(List<Op> ops, Op op)
        {
            var last = ops.Count > 0 ? ops[ops.Count - 1] as InsertOp : null;
            var next = op as InsertOp;
            if (last == null || next == null || next.Path != last.Path || next.At != last.To)
            {
                ops.Add(op);
                return;
            }

            var items = new Item[last.Items.Length + next.Items.Length];
            for (var i = 0; i < items.Length; i++)
            {
                items[i] = i < last.Items.Length ? last.Items[i] : next.Items[i - last.Items.Length];
            }

            ops[ops.Count - 1] = new InsertOp(last.Path, last.At, items);
        }

        /// <summary>The same ops, with every Set as one that yields.</summary>
        public static List<Op> Yielding(List<Op> ops)
        {
            var result = new List<Op>();
            for (var i = 0; i < ops.Count; i++)
            {
                var set = ops[i] as SetOp;
                result.Add(set == null ? ops[i] : set.Yielding());
            }

            return result;
        }

        private static List<Op> Part(List<Op> ops, int from, int to)
        {
            var part = new List<Op>();
            for (var i = from; i < to; i++) part.Add(ops[i]);
            return part;
        }
    }
}
