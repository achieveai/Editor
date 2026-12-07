namespace Editor.Core.NetTests
{
    using System;

    // EDITOR_FUZZ_SEEDS=<n>, the big run of every fuzz fact: seeds 1 to n.
    internal static class FuzzSeeds
    {
        public static readonly string Big = Environment.GetEnvironmentVariable("EDITOR_FUZZ_SEEDS");

        // How many seeds a fuzz fact runs: its own count when the value is unset, else the value.
        // 0 or less is refused, loudly: a run of no seed passes every law. Text that is not a whole
        // number throws too (int.Parse).
        public static int Count(string value, int own)
        {
            if (string.IsNullOrEmpty(value)) return own;
            var count = int.Parse(value);
            if (count < 1) throw new ArgumentException("EDITOR_FUZZ_SEEDS is " + value + ": a fuzz run needs 1 seed or more.");
            return count;
        }
    }
}
