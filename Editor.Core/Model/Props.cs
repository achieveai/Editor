namespace Editor.Core.Model
{
    using System;

    /// <summary>
    /// An immutable bag of key to string value, kept sorted by key in ordinal order.
    /// Small: lookups are a linear scan.
    /// </summary>
    public sealed class Props
    {
        public static readonly Props Empty = new Props(new string[0], new string[0]);

        private readonly string[] keys;
        private readonly string[] values;

        private Props(string[] keys, string[] values)
        {
            this.keys = keys;
            this.values = values;
        }

        public int Count { get { return this.keys.Length; } }

        public string KeyAt(int index) { return this.keys[index]; }

        public string ValueAt(int index) { return this.values[index]; }

        /// <summary>The value of <paramref name="key"/>, or null when it is not set.</summary>
        public string Get(string key)
        {
            for (var i = 0; i < this.keys.Length; i++)
            {
                if (this.keys[i] == key) return this.values[i];
            }

            return null;
        }

        /// <summary>A bag with <paramref name="key"/> set to <paramref name="value"/>; null removes the key.</summary>
        public Props With(string key, string value)
        {
            if (key == null) throw new ArgumentException("A property needs a key.");

            var at = 0;
            while (at < this.keys.Length && string.CompareOrdinal(this.keys[at], key) < 0) at++;

            var found = at < this.keys.Length && this.keys[at] == key;
            if (found ? this.values[at] == value : value == null) return this;

            var skip = found ? 1 : 0;
            var add = value == null ? 0 : 1;
            var count = this.keys.Length - skip + add;
            var newKeys = new string[count];
            var newValues = new string[count];
            for (var i = 0; i < at; i++)
            {
                newKeys[i] = this.keys[i];
                newValues[i] = this.values[i];
            }

            if (add == 1)
            {
                newKeys[at] = key;
                newValues[at] = value;
            }

            for (var i = at + skip; i < this.keys.Length; i++)
            {
                newKeys[i - skip + add] = this.keys[i];
                newValues[i - skip + add] = this.values[i];
            }

            return new Props(newKeys, newValues);
        }

        /// <summary>True when both bags hold the same keys with the same values.</summary>
        public bool SameAs(Props other)
        {
            if (this.keys.Length != other.keys.Length) return false;

            for (var i = 0; i < this.keys.Length; i++)
            {
                if (this.keys[i] != other.keys[i] || this.values[i] != other.values[i]) return false;
            }

            return true;
        }
    }
}
