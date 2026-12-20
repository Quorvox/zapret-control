using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class BuildLogo {
    static LinearGradientBrush Gradient(XElement el) {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point((double)el.Attribute("x2"), 1) };
        foreach (var s in el.Elements())
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString((string)s.Attribute("stop-color")), (double?)s.Attribute("offset") ?? 0));
        return brush;
    }
    static byte[] Draw(XDocument doc, int pixels) {
        var visual = new DrawingVisual();
        XNamespace svg = doc.Root.Name.Namespace;
        var gradients = doc.Descendants(svg + "linearGradient").ToArray();
        using (var ctx = visual.RenderOpen()) {
            ctx.PushTransform(new ScaleTransform(pixels / 128.0, pixels / 128.0));
            ctx.DrawRoundedRectangle(Gradient(gradients[0]), new Pen(new SolidColorBrush(Color.FromRgb(70, 73, 80)), 2), new Rect(3, 3, 122, 122), 31, 31);
            var paths = doc.Descendants(svg + "path").ToArray();
            ctx.DrawGeometry(Gradient(gradients[1]), null, Geometry.Parse((string)paths[0].Attribute("d")));
            if (pixels >= 32)
                ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(153, 116, 156, 0)), null, Geometry.Parse((string)paths[1].Attribute("d")));
            ctx.Pop();
        }
        var bitmap = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = new MemoryStream()) {
            encoder.Save(stream);
            return stream.ToArray();
        }
    }
    [STAThread]
    static void Main(string[] args) {
        string dir = args[0];
        var doc = XDocument.Load(Path.Combine(dir, "Logo.svg"));
        File.WriteAllBytes(Path.Combine(dir, "Logo.png"), Draw(doc, 512));
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        var images = sizes.Select(x => Draw(doc, x)).ToList();
        using (var writer = new BinaryWriter(File.Create(Path.Combine(dir, "Zapret.ico")))) {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) {
                writer.Write((byte)sizes[i]);
                writer.Write((byte)sizes[i]);
                writer.Write((short)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(images[i].Length);
                writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (var frame in images)
                writer.Write(frame);
        }
    }
}
