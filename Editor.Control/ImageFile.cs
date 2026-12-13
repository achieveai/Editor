namespace Editor.Control
{
    using System;
    using System.Web.Html;
    using System.Web.Html.Graphics;
    using Editor.Control.Dom;
    using Editor.Core.Model;
    using Editor.Core.Specs;

    /// <summary>
    /// A picture file as a data: URL the editor keeps (<see cref="SpecTable.SafeImage(string)"/>), for the toolbar's
    /// Image button and a pasted picture. A file that fits and is at most <see cref="Longest"/> px long is kept as it is
    /// (a screenshot stays sharp); any other is drawn at most that long, as JPEG, or PNG when it has a transparent pixel,
    /// at a lower quality before a smaller size, until it fits.
    /// </summary>
    public static class ImageFile
    {
        /// <summary>The most pixels on a picture's longest side.</summary>
        public const int Longest = 1600;

        // The JPEG qualities tried at each size, best first; then the size goes down by a quarter, 4 sizes at most.
        private static readonly double[] Qualities = { 0.85, 0.7, 0.55, 0.4 };

        /// <summary>
        /// Reads the file, then gives <paramref name="done"/> its data: URL. A file the browser cannot draw (a .txt, or a
        /// .png whose bytes are no picture) is given as null, and a picture that never fits as its last try: the insert
        /// refuses either and says why.
        /// </summary>
        public static void Read(File file, Action<string> done)
        {
            var reader = new FileReader();
            // The handler is given the load event, not the reader its binding names (achieveai/NScript#215): read the reader itself.
            reader.OnLoad = loaded =>
            {
                var url = (string)reader.Result;
                var image = (ImageElement)Window.Instance.Document.CreateElement("img");
                image.OnLoad += (element, evt) => done(Fit(image, url, SpecTable.ImageCap));
                image.OnError += (element, evt) => done(null);
                image.Src = url;
            };
            reader.ReadAsDataURL(file);
        }

        /// <summary>The loaded picture of data: URL <paramref name="url"/> as a data: URL of at most <paramref name="cap"/> units, as <see cref="ImageFile"/> says.</summary>
        public static string Fit(ImageElement image, string url, int cap)
        {
            var width = (double)(image.NaturalWidth ?? 0);
            var height = (double)(image.NaturalHeight ?? 0);
            var longest = Math.Max(width, height);
            if (longest <= Longest && SpecTable.SafeImage(url, cap)) return url;

            var scale = longest > Longest ? Longest / longest : 1;
            var opaque = Ordinal.At(url, "data:image/jpeg", 0);
            var last = url;
            for (var size = 0; size < 4; size++, scale *= 0.75)
            {
                var canvas = (CanvasElement)Window.Instance.Document.CreateElement("canvas");
                canvas.Width = (int)Math.Max(1, Math.Round(width * scale));
                canvas.Height = (int)Math.Max(1, Math.Round(height * scale));
                var context = (CanvasContext2D)canvas.GetContext("2d");
                context.DrawImage(image, 0, 0, canvas.Width, canvas.Height);
                // A smaller copy of the same picture is no more or less transparent: one scan, of the first.
                opaque = opaque || (size == 0 && Opaque(canvas));
                if (!opaque)
                {
                    last = DomShims.DataUrl(canvas, "image/png", 1);
                    if (SpecTable.SafeImage(last, cap)) return last;
                    continue;
                }

                // JPEG has no transparency: what shows through is white, as on the page.
                context.CompositeOperation = CompositeOperation.DestinationOver;
                context.FillStyle = "#fff";
                context.FillRect(0, 0, canvas.Width, canvas.Height);
                for (var q = 0; q < Qualities.Length; q++)
                {
                    last = DomShims.DataUrl(canvas, "image/jpeg", Qualities[q]);
                    if (SpecTable.SafeImage(last, cap)) return last;
                }
            }

            return last;
        }

        private static bool Opaque(CanvasElement canvas)
        {
            var pixels = DomShims.Pixels(canvas);
            for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] < 255) return false;
            return true;
        }
    }
}
