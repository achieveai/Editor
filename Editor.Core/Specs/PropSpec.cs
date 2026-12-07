namespace Editor.Core.Specs
{
    using Editor.Core.Model;

    /// <summary>
    /// One row of the property table. A key ending in ':' is a prefix: each id after it is a
    /// property of its own, such as "deleted:A.1".
    /// </summary>
    public sealed class PropSpec
    {
        public readonly string Key;

        /// <summary>Typing at the end of text that has it continues it.</summary>
        public readonly bool Continues;

        /// <summary>An item that has it is hidden, unless the partner with the same id is set too.</summary>
        public readonly bool Hides;

        /// <summary>The prefix of the property it gains when it meets new content. Null for none.</summary>
        public readonly string Partner;

        /// <summary>A paragraph's property, on its break: the paragraph is drawn by it, and a run of text never is.</summary>
        public readonly bool Block;

        /// <summary>
        /// The values a text format keeps, space-separated, such as a palette. A value may give an
        /// alias a reader takes as its name: "red=#ff0000". Null keeps any. Commands may set others.
        /// </summary>
        public readonly string Values;

        public PropSpec(string key, bool continues, bool hides, string partner, bool block)
            : this(key, continues, hides, partner, block, null)
        {
        }

        public PropSpec(string key, bool continues, bool hides, string partner, bool block, string values)
        {
            this.Key = key;
            this.Continues = continues;
            this.Hides = hides;
            this.Partner = partner;
            this.Block = block;
            this.Values = values;
        }

        /// <summary>True when a text format keeps <paramref name="value"/>: a name of <see cref="Values"/> (not an alias), or any while it is null.</summary>
        public bool Allows(string value)
        {
            if (this.Values == null) return true;
            var values = " " + this.Values + " ";
            return value.IndexOf(' ') < 0 && value.IndexOf('=') < 0
                && (Ordinal.IndexOf(values, " " + value + " ", 0) >= 0 || Ordinal.IndexOf(values, " " + value + "=", 0) >= 0);
        }

        /// <summary>The names of <see cref="Values"/>, space-separated, without their aliases. Null while it is null.</summary>
        public string Names
        {
            get
            {
                if (this.Values == null) return null;
                var parts = this.Values.Split(' ');
                var names = "";
                for (var i = 0; i < parts.Length; i++) names += (i == 0 ? "" : " ") + (parts[i].IndexOf('=') < 0 ? parts[i] : parts[i].Substring(0, parts[i].IndexOf('=')));
                return names;
            }
        }

        /// <summary>The name a reader takes <paramref name="value"/> as: itself when <see cref="Allows"/> keeps it, else the name it is the alias of. Null for neither.</summary>
        public string Named(string value)
        {
            if (this.Allows(value)) return value;
            var parts = this.Values.Split(' ');
            for (var i = 0; i < parts.Length; i++)
            {
                var equals = parts[i].IndexOf('=');
                if (equals > 0 && parts[i].Substring(equals + 1) == value) return parts[i].Substring(0, equals);
            }

            return null;
        }

        public bool IsPrefix { get { return this.Key.Substring(this.Key.Length - 1) == ":"; } }

        /// <summary>The key without the ':' of a prefix. A view names the look of the property by it.</summary>
        public string Name { get { return this.IsPrefix ? this.Key.Substring(0, this.Key.Length - 1) : this.Key; } }

        public bool Covers(string key)
        {
            if (!this.IsPrefix) return this.Key == key;
            return key.Length > this.Key.Length && key.Substring(0, this.Key.Length) == this.Key;
        }
    }
}
