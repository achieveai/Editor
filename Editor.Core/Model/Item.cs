namespace Editor.Core.Model
{
    public enum ItemKind
    {
        Char,
        Break,
        Object,
    }

    /// <summary>
    /// One item of a flow: a character, a break or an object. Only its properties ever change.
    /// </summary>
    public sealed class Item
    {
        public readonly ItemKind Kind;

        /// <summary>A character's one UTF-16 unit, or the source of an object a format read. Null for a break or an object in a document.</summary>
        public readonly string Text;

        /// <summary>An object's id and type. Null for a character or a break.</summary>
        public readonly string Id;
        public readonly string Type;

        public Props Props;

        private Item(ItemKind kind, string text, string id, string type, Props props)
        {
            this.Kind = kind;
            this.Text = text;
            this.Id = id;
            this.Type = type;
            this.Props = props;
        }

        public static Item OfChar(string text, Props props) { return new Item(ItemKind.Char, text, null, null, props); }

        public static Item OfBreak(Props props) { return new Item(ItemKind.Break, null, null, null, props); }

        public static Item OfObject(string id, string type, Props props) { return new Item(ItemKind.Object, null, id, type, props); }

        /// <summary>An object with its source, as a format writes or reads it: the text of the flow it owns.</summary>
        public static Item OfObject(string id, string type, Props props, string text) { return new Item(ItemKind.Object, text, id, type, props); }

        /// <summary>One character item per UTF-16 unit of <paramref name="text"/>.</summary>
        public static Item[] Chars(string text, Props props)
        {
            var items = new Item[text.Length];
            for (var i = 0; i < text.Length; i++) items[i] = OfChar(text.Substring(i, 1), props);
            return items;
        }

        public Item Clone() { return new Item(this.Kind, this.Text, this.Id, this.Type, this.Props); }
    }
}
