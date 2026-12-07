namespace Editor.Tests.Shared
{
    using System;

    /// <summary>
    /// xorshift32 (13, 17, 5) for seeded fuzz runs. Only shifts, xor, masks and a remainder of a
    /// non-negative number, all on 32-bit ints, so .NET and JavaScript give the same numbers.
    /// </summary>
    public sealed class Rng
    {
        private int state;

        public Rng(int seed)
        {
            if (seed == 0) throw new ArgumentException("An xorshift seed of 0 only ever gives 0.");
            this.state = seed;
        }

        /// <summary>The next number, from 0 to <paramref name="n"/> - 1.</summary>
        public int Next(int n)
        {
            // .NET throws on % 0; JavaScript gives NaN.
            if (n <= 0) throw new ArgumentException("n must be 1 or more.");

            var x = this.state;
            x ^= x << 13;
            // A logical shift right by 17: C# 8 has no >>>, and a uint cast may not survive NScript.
            x ^= (x >> 17) & 0x7FFF;
            x ^= x << 5;
            this.state = x;

            // x is a signed 32-bit pattern; without the mask the remainder could be negative.
            return (x & 0x7FFFFFFF) % n;
        }
    }
}
