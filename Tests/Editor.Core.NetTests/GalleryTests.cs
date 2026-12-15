namespace Editor.Core.NetTests
{
    using Editor.Core.Formats;
    using Xunit;

    // Contract "the popover's Symbols and Templates": each equation symbol has a LaTeX command (so LaTeX mode types one,
    // not the character); each template marks at most one pick, in both its forms, which then select the same thing
    // (θ in Equation mode, \theta in LaTeX);
    // a SMILES molecule replaces the source and a group goes in at the caret. That an equation template's two forms read
    // as the same LaTeX needs Word's linear reader, in the browser: EditorKeyboardE2ETests checks it.
    public class GalleryTests
    {
        // Fails if a symbol is added that MathTex cannot spell (LaTeX mode would put the bare character in the source),
        // or the table loses one.
        [Fact]
        [Trait("Priority", "P1")]
        public void Every_equation_symbol_types_a_latex_command()
        {
            var count = 0;
            foreach (var group in Galleries.EquationSymbols())
            {
                foreach (var symbol in group.Entries)
                {
                    count++;
                    Assert.NotEqual(symbol.Text, symbol.Tex);
                    Assert.Equal(MathTex.Command(symbol.Text), symbol.Tex);
                }
            }

            Assert.True(count > 90, count + " symbols");
            Assert.Equal("\\alpha", MathTex.Command("α"));
            Assert.Equal("q", MathTex.Command("q"));
        }

        // Fails if a template marks two picks, a pick in one form and not the other, or picks that differ between
        // the forms (typing would replace different things in Equation and LaTeX mode); or if the pick positions move.
        [Fact]
        [Trait("Priority", "P1")]
        public void Each_template_picks_the_same_text_in_both_forms()
        {
            foreach (var group in Galleries.EquationTemplates())
            {
                foreach (var entry in group.Entries)
                {
                    Assert.True(MathTex.Command(Picked(entry.Text)) == Picked(entry.Tex), entry.Name);
                    Assert.True(Marks(entry.Text) <= 1 && Marks(entry.Tex) <= 1, entry.Name);

                    // #273 review: a pick glued to a command word (\sin‹\theta›) makes typed x read \sinx, no command.
                    var pick = entry.Tex.IndexOf('‹');
                    var word = pick;
                    while (word > 0 && char.IsLetter(entry.Tex[word - 1])) word--;
                    Assert.False(pick > 0 && word > 0 && word < pick && entry.Tex[word - 1] == '\\', entry.Name + ": " + entry.Tex);
                }
            }

            Assert.Equal(new[] { 1, 2 }, GalleryEntry.Put("(‹a›)/(b)"));
            Assert.Equal("(a)/(b)", GalleryEntry.Plain("(‹a›)/(b)"));
            Assert.Equal(new[] { 1, 1 }, GalleryEntry.Put("(‹›)"));
            Assert.Equal(new[] { 5, 5 }, GalleryEntry.Put("E=mc^"));
        }

        // Fails if molecules stop replacing the source or groups stop going in at the caret.
        [Fact]
        [Trait("Priority", "P1")]
        public void Smiles_molecules_replace_the_source_and_groups_go_in_at_the_caret()
        {
            var groups = Galleries.SmilesTemplates();
            Assert.True(groups[0].Whole);
            Assert.False(groups[1].Whole);
            Assert.Contains(groups[0].Entries, e => e.Name == "Benzene" && e.Text == "c1ccccc1" && e.Tex == null);
        }

        private static string Picked(string text)
        {
            var at = GalleryEntry.Put(text);
            return GalleryEntry.Plain(text).Substring(at[0], at[1] - at[0]);
        }

        private static int Marks(string text)
        {
            var count = 0;
            foreach (var c in text) if (c == GalleryEntry.PickStart) count++;
            return count;
        }
    }
}
