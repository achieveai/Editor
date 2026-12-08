namespace Editor.UnitTests
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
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
            assert.Equal(Laws.Print(Laws.PrintSeed), Laws.Printed, "the print of the document seed " + Laws.PrintSeed + " ends with");
        }

        // A number joined to a string is boxed. Before NScript 1.1.23 (achieveai/NScript#164) the box
        // printed as a number only while some code in the bundle called int.ToString(), and every
        // id came out as "[object Object]".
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

        // Core sorts prop keys and flow paths with string.CompareOrdinal (NScript 1.1.23,
        // achieveai/NScript#166), by UTF-16 unit as on .NET: capitals before small letters, a prefix first.
        [Test]
        public static void CompareOrdinal_orders_by_unit_as_on_dotnet(Assert assert)
        {
            assert.IsTrue(string.CompareOrdinal("B", "a") < 0, "B before a");
            assert.IsTrue(string.CompareOrdinal("a", "ab") < 0, "a before ab");
            assert.IsTrue(string.CompareOrdinal("b", "a") > 0, "b after a");
            assert.Equal(string.CompareOrdinal("a", "a"), 0, "a equals a");
            assert.Equal(int.MaxValue, 2147483647, "int.MaxValue has its value");
        }

        // DocJson throws a FormatException, caught by its type with its message (achieveai/NScript#167:
        // before 1.1.23 a subclass lost its message in the browser).
        [Test]
        public static void DocJson_refuses_a_non_dump_with_a_FormatException_and_its_message(Assert assert)
        {
            var message = "";
            try
            {
                DocJson.Read("{}");
            }
            catch (FormatException error)
            {
                message = error.Message;
            }

            assert.IsTrue(message.IndexOf("Not a document dump") == 0, "the message names the refusal: " + message);
        }

        // Session.Run passes an error it does not handle on with a bare throw; the caller gets the
        // very object the handler threw, its type and message intact.
        [Test]
        public static void A_throw_in_a_changed_handler_reaches_the_caller_as_thrown(Assert assert)
        {
            var relay = new Relay("", 1);
            var seat = relay.Seats[0];
            var thrown = new InvalidOperationException("the view failed");
            Action<Touched> fail = touched => { throw thrown; };
            seat.Changed += fail;
            InvalidOperationException caught = null;
            try
            {
                seat.Execute(Commands.Type("a"), Origins.Typed);
            }
            catch (InvalidOperationException error)
            {
                caught = error;
            }
            finally
            {
                seat.Changed -= fail;
            }

            assert.IsTrue((object)caught == (object)thrown, "the handler's own error object");
            assert.Equal(caught == null ? "" : caught.Message, "the view failed", "with its message");
        }

        // A DOM element type as a generic argument loads (achieveai/NScript#165: before 1.1.23
        // List<TextAreaElement> threw a ReferenceError when the bundle loaded).
        [Test]
        public static void A_list_of_textareas_holds_textareas(Assert assert)
        {
            var boxes = new List<TextAreaElement>();
            boxes.Add((TextAreaElement)Window.Instance.Document.CreateElement("textarea"));
            boxes[0].Value = "x";
            assert.Equal(boxes[0].Value, "x", "the textarea's value through the typed list");
        }
    }
}
