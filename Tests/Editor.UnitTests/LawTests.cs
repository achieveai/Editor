namespace Editor.UnitTests
{
    using System;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>
    /// The laws on the compiled JavaScript: the seeded runs Editor.Core.NetTests makes on .NET,
    /// and the patch law, which needs a DOM. A failure names its seed.
    /// </summary>
    [TestFixture]
    public class LawTests
    {
        [Test]
        public static void Order_law_every_seat_ends_with_the_authoritys_document_whatever_order_the_batches_arrive_in(Assert assert)
        {
            Holds(assert, 60, seed => Laws.Order(seed, 100, Laws.Whole));
        }

        [Test]
        public static void Op_laws_an_insert_or_a_set_and_then_its_inverse_leave_the_same_visible_document(Assert assert)
        {
            Holds(assert, 40, seed => Laws.Ops(seed));
        }

        [Test]
        public static void Crossing_law_two_lists_with_paragraph_moves_end_the_same_in_either_order(Assert assert)
        {
            Holds(assert, 200, seed => Laws.Crossing(seed));
        }

        [Test]
        public static void Undo_law_when_every_seat_takes_back_all_it_typed_the_live_text_is_the_text_the_document_started_with(Assert assert)
        {
            Holds(assert, 60, seed => Laws.Undo(seed));
        }

        [Test]
        public static void Hold_law_a_seat_that_holds_and_reads_at_random_ends_with_the_authoritys_document(Assert assert)
        {
            Holds(assert, 60, seed => Laws.Hold(seed));
        }

        [Test]
        public static void Patch_law_after_every_change_each_editor_shows_a_fresh_render_of_its_document(Assert assert)
        {
            Holds(assert, 20, seed => Patch(seed));
        }

        // PR #229 review: the patch law passed with no redraw reported, so a view that never
        // redrew, or a watcher that heard nothing, checked nothing. Stage.Silent names an editor
        // that reported only at its mount. Fails if it stays quiet about that editor, or still
        // names it once an edit has redrawn it.
        [Test]
        public static void Patch_law_watcher_fails_when_no_redraw_was_reported(Assert assert)
        {
            var stage = new Stage();
            var seat = new Session("A", "user-A", new Doc(), 0, SpecTable.Standard());
            stage.Mount(seat);
            var quiet = stage.Silent();
            seat.ReadBack(Doc.Body, 0, "a", 1);
            var heard = stage.Silent();
            stage.Clear();
            assert.Equal(quiet, "seat A: no redraw was reported", "a mount alone is no redraw");
            assert.IsTrue(heard == null, "an edit's redraw is reported: " + heard);
            assert.IsTrue(stage.Fault == null, "the redraw is a fresh render: " + stage.Fault);
        }

        // The order law's run, with an editor mounted on every seat before the first step.
        private static string Patch(int seed)
        {
            var stage = new Stage();
            Laws.Run(seed, 100, Laws.Whole, relay => stage.MountAll(relay));
            stage.Clear();
            var fault = stage.Fault ?? stage.Silent();
            return fault == null ? null : "patch law, seed " + seed.ToString() + ": " + fault;
        }

        private static void Holds(Assert assert, int seeds, Func<int, string> law)
        {
            string broke = null;
            for (var seed = 1; seed <= seeds && broke == null; seed++) broke = law(seed);
            assert.IsTrue(broke == null, broke == null ? "holds for seeds 1 to " + seeds.ToString() : broke);
        }
    }
}
