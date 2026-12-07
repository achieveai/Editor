namespace Editor.Core.NetTests
{
    using Editor.Core.Model;
    using Editor.Tests.Shared;
    using Xunit;

    // Environment checks: Core's sources and the shared test code compile and run on .NET.
    public class ProbeTests
    {
        [Fact]
        [Trait("Priority", "P0")]
        public void Props_sets_gets_removes_and_stays_in_ordinal_order()
        {
            var props = Props.Empty.With("b", "2").With("a", "1").With("B", "3").With("a", "one");

            Assert.Equal(3, props.Count);
            Assert.Equal("B", props.KeyAt(0));
            Assert.Equal("a", props.KeyAt(1));
            Assert.Equal("b", props.KeyAt(2));
            Assert.Equal("3", props.ValueAt(0));
            Assert.Equal("one", props.ValueAt(1));
            Assert.Equal("2", props.ValueAt(2));
            Assert.Equal("one", props.Get("a"));
            Assert.Null(props.Get("c"));

            var removed = props.With("a", null);

            Assert.Equal(2, removed.Count);
            Assert.Equal("B", removed.KeyAt(0));
            Assert.Equal("b", removed.KeyAt(1));
            Assert.Null(removed.Get("a"));
            Assert.Equal("one", props.Get("a"));
            Assert.Equal(0, Props.Empty.Count);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Rng_seed_1_gives_the_reference_numbers_below_1000()
        {
            // Marsaglia's xorshift32 (13, 17, 5) from seed 1, each word masked to 31 bits, then % 1000.
            // Words 3, 5 and 10 have the top bit set. The browser run of Rng must give the same ten.
            var expected = new[] { 369, 689, 813, 695, 585, 504, 482, 210, 29, 284 };

            var rng = new Rng(1);
            var actual = new int[expected.Length];
            for (var i = 0; i < actual.Length; i++) actual[i] = rng.Next(1000);

            Assert.Equal(expected, actual);
        }
    }
}
