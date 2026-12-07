namespace Editor.UnitTests
{
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>The page's Markdown is NScript's compiled Core.</summary>
    [TestFixture]
    public class MarkdownTests
    {
        // G2 (Tests/Shared/Goldens.cs), the case Editor.Core.NetTests checks on .NET, here through
        // NScript's compiled Core: the same text, the same loss lines and the same dump. Fails if
        // the compiled Core writes or reads Markdown otherwise than .NET (string, number or list
        // behaviour).
        [Test]
        public static void G2_writes_and_reads_back_the_same_in_the_compiled_Core(Assert assert)
        {
            var fault = Goldens.CheckG2();
            assert.IsTrue(fault == null, fault ?? "G2 writes and reads back exactly");
        }

        // Goldens.ObjectCases and the reader side of SafeImage through the
        // compiled Core (Goldens.CheckObjects). Fails if the compiled Core writes, escapes or
        // reads an object otherwise than .NET: the $ rule's string scans, the fence's lines, a
        // number in a loss line, or an Edit's guard over the objects.
        [Test]
        public static void Objects_write_and_read_back_the_same_in_the_compiled_Core(Assert assert)
        {
            var fault = Goldens.CheckObjects();
            assert.IsTrue(fault == null, fault ?? "objects write, read back and take an Edit elsewhere exactly");
        }
    }
}
