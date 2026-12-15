namespace Editor.Core.NetTests
{
    using System.Collections.Generic;
    using Editor.Core.Commands;
    using Editor.Core.Formats;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;
    using Xunit;

    // Contract "an equation's markup becomes the LaTeX a person writes": the popover's Word linear form (through
    // unicodemathml's MathML), KaTeX's MathML and Word's clipboard OMML each give the expected LaTeX, and markup the
    // converter does not know gives null (so a paste keeps its loss line). Editor.UnitTests runs the same cases
    // through DOMParser. And "equations cross the clipboard with Word": a paste of Word's HTML is an equation, a copy
    // carries presentation MathML.
    public class MathTexTests
    {
        // The shape of Word 16's clipboard paragraph around an equation: the OMML in a comment, then a picture for
        // readers without equations between [if !msEquation] and [endif].
        private const string WordParagraph = "<p class=MsoNormal><!--[if gte msEquation 12]>{0}<![endif]--><![if !msEquation]><span style='font-size:12.0pt'><!--[if gte vml 1]><v:shape><v:imagedata src=\"file:///C:/x.png\"/></v:shape><![endif]--><![if !vml]><img width=84 height=36 src=\"data:image/png;base64,iVBORw0KGgo=\" v:shapes=\"_x0000_i1025\"><![endif]></span><![endif]><i><span><o:p></o:p></span></i></p>";

        // Fails if a fraction, script, root, matrix, big operator, function name, fence, accent or symbol is written
        // differently from MathGoldens, if a math letter (𝑎) is not folded to its plain one, or if an unknown element
        // is read as something instead of null.
        [Fact]
        [Trait("Priority", "P1")]
        public void MathML_and_Word_OMML_give_the_LaTeX_a_person_writes()
        {
            var fault = MathGoldens.Check(AngleMarkup.Parse);
            Assert.True(fault == null, fault);
        }

        // Fails if Word's equation pastes as its picture (the data: image after the comment), as nothing, or as text;
        // if the picture is skipped when the OMML does not convert (both would be lost); or if MathML without a TeX
        // annotation still pastes as the loss line "equation"; or if the presentation wins over a TeX annotation.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_paste_from_Word_is_an_equation_and_keeps_the_picture_only_when_the_OMML_does_not_read()
        {
            var html = new Html(AngleMarkup.Parse, SpecTable.Standard());

            var word = html.Read(WordParagraph.Replace("{0}", MathGoldens.WordOmml));
            Assert.Equal(new List<string> { "break", "math \\frac{a}{b}+x^2+\\sqrt{x}" }, Shown(word.Items));
            Assert.Empty(word.Losses);

            var unknown = html.Read(WordParagraph.Replace("{0}", "<m:oMath><m:mystery><m:r>x</m:r></m:mystery></m:oMath>"));
            Assert.Equal(new List<string> { "break", "image " }, Shown(unknown.Items));

            // #273 review: an equation whose script does not convert, or that converts to nothing, keeps the picture too.
            var script = html.Read(WordParagraph.Replace("{0}", "<m:oMath><m:sSup><m:e><m:r>x</m:r></m:e><m:sup><m:mystery><m:r>2</m:r></m:mystery></m:sup></m:sSup></m:oMath>"));
            Assert.Equal(new List<string> { "break", "image " }, Shown(script.Items));
            var empty = html.Read(WordParagraph.Replace("{0}", "<m:oMath></m:oMath>"));
            Assert.Equal(new List<string> { "break", "image " }, Shown(empty.Items));

            var bare = html.Read("<p>x <math><mfrac><mi>a</mi><mi>b</mi></mfrac></math></p>");
            Assert.Equal(new List<string> { "break", "x", " ", "math \\frac{a}{b}" }, Shown(bare.Items));
            Assert.Empty(bare.Losses);

            // Our own copy: the TeX annotation is the source, whatever the presentation beside it reads as.
            var ours = html.Read("<p><math><semantics><mi>z</mi><annotation encoding=\"application/x-tex\">\\dfrac{a}{b}</annotation></semantics></math></p>");
            Assert.Equal(new List<string> { "break", "math \\dfrac{a}{b}" }, Shown(ours.Items));
        }

        // Fails if a copy leaves out the host's presentation MathML (Word then pastes nothing: it reads the presentation,
        // not the annotation), puts it after the annotation, or loses the TeX annotation the editor reads back.
        [Fact]
        [Trait("Priority", "P0")]
        public void A_copy_writes_the_hosts_presentation_MathML_before_the_TeX_annotation()
        {
            var room = new Room("ab");
            var seat = room.At("A");
            room.Selects("A", 2, 2);
            seat.Execute(Commands.Object(Markdown.Equation, "x^2"));
            seat.Html = new Html(AngleMarkup.Parse, SpecTable.Standard()) { Presentation = tex => "<mrow><mi>" + tex + "</mi></mrow>" };

            room.Selects("A", 1, 4);
            Assert.Equal("<p>a<math><semantics><mrow><mi>x^2</mi></mrow><annotation encoding=\"application/x-tex\">x^2</annotation></semantics></math>b</p>", seat.Copy().Text);

            seat.Html.Presentation = tex => null;
            Assert.Equal("<p>a<math><semantics><annotation encoding=\"application/x-tex\">x^2</annotation></semantics></math>b</p>", seat.Copy().Text);
        }

        // Law: the LaTeX the converter gives (each golden, which the test above holds it to) is held by Markdown as
        // $...$. Fails if a golden carries a $, a space at an end or a trailing \ (Markdown would drop the equation
        // with the loss line "equation"), as \$ for a typed $ once did.
        [Fact]
        [Trait("Priority", "P1")]
        public void Every_converted_equation_is_written_to_Markdown_as_its_dollar_form()
        {
            foreach (var tex in MathGoldens.Latex())
            {
                var room = new Room("ab");
                var seat = room.At("A");
                room.Selects("A", 2, 2);
                seat.Execute(Commands.Object(Markdown.Equation, tex));
                var written = Markdown.Write(seat.Doc.Open(Doc.Body), SpecTable.Standard(), seat.Doc);
                Assert.Equal("a$" + tex + "$b", written.Text);
            }
        }

        // Each read item: "break", a character, or an object's type and source.
        private static List<string> Shown(List<Item> items)
        {
            var shown = new List<string>();
            foreach (var item in items) shown.Add(item.Kind == ItemKind.Break ? "break" : item.Kind == ItemKind.Object ? item.Type + " " + item.Text : item.Text);
            return shown;
        }
    }
}
