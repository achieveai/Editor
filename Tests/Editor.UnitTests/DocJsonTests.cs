namespace Editor.UnitTests
{
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>The page's DocJson and DocDump are NScript's compiled Core.</summary>
    [TestFixture]
    public class DocJsonTests
    {
        // G5 (Tests/Shared/Goldens.cs), the case Editor.Core.NetTests checks on .NET, here through
        // NScript's compiled Core: the same dump, read back to the same document, and another
        // writer's escapes read as it too. Fails if the compiled Core escapes, reads a \u's hex
        // digits or turns a code into a character otherwise than .NET.
        [Test]
        public static void G5_reads_back_the_same_in_the_compiled_Core(Assert assert)
        {
            var fault = Goldens.CheckG5();
            assert.IsTrue(fault == null, fault ?? "G5 writes, reads and writes back exactly");
        }
    }
}
