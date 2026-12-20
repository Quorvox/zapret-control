using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ZapretControl {
    internal static class Theme {
        public static void Apply(bool light) {
            var r = Application.Current.Resources;
            string[] names = { "Canvas", "Sidebar", "Panel", "Inset", "Line", "Hover", "Text", "Muted", "Dim", "Accent", "AccentText", "Highlight", "Selection", "SelectedBorder", "OnAccent", "Success", "Amber", "Danger", "Aura", "Wave", "Info", "ActiveTab", "Track", "Scroll", "Tag", "PlayHover" };
            string[] dark = { "0E0F12", "141519", "191B20", "121317", "2C2E34", "26282E", "F6F7F9", "B0B4BF", "9399A6", "C5F832", "C6F950", "2C351C", "232B1C", "53692C", "141B05", "8BDEAB", "F5C568", "FF9493", "454F1F", "AED93E", "B7BDCA", "303238", "32353B", "4F5259", "22252B", "D4FF61" };
            string[] white = { "F6F7F9", "FFFFFF", "FFFFFF", "F5F6F8", "E1E4EA", "EEF0F4", "16191E", "515866", "636B79", "BBF12F", "436900", "E9F7CC", "F0F9DF", "ACC875", "101703", "17764B", "945800", "B73540", "E4F6AF", "7BA700", "515765", "FFFFFF", "E1E5EA", "BBC0C8", "EEF0F4", "C6F643" };
            for (int i = 0; i < names.Length; i++) {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + (light ? white[i] : dark[i])));
                b.Freeze();
                r[names[i]] = b;
            }
            r["AuraColor"] = ((SolidColorBrush)r["Aura"]).Color;
            Color edge = (Color)r["AuraColor"];
            edge.A = 0;
            r["AuraEdge"] = edge;
            var fx = new DropShadowEffect { Color = light ? Color.FromRgb(25, 34, 50) : Colors.White, ShadowDepth = light ? 4 : 0, Direction = 270, BlurRadius = light ? 19 : 22, Opacity = light ? .09 : .105 };
            fx.Freeze();
            r["SoftShadow"] = fx;
        }
    }

    // Sweep of contour lines behind the avatar. Drawn once at the current DPI.
    public sealed class Waves : FrameworkElement {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Waves), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink {
            get {
                return (Brush)GetValue(InkProperty);
            }
            set {
                SetValue(InkProperty, value);
            }
        }
        protected override void OnRender(DrawingContext dc) {
            if (Ink == null || ActualWidth < 2 || ActualHeight < 2)
                return;
            double w = ActualWidth, h = ActualHeight;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 18, 18));
            dc.PushOpacity(.16);
            for (double x = w - 18; x > 0; x -= 19)
            for (double y = 15; y < h; y += 19)
                dc.DrawEllipse(Ink, null, new Point(x, y), .8, .8);
            dc.Pop();
            for (int i = 0; i < 26; i++) {
                double d = i / 25.0;
                var curve = new StreamGeometry();
                using (var c = curve.Open()) {
                    c.BeginFigure(new Point(-1, h * (.78 - .25 * d)), false, false);
                    c.BezierTo(new Point(.21 * w, h * (1.12 - .98 * d)), new Point(.35 * w, h * (-.12 + 1.26 * d)), new Point(w * .62, h * (.48 + .27 * d)), true, true);
                    c.BezierTo(new Point(.8 * w, h * (.86 - .65 * d)), new Point(.86 * w, h * (.1 + .65 * d)), new Point(w + 2, h * (.24 + .52 * d)), true, true);
                }
                curve.Freeze();
                dc.PushOpacity(.17 + .22 * Math.Pow(d, 3));
                dc.DrawGeometry(null, new Pen(Ink, .85), curve);
                dc.Pop();
            }
            dc.Pop();
        }
    }
}
