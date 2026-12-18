namespace Editor.Control.View
{
    using System;
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control.Dom;
    using Editor.Core.Model;
    using Editor.Core.Specs;
    using Editor.Core.Surface;
    using Editor.Core.Sync;

    /// <summary>
    /// Draws the body of a session on a contenteditable element: one p per paragraph, one span
    /// with one text node per run of equal properties, and a br in an empty paragraph. A struck
    /// run is a del in place of the span. A run's class names the properties that change its
    /// look; the page's stylesheet draws them. The DOM is built by hand: a Razor skin would add
    /// marker elements to it. An object is an island; one of a type with a renderer is painted
    /// into its shadow root once it is in the DOM.
    /// </summary>
    public sealed class EditorView
    {
        private readonly Element surface;
        private readonly Session session;
        private readonly Flow flow;
        private readonly SpecTable specs;
        private readonly Document document;
        private readonly IslandRenderers renderers;
        private Action<string> watch;

        public EditorView(Element surface, Session session)
            : this(surface, session, new IslandRenderers())
        {
        }

        public EditorView(Element surface, Session session, IslandRenderers renderers)
        {
            this.surface = surface;
            this.session = session;
            this.renderers = renderers;
            this.flow = session.Doc.Open(Doc.Body);
            this.specs = session.Specs;
            this.document = Window.Instance.Document;

            surface.SetAttribute("contenteditable", "true");
            // The editor's stylesheet (wwwroot/css/editor.css) draws the document under this class.
            surface.ClassList.Add("ed-doc");
            surface.Style.WhiteSpace = "pre-wrap";
            surface.ClearChildren();
            this.Redraw(new Touched());
        }

        public string Path { get { return this.flow.Path; } }

        /// <summary>
        /// The one redraw. Each paragraph under the touched range is built again from the model
        /// and swapped in, unless the DOM already reads the same, as it does after typing. When
        /// paragraphs came or went, all of them are checked.
        /// </summary>
        public void Redraw(Touched touched)
        {
            var owned = this.OwnsSelection();
            var starts = ParaText.Starts(this.flow, this.specs);
            var restarts = this.Restarts(this.flow, starts);

            // A change in another flow, such as a note's text, shows in an island somewhere here. A list item whose
            // restart a change above it turned is drawn again too.
            var all = this.surface.ChildNodes.Length != starts.Count || touched.Beyond(this.flow.Path);
            var swapped = false;
            for (var i = 0; i < starts.Count; i++)
            {
                if (!all && !this.IsUnder(touched, starts[i]) && restarts[i] == (this.surface.ChildNodes[i].As<Element>().GetAttribute(Restart) != null)) continue;

                var fresh = this.Render(this.flow, starts[i], restarts[i]);
                if (i >= this.surface.ChildNodes.Length)
                {
                    this.surface.AppendChild(fresh);
                    this.Paint(fresh);
                    swapped = true;
                }
                else if (this.surface.ChildNodes[i].As<Element>().OuterHTML != fresh.OuterHTML)
                {
                    this.surface.ReplaceChild(fresh, this.surface.ChildNodes[i]);
                    this.Paint(fresh);
                    swapped = true;
                }
            }

            while (this.surface.ChildNodes.Length > starts.Count)
            {
                this.surface.RemoveChild(this.surface.LastChild);
                swapped = true;
            }

            // A swapped paragraph took the caret with it, in the body or in a cell of a swapped
            // table; typed text swaps nothing, so the browser's caret stays.
            if (owned && swapped) this.ShowSelection();
            this.MarkPicks();
            this.Report();
        }

        /// <summary>The table cell a node is in, in this surface; null for none.</summary>
        public Element CellOf(Node node)
        {
            var host = this.HostOf(node);
            return host == null || host == this.surface ? null : host;
        }

        /// <summary>
        /// The editing host a node is in: the table cell of this surface it is in, whose flow holds
        /// paragraphs as the body's does, else the surface itself. Null outside the surface.
        /// </summary>
        public Element HostOf(Node node)
        {
            Node cell = null;
            for (var up = node; up != null; up = up.ParentNode)
            {
                if (up == this.surface) return cell != null ? cell.As<Element>() : this.surface;
                if (cell == null && IsCellNode(up)) cell = up;
            }

            return null;
        }

        /// <summary>The host the browser's selection starts and ends in; null when it is outside the surface or spans two hosts.</summary>
        public Element SelectionHost()
        {
            var selection = DomShims.Selection();
            var host = selection.AnchorNode == null ? null : this.HostOf(selection.AnchorNode);
            return host != null && selection.FocusNode != null && this.HostOf(selection.FocusNode) == host ? host : null;
        }

        /// <summary>The path of the flow a host draws: the body's for the surface, a cell's for a cell.</summary>
        public string PathOf(Element host)
        {
            return host == this.surface ? this.flow.Path : this.CellPath(host);
        }

        /// <summary>The path of the flow a cell of this surface draws.</summary>
        public string CellPath(Element cell)
        {
            return TableGrid.Cell(this.TablePath(cell), cell.GetAttribute("data-row"), cell.GetAttribute("data-col"));
        }

        /// <summary>The path of the flow of the table a cell is in, at any depth.</summary>
        public string TablePath(Element cell)
        {
            var island = cell.Closest("[data-test=object]");
            return this.HolderPath(island) + "/" + island.GetAttribute("data-id");
        }

        /// <summary>
        /// The path of the flow an island of this surface stands in: the body's, or the cell's that
        /// holds it, at any depth. The flow the island's object owns is this, "/" and its id.
        /// </summary>
        public string HolderPath(Element island)
        {
            // By its own ancestors, not HostOf: a cell a redraw just swapped out still names its flow.
            for (var up = island.ParentNode; up != null && up != this.surface; up = up.ParentNode) if (IsCellNode(up)) return this.CellPath(up.As<Element>());
            return this.flow.Path;
        }

        /// <summary>The units of a cell ahead of a DOM point inside it, over all its paragraphs.</summary>
        public static int CellOffset(Element cell, Node node, int offset)
        {
            var count = offset;
            if (node.NodeType != ElementType.Text)
            {
                count = 0;
                var child = node.FirstChild;
                for (var i = 0; i < offset && child != null; i++)
                {
                    count += Units(child).Length;
                    child = child.NextSibling;
                }
            }

            for (var up = node; up != cell && up != null; up = up.ParentNode)
            {
                for (var before = up.PreviousSibling; before != null; before = before.PreviousSibling) count += Units(before).Length;
            }

            return count;
        }

        /// <summary>
        /// Puts the caret in a cell, offset units into its first paragraph, as the session's
        /// selection and the browser's. The cell is found by its table's path (in the body or in a
        /// cell) and its row's and column's ids; none, no caret.
        /// </summary>
        public void ShowCell(string table, string row, string col, int offset)
        {
            var path = TableGrid.Cell(table, row, col);
            if (this.HostFor(path) == null) return;

            var cell = this.Find(path);
            var start = ParaText.Starts(cell, this.specs)[0];
            var units = ParaText.Text(cell, start, this.specs).Length;
            this.session.Select(Sel.Caret(path, ParaText.ToModel(cell, start, offset < units ? offset : units, this.specs)));
            this.ShowSelection();
        }

        /// <summary>The host that draws the flow at path: the surface for the body, else the cell whose flow it is; null for none.</summary>
        public Element HostFor(string path)
        {
            if (path == this.flow.Path) return this.surface;
            var cells = this.surface.QuerySelectorAll("[data-test=cell]");
            for (var i = 0; i < cells.Length; i++)
            {
                var cell = cells[i].As<Element>();
                if (this.CellPath(cell) == path) return cell;
            }

            return null;
        }

        // The flow a host draws. A cell nobody typed in has none yet: a new one stands in, as the
        // first edit opens it on every seat, and no flow is opened here.
        private Flow FlowOf(Element host)
        {
            return host == this.surface ? this.flow : this.Find(this.CellPath(host));
        }

        private Flow Find(string path)
        {
            var flows = this.session.Doc.Flows;
            for (var f = 0; f < flows.Count; f++) if (flows[f].Path == path) return flows[f];
            return new Flow(path);
        }

        private static bool IsCellNode(Node node)
        {
            return node.NodeType == ElementType.Element && node.As<Element>().GetAttribute("data-test") == "cell";
        }

        /// <summary>Paints every island again, as after its renderer changed.</summary>
        public void Repaint()
        {
            for (var p = 0; p < this.surface.ChildNodes.Length; p++) this.Paint(this.surface.ChildNodes[p]);
        }

        /// <summary>
        /// Watches the patch law. Now and after every redraw, <paramref name="watch"/> is given
        /// null when the surface equals a fresh render of the model, or else the first
        /// paragraph that differs, with both as HTML.
        /// </summary>
        public void Watch(Action<string> watch)
        {
            this.watch = watch;
            this.Report();
        }

        /// <summary>
        /// Checks the paragraph the browser just changed in a host against the model. A paragraph
        /// the model does not have is unknown damage: the host's whole flow is touched.
        /// </summary>
        public void Check(Element host, int paragraph)
        {
            var flow = this.FlowOf(host ?? this.surface);
            var starts = ParaText.Starts(flow, this.specs);
            var known = paragraph >= 0 && paragraph < starts.Count;
            var touched = new Touched();
            touched.Add(
                flow.Path,
                known ? starts[paragraph] : -1,
                known ? ParaText.End(flow, starts[paragraph], this.specs) : flow.Items.Count);
            this.Redraw(touched);
        }

        /// <summary>True when the browser selection starts and ends in one host of this surface: the body, or one cell.</summary>
        public bool OwnsSelection()
        {
            return this.SelectionHost() != null;
        }

        /// <summary>The paragraph of a host a DOM node sits in, as an index. -1 for the host itself.</summary>
        public int ParagraphOf(Element host, Node node)
        {
            if (node == host) return -1;

            var index = 0;
            for (var before = ParagraphElement(host, node).PreviousSibling; before != null; before = before.PreviousSibling) index++;
            return index;
        }

        /// <summary>True when the model has a paragraph at this index in the host's flow.</summary>
        public bool Has(Element host, int paragraph)
        {
            return paragraph >= 0 && paragraph < ParaText.Starts(this.FlowOf(host), this.specs).Count;
        }

        public int StartOf(Element host, int paragraph)
        {
            return ParaText.Starts(this.FlowOf(host), this.specs)[paragraph];
        }

        /// <summary>The paragraph's units as the DOM has them (ParaText.Text): an island is U+FFFC, a br nothing.</summary>
        public string TextOf(Element host, int paragraph)
        {
            return Units(host.ChildNodes[paragraph]);
        }

        /// <summary>
        /// The units of its paragraph in the host ahead of a DOM point. A point in a drawn
        /// island's one U+200B is before the island at 0 and after it at 1.
        /// </summary>
        public int TextBefore(Element host, Node node, int offset)
        {
            var count = offset;
            if (node.NodeType != ElementType.Text)
            {
                count = 0;
                var child = node.FirstChild;
                for (var i = 0; i < offset && child != null; i++)
                {
                    count += Units(child).Length;
                    child = child.NextSibling;
                }
            }

            var paragraph = ParagraphElement(host, node);
            for (var up = node; up != paragraph; up = up.ParentNode)
            {
                for (var before = up.PreviousSibling; before != null; before = before.PreviousSibling) count += Units(before).Length;
            }

            return count;
        }

        /// <summary>Sets the session's selection from the browser's, in the host that holds it, and marks the islands it picks.</summary>
        public void ReadSelection()
        {
            var host = this.SelectionHost();
            if (host == null) return;

            var selection = DomShims.Selection();
            var path = this.PathOf(host);
            this.session.Select(new Sel(
                new Pos(path, this.ToModel(host, selection.AnchorNode, selection.AnchorOffset), Bias.Before),
                new Pos(path, this.ToModel(host, selection.FocusNode, selection.FocusOffset), Bias.Before)));

            // A caret the browser put inside an island, as an arrow onto a drawn one's U+200B does,
            // takes no key (no beforeinput): it goes back to the island's edge, where one types.
            if (host == this.surface && selection.AnchorNode == selection.FocusNode && selection.AnchorOffset == selection.FocusOffset && this.InIsland(selection.FocusNode)) this.ShowSelection();
            this.MarkPicks();
        }

        /// <summary>
        /// A browser selection with its ends in two hosts (from the body into a table cell, or out
        /// of a cell) is no one flow's, so it is clamped to its anchor's host, set in the session
        /// and shown: from the body, an end in a cell becomes the edge of that cell's table on the
        /// far side from the anchor; from a cell, the selection becomes a caret at its anchor. A
        /// command then acts on what the browser shows. False when the selection is in one host or
        /// outside the surface.
        /// </summary>
        public bool Clamp()
        {
            var selection = DomShims.Selection();
            var host = selection.AnchorNode == null ? null : this.HostOf(selection.AnchorNode);
            var other = selection.FocusNode == null ? null : this.HostOf(selection.FocusNode);
            if (host == null || other == null || host == other) return false;

            var anchor = this.ToModel(host, selection.AnchorNode, selection.AnchorOffset);
            var head = anchor;
            var path = this.PathOf(host);
            if (host == this.surface)
            {
                // The island of the anchor's flow the focus is in: a table nested in a cell is inside another.
                var island = other.Closest("[data-test=object]");
                while (island != null && this.HolderPath(island) != path) island = island.ParentNode.As<Element>().Closest("[data-test=object]");
                var index = island == null ? -1 : this.IndexOf(path, island.GetAttribute("data-id"));
                if (index >= 0) head = anchor <= index ? index + 1 : index;
                DomShims.FocusStill(this.surface);
            }

            this.session.Select(new Sel(new Pos(path, anchor, Bias.Before), new Pos(path, head, Bias.Before)));
            this.ShowSelection();
            return true;
        }

        private bool InIsland(Node node)
        {
            for (var up = node; up != null && up != this.surface; up = up.ParentNode) if (IsIslandNode(up)) return true;
            return false;
        }

        /// <summary>
        /// A press on an island picks it, in the body or in a cell: the selection is the island in
        /// the flow it stands in, shown and marked. False when the target is not an island of this
        /// surface; the browser then has the press.
        /// </summary>
        public bool Pick(Element target)
        {
            // A press on a cell's text is the browser's: it puts the caret in the cell. An island in the cell is picked.
            var island = target == null ? null : target.Closest("[data-test=object]");
            var cell = target == null ? null : this.CellOf(target);
            if (island == null || !this.surface.Contains(island) || (cell != null && !cell.Contains(island))) return false;
            var host = this.HostOf(island.ParentNode);
            var path = this.PathOf(host);
            var index = this.IndexOf(path, island.GetAttribute("data-id"));
            if (index < 0) return false;

            // Where it is: a press far down a scrolled editor keeps its place.
            DomShims.FocusStill(host);
            this.session.Select(new Sel(new Pos(path, index, Bias.Before), new Pos(path, index + 1, Bias.Before)));
            this.ShowSelection();
            this.MarkPicks();
            return true;
        }

        /// <summary>
        /// Sets the browser's selection from the session's, in the host that draws its flow (a cell
        /// takes the focus, as it is its own editing host), and marks the islands it picks. A flow
        /// no host draws, as a cell whose table was just deleted, shows nothing.
        /// </summary>
        public void ShowSelection()
        {
            var host = this.HostFor(this.session.Selection.Path);
            if (host == null) return;
            if (host != this.surface && DomShims.Selection().FocusNode != null && this.HostOf(DomShims.Selection().FocusNode) != host) DomShims.FocusStill(host);

            var anchor = this.ToDom(host, this.session.Selection.Anchor.Offset);
            var head = this.ToDom(host, this.session.Selection.Head.Offset);
            DomShims.Selection().SetBaseAndExtent(anchor.Node, anchor.Offset, head.Node, head.Offset);
            this.MarkPicks();
        }

        // The units of a node as text: an island is U+FFFC; a text node is its text, a literal
        // U+FFFC in it as U+FFFD; anything else is its children's units.
        private static string Units(Node node)
        {
            if (node.NodeType == ElementType.Text) return ParaText.Plain(node.TextContent);
            if (IsIslandNode(node)) return ParaText.Island;
            if (IsLineBreak(node)) return ParaText.Line;

            var text = "";
            for (var child = node.FirstChild; child != null; child = child.NextSibling) text += Units(child);
            return text;
        }

        private static bool IsIslandNode(Node node)
        {
            return node.NodeType == ElementType.Element && node.As<Element>().GetAttribute("data-test") == "object";
        }

        // An island inside the session's selection, and only one, is picked: the browser paints no
        // selection over an island. Every island of the surface, in a cell too, against the flow it
        // stands in. The live islands are patched in place, so a drag goes on.
        private void MarkPicks()
        {
            var islands = this.surface.QuerySelectorAll("[data-test=object]");
            for (var i = 0; i < islands.Length; i++)
            {
                var island = islands[i].As<Element>();
                var path = this.HolderPath(island);
                var picked = this.Picked(path, this.IndexOf(path, island.GetAttribute("data-id")));
                if (picked == (island.GetAttribute("data-picked") != null)) continue;
                if (picked) island.SetAttribute("data-picked", "true");
                else island.RemoveAttribute("data-picked");
            }
        }

        private bool Picked(string path, int index)
        {
            var sel = this.session.Selection;
            return index >= 0 && sel.Path == path && sel.From <= index && index < sel.To;
        }

        // The item index of the object with this id in the flow at path; -1 for none.
        private int IndexOf(string path, string id)
        {
            var items = this.Find(path).Items;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Kind == ItemKind.Object && items[i].Id == id) return i;
            }

            return -1;
        }

        // Each island of a paragraph in the DOM whose type has a renderer, in its cells too: its
        // picture, from its source and its item's props, in the flow it stands in. A shadow root
        // is outside outerHTML, so Report never sees it.
        private void Paint(Node paragraph)
        {
            var islands = paragraph.As<Element>().QuerySelectorAll("[data-test=object]");
            for (var i = 0; i < islands.Length; i++)
            {
                var island = islands[i].As<Element>();
                var type = island.GetAttribute("data-type");
                if (!this.renderers.Has(type)) continue;

                var path = this.HolderPath(island);
                var item = this.Find(path).Items[this.IndexOf(path, island.GetAttribute("data-id"))];

                // An equation draws as Display only where the island is marked so (alone in its paragraph).
                var props = island.GetAttribute("data-display") == null ? item.Props.With(SpecTable.Display, null) : item.Props;
                this.renderers.Paint(island, type, island.GetAttribute("data-text"), props);
            }
        }

        // Costs a render of every paragraph, so it runs only for a watcher.
        private void Report()
        {
            if (this.watch == null) return;

            var starts = ParaText.Starts(this.flow, this.specs);
            var restarts = this.Restarts(this.flow, starts);
            var drawn = this.surface.ChildNodes.Length;
            string fault = null;
            for (var i = 0; fault == null && (i < drawn || i < starts.Count); i++)
            {
                var dom = i < drawn ? this.surface.ChildNodes[i].As<Element>().OuterHTML : "nothing";
                var fresh = i < starts.Count ? this.Render(this.flow, starts[i], restarts[i]).OuterHTML : "nothing";
                if (dom != fresh) fault = "paragraph " + i + " | surface " + dom + " | fresh " + fresh;
            }

            this.watch(fault);
        }

        private static Node ParagraphElement(Element host, Node node)
        {
            while (node.ParentNode != host) node = node.ParentNode;
            return node;
        }

        private bool IsUnder(Touched touched, int start)
        {
            return touched.Has(this.flow.Path)
                && touched.From(this.flow.Path) <= ParaText.End(this.flow, start, this.specs)
                && touched.To(this.flow.Path) >= start;
        }

        // The attribute of a first-level list item that starts a list of its own right after another (a numbered list
        // under a bulleted one, 1. after I.): CSS counts it from 1 again.
        private const string Restart = "data-restart";

        // For each paragraph of flow, whether it is a first-level list item whose value is not that of the first-level
        // item before it in the same run of list items, or that restarts (SpecTable.Restart): one list after another, as
        // Markdown and Word have it.
        private bool[] Restarts(Flow flow, List<int> starts)
        {
            var restarts = new bool[starts.Count];
            string top = null;
            for (var i = 0; i < starts.Count; i++)
            {
                var head = ParaText.Head(flow, starts[i], this.specs);
                var shape = head >= 0 ? flow.Items[head].Props : Props.Empty;
                var list = shape.Get(SpecTable.List);
                if (list == null) top = null;
                if (list == null || shape.Get(SpecTable.Level) != null) continue;
                restarts[i] = top != null && (top != list || shape.Get(SpecTable.Restart) != null);
                top = list;
            }

            return restarts;
        }

        // A paragraph of a flow, the body's or a cell's, with its islands; restart marks a list that starts after another.
        private Element Render(Flow flow, int start, bool restart)
        {
            var paragraph = this.document.CreateElement("p");
            var items = flow.Items;

            // A paragraph's own look, a heading's say, is the paragraph rows of the item that holds its shape (ParaText.Head).
            var head = ParaText.Head(flow, start, this.specs);
            if (head >= 0) this.Draw(paragraph, items[head].Props, true);
            if (restart) paragraph.SetAttribute(Restart, "true");
            this.Runs(paragraph, flow, start);

            // An empty block has no line box, so the caret could not enter it.
            if (paragraph.FirstChild == null) paragraph.AppendChild(this.document.CreateElement("br"));
            return paragraph;
        }

        // The runs of the paragraph at start of flow into element, struck ones in a del, and its islands.
        private void Runs(Element paragraph, Flow flow, int start)
        {
            var items = flow.Items;
            var end = ParaText.End(flow, start, this.specs);
            var alone = ParaText.Text(flow, start, this.specs).Length == 1;
            var i = start + 1;
            while (i < end)
            {
                if (this.IsIsland(items[i])) paragraph.AppendChild(this.Island(flow, items[i], this.Picked(flow.Path, i), alone));
                if (!ParaText.IsText(items[i], this.specs))
                {
                    i++;
                    continue;
                }

                // A run: visible characters with the same character rows. Hidden items inside it do
                // not split it, nor do the paragraph rows a Set over a whole paragraph left on its
                // text. An object that shows does.
                var props = this.specs.Inline(items[i].Props);
                var text = "";
                while (i < end && !this.IsIsland(items[i]) && !(ParaText.IsText(items[i], this.specs) && !this.specs.Inline(items[i].Props).SameAs(props)))
                {
                    if (ParaText.IsText(items[i], this.specs)) text += items[i].Text;
                    i++;
                }

                var struck = this.specs.IsStruck(props);
                var run = this.document.CreateElement(struck ? "del" : "span");
                if (struck) run.SetAttribute("data-test", "struck");
                this.Draw(run, props, false);
                this.Lines(run, text);
                paragraph.AppendChild(run);
            }

            // A line break that ends the paragraph needs a br after it, or its empty line has no box.
            var last = paragraph.LastChild;
            if (last != null && last.LastChild != null && IsLineBreak(last.LastChild)) last.As<Element>().AppendChild(this.document.CreateElement("br"));
        }

        // A run's text: one text node per line, and a marked br for each line break (ParaText.Line),
        // as Chromium does not break a line at U+2028.
        private void Lines(Element run, string text)
        {
            var parts = text.Split(ParaText.Line[0]);
            for (var p = 0; p < parts.Length; p++)
            {
                if (p > 0)
                {
                    var br = this.document.CreateElement("br");
                    br.SetAttribute("data-line", "true");
                    run.AppendChild(br);
                }

                if (parts[p].Length > 0) run.AppendChild(this.document.CreateTextNode(parts[p]));
            }
        }

        private static bool IsLineBreak(Node node)
        {
            return node.NodeType == ElementType.Element && node.NodeName == "BR" && node.As<Element>().GetAttribute("data-line") != null;
        }

        private bool IsIsland(Item item)
        {
            return item.Kind == ItemKind.Object && !this.specs.IsHidden(item.Props);
        }

        // An object as an island the browser does not edit, in a del when it is struck. Its text
        // is the first paragraph of the flow it owns ("" for none), drawn by CSS from data-text,
        // or by its renderer when its type has one (data-drawn). Such an island holds one
        // zero-width space, which its shadow root shows through a slot: without light text
        // beside the picture, Chromium types a composition right after the island twice
        // (IslandRenderers.Paint). The props its type lists are
        // data-p-<key>, so a change of one swaps the paragraph; they are a host's keys, never
        // a hiding or a struck row. The unit walk counts the island as one U+FFFC. A picked one
        // is marked data-picked. A Display equation alone in its paragraph is marked data-display; beside text it is
        // inline, as in Word. A table has no text: its grid is drawn in the island (Grid).
        // Host CSS keys on its ed-* classes, never on data-test, the tests' contract. The flow is
        // the one it stands in, the body or a cell.
        private Element Island(Flow flow, Item item, bool picked, bool alone)
        {
            var table = item.Type == TableGrid.Type;
            var text = table ? "" : ParaText.Source(this.session.Doc, flow.Path, item, this.specs);
            var island = this.document.CreateElement("span");
            island.SetAttribute("contenteditable", "false");
            island.SetAttribute("data-test", "object");
            island.SetAttribute("class", "ed-island");
            island.SetAttribute("data-type", item.Type);
            island.SetAttribute("data-id", item.Id);
            island.SetAttribute("data-text", text);
            if (item.Props.Get(SpecTable.Locked) != null) island.SetAttribute("data-locked", "true");
            if (alone && item.Type == Editor.Core.Formats.Markdown.Equation && item.Props.Get(SpecTable.Display) != null) island.SetAttribute("data-display", "true");
            if (table) this.Grid(flow, island, item);
            if (this.renderers.Has(item.Type))
            {
                island.SetAttribute("data-drawn", "true");
                island.AppendChild(this.document.CreateTextNode("\u200B"));
            }

            var keys = this.renderers.Keys(item.Type);
            for (var k = 0; k < keys.Length; k++)
            {
                var value = item.Props.Get(keys[k]);
                if (value != null) island.SetAttribute("data-p-" + keys[k], value);
            }

            if (picked) island.SetAttribute("data-picked", "true");
            if (!this.specs.IsStruck(item.Props)) return island;

            var struck = this.document.CreateElement("del");
            struck.SetAttribute("data-test", "struck");
            struck.AppendChild(island);
            return struck;
        }

        // A table's grid in its island's light DOM, so the patch law checks every cell: one cell
        // per row and column that show, less those a merge covers, with its row's and column's
        // ids, its rowspan and colspan, and its text in runs as the body draws them (struck in a del), and
        // data-struck when its row or column is struck. Each cell is its own editing host, typed
        // in place (Input.CellInput); the browser selects nothing else in it. Sizes come from
        // the rows' and columns' size props (Sized, Heights). A grid with no row or no column, as when two
        // seats delete the last two at once, is a small empty box, picked and deleted as any
        // island.
        private void Grid(Flow flow, Element island, Item item)
        {
            // An attribute, not Style: Chromium adds a style attribute set through Style only when
            // it is read, after data-picked, so a fresh render would differ from the live one.
            island.SetAttribute("style", "user-select: none;");
            var own = flow.Path + "/" + item.Id;
            var grid = TableGrid.Of(this.session.Doc, own, this.specs);
            var table = this.document.CreateElement("table");
            table.SetAttribute("data-test", "table");
            table.SetAttribute("class", "ed-table");
            table.SetAttribute("data-tstyle", TableStyle.StyleOf(item.Props));
            if (grid.Rows.Count == 0 || grid.Cols.Count == 0) table.SetAttribute("style", "display: inline-table; width: 2em; height: 1em; border: 1px dashed;");
            else this.Sized(island, table, grid, item);
            var heights = this.Heights(grid, item);
            for (var r = 0; grid.Cols.Count > 0 && r < grid.Rows.Count; r++)
            {
                var row = this.document.CreateElement("tr");
                if (heights[r] != null) row.SetAttribute("style", "height: " + heights[r] + ";");
                for (var c = 0; c < grid.Cols.Count; c++)
                {
                    // A merge (rule T): its anchor spans, and the cells it covers are not drawn.
                    if (grid.Down(r, c) == 0) continue;
                    var cell = this.document.CreateElement("td");
                    if (grid.Down(r, c) > 1) cell.SetAttribute("rowspan", grid.Down(r, c).ToString());
                    if (grid.Right(r, c) > 1) cell.SetAttribute("colspan", grid.Right(r, c).ToString());
                    cell.SetAttribute("data-test", "cell");
                    cell.SetAttribute("class", "ed-cell");
                    cell.SetAttribute("contenteditable", "true");
                    cell.SetAttribute("style", "user-select: text; " + TableStyle.Cell(item.Props, r, c, grid.Rows.Count, false));
                    cell.SetAttribute("data-row", grid.Rows[r]);
                    cell.SetAttribute("data-col", grid.Cols[c]);
                    if (grid.Struck.IndexOf(grid.Rows[r]) >= 0 || grid.Struck.IndexOf(grid.Cols[c]) >= 0) cell.SetAttribute("data-struck", "true");
                    var text = this.Find(TableGrid.Cell(own, grid.Rows[r], grid.Cols[c]));
                    var starts = ParaText.Starts(text, this.specs);
                    var restarts = this.Restarts(text, starts);
                    for (var k = 0; k < starts.Count; k++) cell.AppendChild(this.Render(text, starts[k], restarts[k]));
                    row.AppendChild(cell);
                }

                table.AppendChild(row);
            }

            island.AppendChild(table);
        }

        // A table's column sizes (TableGrid.ColSizes) as a colgroup: a fixed one is its px, a share
        // its part of what the fixed ones leave, and an auto one fits its text. With a share the
        // table and its island are as wide as the editor. By attributes, as the grid's style.
        private void Sized(Element island, Element table, TableGrid grid, Item item)
        {
            double fixedWidth = 0;
            double shares = 0;
            for (var c = 0; c < grid.ColSizes.Count; c++)
            {
                var size = grid.ColSizes[c];
                if (size != null && size[size.Length - 1] == '*') shares += TableGrid.Number(size);
                else fixedWidth += TableGrid.Number(size);
            }

            if (shares > 0) island.SetAttribute("style", "user-select: none; display: block;");
            var style = shares > 0 ? "width: 100%;" : "";
            var height = TableGrid.Size(item.Props.Get(TableGrid.HeightKey));
            if (height != null && height[height.Length - 1] != '*') style += (style.Length > 0 ? " " : "") + "height: " + height + ";";
            if (style.Length > 0) table.SetAttribute("style", style);
            if (fixedWidth == 0 && shares == 0) return;

            var group = this.document.CreateElement("colgroup");
            for (var c = 0; c < grid.ColSizes.Count; c++)
            {
                var size = grid.ColSizes[c];
                var col = this.document.CreateElement("col");
                if (size != null && size[size.Length - 1] == '*') col.SetAttribute("style", "width: calc((100% - " + fixedWidth + "px) * " + Rounded(TableGrid.Number(size) / shares) + ");");
                else if (size != null) col.SetAttribute("style", "width: " + size + ";");
                group.AppendChild(col);
            }

            table.AppendChild(group);
        }

        // Each row's height, or null for auto: a fixed one is its px; a share is its part of what
        // the fixed rows leave of the table's height, and auto without one.
        private string[] Heights(TableGrid grid, Item item)
        {
            var heights = new string[grid.RowSizes.Count];
            var table = TableGrid.Number(TableGrid.Size(item.Props.Get(TableGrid.HeightKey)));
            double fixedHeight = 0;
            double shares = 0;
            for (var r = 0; r < heights.Length; r++)
            {
                var size = grid.RowSizes[r];
                if (size != null && size[size.Length - 1] == '*') shares += TableGrid.Number(size);
                else fixedHeight += TableGrid.Number(size);
            }

            for (var r = 0; r < heights.Length; r++)
            {
                var size = grid.RowSizes[r];
                var share = size != null && size[size.Length - 1] == '*';
                if (size != null && !share) heights[r] = size;
                if (share && table > fixedHeight) heights[r] = Math.Floor((table - fixedHeight) * TableGrid.Number(size) / shares) + "px";
            }

            return heights;
        }

        // A fraction with at most 4 decimals, as text.
        private static string Rounded(double value)
        {
            return (Math.Round(value * 10000) / 10000).ToString();
        }

        // The rows of one kind as a class: paragraph rows on a p, character rows on a run. A
        // value other than on is drawn as data-<name> too, so CSS can tell red from blue.
        private void Draw(Element element, Props props, bool block)
        {
            var look = this.specs.Shown(props, block);
            if (look.Length > 0) element.ClassName = look;
            for (var k = 0; k < props.Count; k++)
            {
                var name = this.specs.Shown(Props.Empty.With(props.KeyAt(k), props.ValueAt(k)), block);
                if (name.Length > 0 && props.ValueAt(k) != SpecTable.On) element.SetAttribute("data-" + name, props.ValueAt(k));
            }
        }

        // The point left units into a run: in a text node, or beside a line break's br. Right
        // after a break with no text after it, the point is after the br, on the new line.
        private static DomPoint Inside(Node run, int left)
        {
            var k = 0;
            for (var child = run.FirstChild; child != null; child = child.NextSibling, k++)
            {
                if (child.NodeType == ElementType.Text && left <= child.TextContent.Length) return new DomPoint(child, left);
                if (child.NodeType == ElementType.Text) left -= child.TextContent.Length;
                if (!IsLineBreak(child)) continue;
                if (left == 0) return new DomPoint(run, k);
                left--;
                if (left == 0 && (child.NextSibling == null || child.NextSibling.NodeType != ElementType.Text)) return new DomPoint(run, k + 1);
            }

            return new DomPoint(run, k);
        }

        private int ToModel(Element host, Node node, int offset)
        {
            var flow = this.FlowOf(host);
            var starts = ParaText.Starts(flow, this.specs);
            if (node == host)
            {
                // A point between paragraphs: the start of the one after it, or the end of the last.
                return offset < starts.Count
                    ? ParaText.ToModel(flow, starts[offset], 0, this.specs)
                    : flow.Items.Count;
            }

            return ParaText.ToModel(flow, starts[this.ParagraphOf(host, node)], this.TextBefore(host, node, offset), this.specs);
        }

        private DomPoint ToDom(Element host, int offset)
        {
            var flow = this.FlowOf(host);
            var starts = ParaText.Starts(flow, this.specs);
            var index = ParaText.IndexAt(starts, offset);
            var left = ParaText.ToVisible(flow, starts[index], offset, this.specs);
            var paragraph = host.ChildNodes[index];
            var at = 0;
            for (var run = paragraph.FirstChild; run != null; run = run.NextSibling)
            {
                // The caret never goes into an island: before one it is the point ahead of the
                // island's node. After one it is the start of the next run, or past the last node.
                var units = Units(run);
                if (units == ParaText.Island && left == 0) return new DomPoint(paragraph, at);
                if (units != ParaText.Island && units.Length > 0 && left <= units.Length) return Inside(run, left);
                left -= units.Length;
                at++;
            }

            // An empty paragraph holds only its br.
            return new DomPoint(paragraph, paragraph.FirstChild != null && paragraph.FirstChild.NodeName == "BR" ? 0 : at);
        }
    }
}
