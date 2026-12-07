namespace Editor.Core.Formats
{
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>A text format a Read writes and an Edit reads back: Markdown or HTML.</summary>
    public interface ITextFormat
    {
        /// <summary>What a Read or an Edit call names it by.</summary>
        string Name { get; }

        /// <summary>The flow as text; each object's source comes from the flow it owns in <paramref name="doc"/>.</summary>
        Written Write(Flow flow, SpecTable specs, Doc doc);

        Parsed Read(string text);

        /// <summary>True for a property the format writes. An Edit cannot see the rest, and keeps them.</summary>
        bool Shows(string key);
    }
}
