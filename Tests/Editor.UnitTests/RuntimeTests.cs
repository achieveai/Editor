namespace Editor.UnitTests
{
    using Editor.Core.Commands;
    using Editor.Core.Ops;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>
    /// The fuzz does the same run in the browser as on .NET: the same numbers from a seed, and
    /// the same document at the end of a seeded run.
    /// </summary>
    [TestFixture]
    public class RuntimeTests
    {
        [Test]
        public static void Rng_gives_the_numbers_it_gives_on_dotnet(Assert assert)
        {
            var rng = new Rng(1);
            var numbers = "";
            for (var i = 0; i < 10; i++) numbers += (i == 0 ? "" : ", ") + rng.Next(1000).ToString();
            assert.Equal(numbers, "369, 689, 813, 695, 585, 504, 482, 210, 29, 284", "seed 1, ten numbers below 1000");
        }

        [Test]
        public static void A_seeded_run_ends_with_the_document_it_ends_with_on_dotnet(Assert assert)
        {
            assert.Equal(Laws.Print(Laws.PrintSeed), Laws.Printed, "the print of the document seed " + Laws.PrintSeed.ToString() + " ends with");
        }

        // A number joined to a string is boxed, and the box prints as a number only while some
        // code in the bundle calls int.ToString(). Every id came out as "[object Object]".
        [Test]
        public static void A_seat_numbers_its_ids_and_its_batches(Assert assert)
        {
            var ids = new Ids("A");
            assert.Equal(ids.Next() + " " + ids.Next(), "A.1 A.2", "two ids from one seat");

            var relay = new Relay("", 1);
            var seat = relay.Seats[0];
            seat.Execute(Commands.Type("a"), Origins.Typed);
            var first = seat.InFlight;
            relay.Drain();
            seat.Execute(Commands.Type("b"), Origins.Typed);
            assert.Equal(first + " " + seat.InFlight, "A#1 A#2", "two batches from one seat");
        }
    }
}
