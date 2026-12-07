namespace Editor.UnitTests
{
    using System.Collections.Generic;
    using System.Web.Html;
    using Editor.Control;
    using Editor.Core.Sync;
    using Editor.Tests.Shared;

    /// <summary>
    /// Editors in the test page, one per seat, each watched for the patch law. <see cref="Fault"/>
    /// keeps the first difference any of them reported.
    /// </summary>
    internal sealed class Stage
    {
        private readonly List<Element> hosts = new List<Element>();
        private readonly List<EditorControl> controls = new List<EditorControl>();

        // How many times each editor reported, the report at its mount included.
        private readonly List<int> reports = new List<int>();
        private readonly List<string> seats = new List<string>();

        /// <summary>Null while every editor showed a fresh render of its document after every change.</summary>
        public string Fault { get; private set; }

        /// <summary>The last status an editor told of (EditorControl.Notes).</summary>
        public string Note { get; private set; }

        /// <summary>Mounts an editor on every seat of the relay.</summary>
        public void MountAll(Relay relay)
        {
            for (var i = 0; i < relay.Seats.Count; i++) this.Mount(relay.Seats[i]);
        }

        /// <summary>Mounts an editor on the seat and returns its surface.</summary>
        public Element Mount(Session seat)
        {
            var document = Window.Instance.Document;
            var host = document.CreateElement("div");
            document.Body.AppendChild(host);
            var control = EditorControl.Mount(host, seat);
            var index = this.reports.Count;
            this.reports.Add(0);
            this.seats.Add(seat.Seat);
            control.Watch(fault => this.Heard(index, seat, fault));
            control.Notes(note => this.Note = note);
            this.hosts.Add(host);
            this.controls.Add(control);
            return host;
        }

        /// <summary>Unmounts every editor and takes it out of the page.</summary>
        public void Clear()
        {
            for (var i = 0; i < this.hosts.Count; i++)
            {
                this.controls[i].Unmount();
                this.hosts[i].ParentNode.RemoveChild(this.hosts[i]);
            }
        }

        /// <summary>
        /// Null when every editor reported a redraw after its mount; else the first that did not. A
        /// watcher that never hears a redraw would pass the patch law with nothing checked.
        /// </summary>
        public string Silent()
        {
            for (var i = 0; i < this.reports.Count; i++) if (this.reports[i] < 2) return "seat " + this.seats[i] + ": no redraw was reported";
            return null;
        }

        private void Heard(int index, Session seat, string fault)
        {
            this.reports[index] = this.reports[index] + 1;
            if (fault != null && this.Fault == null) this.Fault = "seat " + seat.Seat + ", " + fault;
        }
    }
}
