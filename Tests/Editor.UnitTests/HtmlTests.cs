namespace Editor.UnitTests
{
    using Editor.Control.Dom;
    using Editor.Tests.Shared;
    using SunlightUnit;

    /// <summary>The page reads HTML with the browser's own parser (DomMarkup).</summary>
    [TestFixture]
    public class HtmlTests
    {
        // The HtmlLaw seeds, which Editor.Core.NetTests runs through AngleSharp, here
        // through DOMParser. Fails if DomMarkup names a node unlike the reader expects (not lower
        // case, or text not "#text"), gives an attribute wrongly, or if DOMParser reads the
        // writer's text unlike AngleSharp does: the page's Edits would then be refused or change
        // text they should not.
        [Test]
        public static void The_browsers_parser_reads_back_what_the_writer_wrote(Assert assert)
        {
            for (var seed = 1; seed <= HtmlLaw.Seeds; seed++)
            {
                var fault = HtmlLaw.Check(DomMarkup.Parse, seed);
                if (fault != null)
                {
                    assert.IsTrue(false, fault);
                    return;
                }
            }

            assert.IsTrue(true, HtmlLaw.Seeds + " seeds read back through DOMParser");
        }

        // G1 (Tests/Shared/Goldens.cs), the case Editor.Core.NetTests checks through AngleSharp, here
        // through DOMParser, and so through NScript's compiled Core: the same text and the same
        // dump. Fails if the browser parses the writer's text unlike AngleSharp, or the compiled
        // Core writes or reads otherwise than .NET (string, number or list behaviour).
        [Test]
        public static void G1_reads_back_the_same_through_the_browsers_parser(Assert assert)
        {
            var fault = Goldens.CheckG1(DomMarkup.Parse);
            assert.IsTrue(fault == null, fault ?? "G1 writes and reads back exactly");
        }

        // G4, the two real Chromium copies Editor.Core.NetTests reads through AngleSharp, here
        // through DOMParser, as the page reads a paste. Fails if the browser's parser or the
        // compiled Core reads a real copy otherwise than the Tester saw it pasted.
        [Test]
        public static void G4_real_web_copies_read_the_same_through_the_browsers_parser(Assert assert)
        {
            var fault = Goldens.CheckG4(DomMarkup.Parse);
            assert.IsTrue(fault == null, fault ?? "W1 and W2 read as the Tester saw them pasted");
        }

        // The equation goldens (Tests/Shared/MathGoldens.cs) through DOMParser and NScript's compiled Core. Fails if the
        // browser parses MathML or Word's OMML (with its prefixed tags and self-closed elements opened by OpenTags)
        // unlike AngleSharp, or if the compiled Core folds a math letter (a surrogate pair) or writes LaTeX otherwise
        // than .NET.
        [Test]
        public static void Equation_markup_gives_the_same_LaTeX_through_the_browsers_parser(Assert assert)
        {
            var fault = MathGoldens.Check(DomMarkup.Parse);
            assert.IsTrue(fault == null, fault ?? "MathML and OMML give their LaTeX");
        }
    }
}
