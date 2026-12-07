namespace Editor.Core.NetTests
{
    using System;
    using Editor.Core.Formats;
    using Editor.Tests.Shared;
    using Xunit;

    // The laws, as fuzz over fixed seeds: the runs live in Tests/Shared, so the browser runs the
    // same ones. A failure names its seed. The seeds here keep each fact well under a second.
    // EDITOR_FUZZ_SEEDS=<n> is the big run: seeds 1 to n in every fact, and long streams of
    // about 500 ops a seat.
    public class LawTests
    {
        private static readonly string Big = FuzzSeeds.Big;

        [Fact]
        [Trait("Priority", "P0")]
        public void Order_law_every_seat_ends_with_the_authoritys_document_whatever_order_the_batches_arrive_in()
        {
            Holds(1, 60, seed => Laws.Order(seed, 100, Laws.Whole));
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void Order_law_holds_for_long_streams_with_a_slow_seat()
        {
            // Seed 15 has three seats, and the first one is slow. 1,500 steps is about 320 to 430
            // ops a seat; the big run's 2,400 steps is about 490 to 630.
            Holds(15, 15, seed => Laws.Order(seed, string.IsNullOrEmpty(Big) ? 1500 : 2400, 6));
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Op_laws_an_insert_or_a_set_and_then_its_inverse_leave_the_same_visible_document()
        {
            Holds(1, 40, Laws.Ops);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Crossing_law_two_lists_with_paragraph_moves_end_the_same_in_either_order()
        {
            Holds(1, 200, Laws.Crossing);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Undo_law_when_every_seat_takes_back_all_it_typed_the_live_text_is_the_text_the_document_started_with()
        {
            Holds(1, 60, Laws.Undo);
        }

        [Fact]
        [Trait("Priority", "P0")]
        public void Hold_law_a_seat_that_holds_and_reads_at_random_ends_with_the_authoritys_document()
        {
            Holds(1, 60, Laws.Hold);
        }

        // PR #229 review (LawTests.cs:19): the seeded runs wrote dumps but never read one back. Each
        // order-law run's document is what a new tab loads: its dump reads back (DocJson) as the
        // same document. Fails if DocJson refuses a document the seats made, or reads it otherwise.
        [Fact]
        [Trait("Priority", "P1")]
        public void Every_seeded_documents_dump_reads_back_as_the_same_document()
        {
            Holds(1, 60, seed =>
            {
                try
                {
                    var dump = DocDump.Write(Laws.Run(seed, 100, Laws.Whole, null).Authority.Doc);
                    return DocDump.Write(DocJson.Read(dump)) == dump ? null : "seed " + seed.ToString() + ": the dump reads back as another document";
                }
                catch (Exception error)
                {
                    return "seed " + seed.ToString() + ": " + error.Message;
                }
            });
        }

        [Fact]
        [Trait("Priority", "P1")]
        public void A_seeded_run_ends_with_the_document_it_ends_with_in_the_browser()
        {
            Assert.Equal(Laws.Printed, Laws.Print(Laws.PrintSeed));
        }

        // PR #229 review: EDITOR_FUZZ_SEEDS=0 (or less) made every fuzz fact pass without running a
        // seed. Fails if FuzzSeeds.Count takes 0 or a negative count, or no longer gives a fact its
        // own count when the variable is unset.
        [Fact]
        [Trait("Priority", "P1")]
        public void A_fuzz_seed_count_of_0_or_less_is_refused()
        {
            Assert.Throws<ArgumentException>(() => FuzzSeeds.Count("0", 60));
            Assert.Throws<ArgumentException>(() => FuzzSeeds.Count("-5", 60));
            Assert.Equal(60, FuzzSeeds.Count(null, 60));
            Assert.Equal(60, FuzzSeeds.Count("", 60));
            Assert.Equal(7, FuzzSeeds.Count("7", 60));
        }

        private static void Holds(int from, int to, Func<int, string> law)
        {
            if (!string.IsNullOrEmpty(Big))
            {
                from = 1;
                to = FuzzSeeds.Count(Big, to);
            }

            for (var seed = from; seed <= to; seed++) Assert.Null(law(seed));
        }
    }
}
