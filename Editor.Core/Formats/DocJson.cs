namespace Editor.Core.Formats
{
    using System;
    using System.Collections.Generic;
    using Editor.Core.Model;
    using Editor.Core.Ops;
    using Editor.Core.Specs;
    using Editor.Core.Sync;

    /// <summary>
    /// Reads a document back from exactly the JSON <see cref="DocDump.Write"/> writes: its keys in
    /// its order, JSON whitespace between tokens, any JSON string escape, and the number 1 of a
    /// break. Anything else throws a FormatException, so the caller gets a whole document or nothing.
    /// <see cref="ReadBatch"/> reads a batch <see cref="DocDump.WriteBatch"/> wrote, as exactly.
    /// </summary>
    public sealed class DocJson
    {
        public const string Format = "json";

        private const string Hex = "0123456789abcdefABCDEF";
        private const string Escapes = "\"\\/bfnrt";
        private const string Escaped = "\"\\/\b\f\n\r\t";

        private readonly string text;
        private int at;

        // A batch is read exactly: its text is what the seat stored, so it is not made plain again.
        private bool exact;

        private DocJson(string text)
        {
            this.text = text;
        }

        public static Doc Read(string text)
        {
            var json = new DocJson(text);
            var doc = new Doc();
            doc.Flows.Clear();
            json.Key("{", "flows");
            json.Take("[");
            do
            {
                json.Flow(doc);
            }
            while (json.Next(","));

            json.Take("]");
            json.Take("}");
            if (json.Here() < text.Length) throw json.Fail("the end", json.at);
            if (!Has(doc, Doc.Body)) throw new FormatException("Not a document dump: it has no flow " + Doc.Body + ".");
            Check(doc);
            return doc;
        }

        /// <summary>
        /// Reads a batch back from exactly the JSON <see cref="DocDump.WriteBatch"/> writes. Anything
        /// else throws a FormatException, so a host refuses it whole.
        /// </summary>
        public static Batch ReadBatch(string text)
        {
            var json = new DocJson(text);
            json.exact = true;
            json.Key("{", "id");
            var id = json.Str();
            json.Key(",", "seat");
            var seat = json.Str();
            json.Key(",", "user");
            var user = json.StrOrNull();
            json.Key(",", "base");
            var baseVersion = json.Num();
            json.Key(",", "origin");
            var origin = json.StrOrNull();
            json.Key(",", "before");
            var before = json.ReadSel();
            json.Key(",", "after");
            var after = json.ReadSel();
            json.Key(",", "ops");
            json.Take("[");
            var ops = new List<Op>();
            if (!json.Next("]"))
            {
                do
                {
                    ops.Add(json.ReadOp());
                }
                while (json.Next(","));

                json.Take("]");
            }

            json.Take("}");
            if (json.Here() < text.Length) throw json.Fail("the end", json.at);
            return new Batch(id, seat, user, baseVersion, ops.ToArray(), before, after, origin);
        }

        /// <summary>Items back from exactly the JSON runs <see cref="DocDump.WriteItems"/> writes. Anything else throws.</summary>
        public static List<Item> ReadItems(string text)
        {
            var json = new DocJson(text);
            json.exact = true;
            var flow = new Flow("");
            flow.Items.Clear();
            json.Take("[");
            if (!json.Next("]"))
            {
                do
                {
                    json.Run(flow);
                }
                while (json.Next(","));

                json.Take("]");
            }

            if (json.Here() < text.Length) throw json.Fail("the end", json.at);
            return flow.Items;
        }

        // {"anchor":{pos},"head":{pos}}, a pos being {"path":"…","offset":n,"bias":0 or 1}.
        private Sel ReadSel()
        {
            this.Key("{", "anchor");
            var anchor = this.ReadPos();
            this.Key(",", "head");
            var head = this.ReadPos();
            this.Take("}");
            return new Sel(anchor, head);
        }

        private Pos ReadPos()
        {
            this.Key("{", "path");
            var path = this.Str();
            this.Key(",", "offset");
            var offset = this.Num();
            this.Key(",", "bias");
            var start = this.Here();
            var bias = this.Num();
            if (bias > 1) throw this.Fail("0 or 1", start);
            this.Take("}");
            return new Pos(path, offset, bias == 1 ? Bias.After : Bias.Before);
        }

        // {"insert":…}, {"set":…} or {"move":…}, as DocDump.WriteOp writes them.
        private Op ReadOp()
        {
            this.Take("{");
            var start = this.Here();
            var kind = this.Str();
            this.Take(":");
            var path = this.Str();
            Op op;
            if (kind == "insert")
            {
                this.Key(",", "at");
                var at = this.Num();
                this.Key(",", "items");
                this.Take("[");
                var flow = new Flow(path);
                flow.Items.Clear();
                if (!this.Next("]"))
                {
                    do
                    {
                        this.Run(flow);
                    }
                    while (this.Next(","));

                    this.Take("]");
                }

                op = new InsertOp(path, at, flow.Items.ToArray());
            }
            else if (kind == "set")
            {
                this.Key(",", "from");
                var from = this.Num();
                this.Key(",", "to");
                var to = this.Num();
                this.Key(",", "key");
                var key = this.Str();
                this.Key(",", "value");
                var value = this.StrOrNull();
                this.Key(",", "yields");
                var yieldsAt = this.Here();
                var yields = this.Num();
                if (yields > 1) throw this.Fail("0 or 1", yieldsAt);
                this.Key(",", "objects");
                string[] objects = null;
                if (!this.Null())
                {
                    var ids = new List<string>();
                    this.Take("[");
                    if (!this.Next("]"))
                    {
                        do
                        {
                            ids.Add(this.Str());
                        }
                        while (this.Next(","));

                        this.Take("]");
                    }

                    objects = ids.ToArray();
                }

                op = new SetOp(path, from, to, key, value, yields == 1, objects);
            }
            else if (kind == "move")
            {
                this.Key(",", "start");
                var from = this.Num();
                this.Key(",", "end");
                var end = this.Num();
                this.Key(",", "target");
                op = new MoveOp(path, from, end, this.Num());
            }
            else
            {
                throw this.Fail("\"insert\", \"set\" or \"move\"", start);
            }

            this.Take("}");
            return op;
        }

        // A whole number of at most nine digits, no sign.
        private int Num()
        {
            var start = this.Here();
            var value = 0;
            while (this.at < this.text.Length && this.text[this.at] >= '0' && this.text[this.at] <= '9' && this.at - start < 9)
            {
                value = (value * 10) + (this.text[this.at] - '0');
                this.at++;
            }

            if (this.at == start) throw this.Fail("a number", start);
            return value;
        }

        // A string, or null for the word null.
        private string StrOrNull()
        {
            return this.Null() ? null : this.Str();
        }

        // True, and past it, when the word null comes next.
        private bool Null()
        {
            var start = this.Here();
            if (start + 4 > this.text.Length || this.text.Substring(start, 4) != "null") return false;
            this.at = start + 4;
            return true;
        }

        // True when a comma and then the key "name" come next. Reads nothing.
        private bool AheadKey(string name)
        {
            var start = this.at;
            var ahead = this.Next(",") && this.Here() + name.Length + 2 <= this.text.Length && this.text.Substring(this.at, name.Length + 2) == "\"" + name + "\"";
            this.at = start;
            return ahead;
        }

        private static bool Has(Doc doc, string path)
        {
            for (var i = 0; i < doc.Flows.Count; i++) if (doc.Flows[i].Path == path) return true;
            return false;
        }

        // {"path":"…","runs":[…]}, with one run or more: a flow is born with a break.
        private void Flow(Doc doc)
        {
            this.Key("{", "path");
            var start = this.Here();
            var path = this.Str();
            if (Has(doc, path)) throw this.Fail("a path not seen before", start);
            var flow = new Flow(path);
            flow.Items.Clear();
            doc.Flows.Add(flow);
            this.Key(",", "runs");
            this.Take("[");
            do
            {
                this.Run(flow);
            }
            while (this.Next(","));

            this.Take("]");
            this.Take("}");
        }

        // What every dump holds as the model does, checked once the flows are read: each object id
        // once (a seat hands each out once); the flow of a note, an equation or a SMILES starts
        // with its break, as no command types ahead of it there, and its source is the text after
        // that break (ParaText.Source), so text ahead of it would be lost; in text Markdown writes
        // no control character and no no-break space (every entry of text makes them spaces or
        // drops them); an alt is in the readers' normal form (ParaText.Alt: cleaned, never ""), and
        // a link holds no control character or DEL (SpecTable.NoControls: Commands.Link and the HTML
        // reader drop them, the Markdown reader leaves such a link out), or
        // Markdown writes what reads back otherwise and every later Edit is refused; an image width is one SpecTable.SafeWidth takes, as every command sets. A
        // note's flow is not written as Markdown, and a locked block's keeps its file bytes. Any
        // other flow may start with text: the body's and a cell's -1 line is typed ahead of its
        // hidden first break (ParaText.Starts), and the order-law fuzz lays raw ops ahead of the
        // first break of its own object type and of a table.
        private static void Check(Doc doc)
        {
            var ids = new List<string>();
            var sourced = new List<string>();
            var asWritten = new List<string>();
            for (var f = 0; f < doc.Flows.Count; f++)
            {
                var flow = doc.Flows[f];
                for (var i = 0; i < flow.Items.Count; i++)
                {
                    var item = flow.Items[i];
                    var alt = item.Props.Get("alt");
                    var link = item.Props.Get(SpecTable.Link);
                    if (alt != null && Surface.ParaText.Alt(alt) != alt) throw new FormatException("Not a document dump: flow " + flow.Path + " holds an alt that is empty or not in the readers' form.");
                    var width = item.Props.Get("width");
                    if (link != null && SpecTable.FirstControl(link) >= 0) throw new FormatException("Not a document dump: flow " + flow.Path + " holds a link with a control character.");
                    if (width != null && !SpecTable.SafeWidth(width)) throw new FormatException("Not a document dump: flow " + flow.Path + " holds an image width that is not a whole number from 1 to 2000.");
                    if (item.Kind != ItemKind.Object) continue;
                    if (ids.Contains(item.Id)) throw new FormatException("Not a document dump: object " + item.Id + " is in it twice.");
                    ids.Add(item.Id);
                    if (item.Type == Markdown.Note || item.Type == Markdown.Equation || item.Type == Markdown.Smiles) sourced.Add(flow.Path + "/" + item.Id);
                    if (item.Type == Markdown.Note || item.Props.Get(SpecTable.Locked) != null) asWritten.Add(flow.Path + "/" + item.Id);
                }
            }

            for (var f = 0; f < doc.Flows.Count; f++)
            {
                var flow = doc.Flows[f];
                if (sourced.Contains(flow.Path) && flow.Items[0].Kind != ItemKind.Break) throw new FormatException("Not a document dump: flow " + flow.Path + " does not start with a break, so its source would lose its first item.");
                if (asWritten.Contains(flow.Path)) continue;
                for (var i = 0; i < flow.Items.Count; i++)
                {
                    var text = flow.Items[i].Kind == ItemKind.Char ? flow.Items[i].Text : "";
                    if (text.Length > 0 && (text[0] < ' ' || text[0] == '\u00A0')) throw new FormatException("Not a document dump: flow " + flow.Path + " holds a control character or a no-break space in its text.");
                }
            }
        }

        // {"text":"…"} with some text, {"break":1} or {"object":"…","type":"…"}, then
        // ,"props":{…} with one key or more when it has any.
        private void Run(Flow flow)
        {
            this.Take("{");
            var start = this.Here();
            var head = this.Str();
            this.Take(":");
            var text = head == "text" ? (this.exact ? this.Str() : Surface.ParaText.Plain(this.Str())) : null;
            if (head == "break") this.Take("1");
            var id = head == "object" ? this.Str() : null;
            string type = null;
            if (id != null) this.Key(",", "type");
            if (id != null) type = this.Str();
            string source = null;
            if (id != null && this.exact && this.AheadKey("source"))
            {
                this.Key(",", "source");
                source = this.Str();
            }
            if (text == null && id == null && head != "break") throw this.Fail("\"text\", \"break\" or \"object\"", start);
            if (text != null && text.Length == 0) throw this.Fail("some text", start);

            var props = Props.Empty;
            if (this.Next(","))
            {
                this.Key("", "props");
                this.Take("{");
                do
                {
                    start = this.Here();
                    var key = this.Str();
                    this.Take(":");
                    if (props.Get(key) != null) throw this.Fail("a key not seen before", start);
                    props = props.With(key, this.Str());
                }
                while (this.Next(","));

                this.Take("}");
            }

            this.Take("}");
            if (text == null) flow.Items.Add(id == null ? Item.OfBreak(props) : Item.OfObject(id, type, props, source));
            var chars = Item.Chars(text ?? "", props);
            for (var i = 0; i < chars.Length; i++) flow.Items.Add(chars[i]);
        }

        // The token ahead, unless it is "", then "name": with name its key.
        private void Key(string token, string name)
        {
            if (token.Length > 0) this.Take(token);
            var start = this.Here();
            if (this.Str() != name) throw this.Fail("\"" + name + "\"", start);
            this.Take(":");
        }

        // A string, its escapes undone. A control character must be escaped.
        private string Str()
        {
            this.Take("\"");
            var value = "";
            while (true)
            {
                var from = this.at;
                while (this.at < this.text.Length && this.text[this.at] != '"' && this.text[this.at] != '\\' && this.text[this.at] >= ' ') this.at++;
                value += this.text.Substring(from, this.at - from);
                if (this.at >= this.text.Length) throw this.Fail("a closing quote", this.at);
                if (this.text[this.at] < ' ') throw this.Fail("an escape, not a control character", this.at);
                if (this.text[this.at++] == '"') return value;
                value += this.Escape();
            }
        }

        // The unit the escape after a backslash stands for: \" \\ \/ \b \f \n \r \t, or \u and four hex digits.
        private string Escape()
        {
            var plain = this.at < this.text.Length ? Escapes.IndexOf(this.text[this.at]) : -1;
            if (plain >= 0)
            {
                this.at++;
                return Escaped.Substring(plain, 1);
            }

            var code = 0;
            for (var i = 1; i <= 4; i++)
            {
                var digit = this.at + 4 < this.text.Length && this.text[this.at] == 'u' ? Hex.IndexOf(this.text[this.at + i]) : -1;
                if (digit < 0) throw this.Fail("an escape", this.at);
                code = (code * 16) + (digit < 16 ? digit : digit - 6);
            }

            this.at += 5;
            return ((char)code).ToString();
        }

        private void Take(string token)
        {
            if (!this.Next(token)) throw this.Fail("'" + token + "'", this.at);
        }

        // True, and past it, when the one-unit token comes next.
        private bool Next(string token)
        {
            if (this.Here() >= this.text.Length || this.text[this.at] != token[0]) return false;
            this.at++;
            return true;
        }

        // Past JSON whitespace: where the next token starts.
        private int Here()
        {
            while (this.at < this.text.Length && " \t\n\r".IndexOf(this.text[this.at]) >= 0) this.at++;
            return this.at;
        }

        private FormatException Fail(string expected, int at)
        {
            var found = at < this.text.Length ? "" : ", found the end";
            return new FormatException("Not a document dump: expected " + expected + " at character " + (at + 1) + found + ".");
        }
    }
}
