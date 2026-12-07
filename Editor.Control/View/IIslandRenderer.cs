namespace Editor.Control.View
{
    using System.Web.Html;
    using Editor.Core.Model;

    /// <summary>
    /// The host's picture of one object type. The editor references no renderer: the host
    /// registers them in <see cref="IslandRenderers"/>.
    /// </summary>
    public interface IIslandRenderer
    {
        /// <summary>
        /// Draws an object. <paramref name="root"/> is the island's shadow root, empty: what is
        /// drawn there is outside the editor's text and its outerHTML. <paramref name="source"/>
        /// is the first paragraph of the flow the object owns ("" for none), and
        /// <paramref name="props"/> are the object's own, from the model.
        /// </summary>
        void Draw(Element root, string source, Props props);
    }
}
