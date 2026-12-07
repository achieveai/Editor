namespace Editor.Core.Commands
{
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;

    /// <summary>
    /// A command: a function from the document, the selection and the pending marks to an edit.
    /// The seat that runs it supplies the property table and its ids.
    /// </summary>
    public delegate Edit Command(Doc doc, Sel sel, Props marks, SpecTable specs, Ids ids);

    /// <summary>What a command gives back: the ops of one batch, and the seat's state once they are in.</summary>
    public sealed class Edit
    {
        /// <summary>Empty when the command changes nothing in the document.</summary>
        public readonly List<Op> Ops;

        public readonly Sel After;

        /// <summary>The properties the next typed text takes. Null for none.</summary>
        public readonly Props Marks;

        /// <summary>Why a command changed nothing, in words for its user: "Select the text to link". Null for none.</summary>
        public readonly string Note;

        public Edit(List<Op> ops, Sel after, Props marks)
            : this(ops, after, marks, null)
        {
        }

        public Edit(List<Op> ops, Sel after, Props marks, string note)
        {
            this.Ops = ops;
            this.After = after;
            this.Marks = marks;
            this.Note = note;
        }
    }
}
