using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace SlipiControl;

// Геометрия слоёв. 1 единица = 1 пиксель прицела, центр в (0,0).
public static class CrosshairGeometry
{
    static Geometry Union(Geometry a, Geometry b) => a == null ? b : Geometry.Combine(a, b, GeometryCombineMode.Union, null);

    // копия со сдвигом/поворотом; правило заливки исходной фигуры сохраняется
    static Geometry Apply(Geometry g, Matrix matrix)
    {
        var copy = g.Clone();
        var total = copy.Transform?.Value ?? Matrix.Identity;
        total.Append(matrix);
        copy.Transform = new MatrixTransform(total);
        return copy;
    }

    static Geometry Turn(Geometry g, double angle)
    {
        var m = Matrix.Identity;
        m.Rotate(angle);
        return Apply(g, m);
    }

    static Geometry Stroke(Geometry path, CrosshairLayer l, double width)
    {
        var pen = new Pen(Brushes.White, width) { LineJoin = l.Rounding > 0 ? PenLineJoin.Round : PenLineJoin.Miter };
        if (l.LineStyle == LineStyle.Dashed) { pen.DashStyle = new DashStyle([3, 2], 0); pen.DashCap = PenLineCap.Flat; }
        if (l.LineStyle == LineStyle.Dotted) { pen.DashStyle = new DashStyle([0, 2], 0); pen.DashCap = PenLineCap.Round; }
        return path.GetWidenedPathGeometry(pen);
    }

    static Geometry Polygon(params Point[] points)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(points[0], true, true);
            c.PolyLineTo(points.Skip(1).ToList(), true, false);
        }
        return g;
    }

    static Geometry Polyline(params Point[] points)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(points[0], false, false);
            c.PolyLineTo(points.Skip(1).ToList(), true, true);
        }
        return g;
    }

    static Point Polar(double radius, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return new Point(radius * Math.Sin(a), -radius * Math.Cos(a));
    }

    static Geometry Arc(double radius, double from, double sweep)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(Polar(radius, from), false, false);
            c.ArcTo(Polar(radius, from + sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        return g;
    }

    // прямой брусок (вертикальный или горизонтальный) с учётом пунктира и скругления
    static Geometry Bar(CrosshairLayer l, Rect r, bool vertical)
    {
        var width = vertical ? r.Width : r.Height;
        if (l.LineStyle != LineStyle.Solid)
        {
            var path = vertical
                ? new LineGeometry(new Point(r.X + width / 2, r.Bottom), new Point(r.X + width / 2, r.Top))
                : new LineGeometry(new Point(r.Left, r.Y + width / 2), new Point(r.Right, r.Y + width / 2));
            return Stroke(path, l, width);
        }
        var radius = l.Rounding * Math.Min(r.Width, r.Height) / 2;
        return new RectangleGeometry(r, radius, radius);
    }

    // форма слоя без трансформаций
    static Geometry Shape(CrosshairLayer l)
    {
        Geometry result = null;
        double t = l.Thickness, len = l.Length, gap = l.Gap, size = l.Size;
        switch (l.Type)
        {
            case LayerType.Cross:
                for (var i = 0; i < l.Count; i++)
                {
                    if (l.Variant == "T" && i == 0 || t <= 0 || len <= 0) continue;
                    result = Union(result, Turn(Bar(l, new Rect(-t / 2, -gap - len, t, len), true), i * 360.0 / l.Count));
                }
                break;
            case LayerType.Lines:
                for (var i = 0; i < l.Count && t > 0 && len > 0; i++)
                    result = Union(result, Bar(l, new Rect(-len / 2, gap + i * (t + l.Spacing), len, t), false));
                break;
            case LayerType.Circle:
                if (l.Radius > 0 && t > 0) result = Stroke(new EllipseGeometry(new Point(), l.Radius, l.Radius), l, t);
                else if (l.Radius > 0) result = new EllipseGeometry(new Point(), l.Radius, l.Radius);
                break;
            case LayerType.Dot:
                for (var i = 0; i < l.Count && size > 0; i++)
                {
                    var at = l.Count == 1 ? new Point() : Polar(l.Radius, i * 360.0 / l.Count);
                    var r = l.Rounding * size / 2;
                    result = Union(result, new RectangleGeometry(new Rect(at.X - size / 2, at.Y - size / 2, size, size), r, r));
                }
                break;
            case LayerType.Square:
            {
                if (size <= 0) break;
                var r = l.Rounding * size / 2;
                var box = new RectangleGeometry(new Rect(-size / 2, -size / 2, size, size), r, r);
                result = t > 0 ? Stroke(box, l, t) : box;
                break;
            }
            case LayerType.Triangle:
            {
                if (size <= 0) break;
                var h = size / Math.Sqrt(3);
                var shape = Polygon(Polar(h, 0), Polar(h, 120), Polar(h, 240));
                var one = t > 0 ? Stroke(shape, l, t) : shape;
                for (var i = 0; i < l.Count; i++)
                {
                    var moved = Apply(one, new Matrix(1, 0, 0, 1, 0, -l.Radius));
                    result = Union(result, Turn(moved, i * 360.0 / l.Count));
                }
                break;
            }
            case LayerType.Arrows:
                for (var i = 0; i < l.Count && len > 0 && size > 0; i++)
                {
                    var tip = l.Variant == "Out" ? gap + len : gap;
                    var back = l.Variant == "Out" ? gap : gap + len;
                    var head = Polygon(new Point(0, -tip), new Point(size / 2, -back), new Point(-size / 2, -back));
                    result = Union(result, Turn(t > 0 ? Stroke(head, l, t) : head, i * 360.0 / l.Count));
                }
                break;
            case LayerType.Chevron:
                for (var i = 0; i < l.Count && t > 0 && size > 0; i++)
                {
                    var v = Polyline(new Point(-size / 2, gap + len), new Point(0, gap), new Point(size / 2, gap + len));
                    result = Union(result, Turn(Stroke(v, l, t), i * 360.0 / l.Count));
                }
                break;
            case LayerType.Brackets:
                if (t <= 0) break;
                if (l.Variant == "Corner")
                {
                    var h = size / 2;
                    foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                        result = Union(result, Stroke(Polyline(new Point(sx * h, sy * (h - len)), new Point(sx * h, sy * h), new Point(sx * (h - len), sy * h)), l, t));
                }
                else if (l.Variant == "Square")
                {
                    foreach (var s in new[] { -1, 1 })
                        result = Union(result, Stroke(Polyline(new Point(s * gap, -size / 2), new Point(s * (gap + len), -size / 2),
                            new Point(s * (gap + len), size / 2), new Point(s * gap, size / 2)), l, t));
                }
                else if (l.Radius > 0 && len > 0)
                {
                    var sweep = Math.Min(len, 179);
                    result = Union(Stroke(Arc(l.Radius, 90 - sweep / 2, sweep), l, t), Stroke(Arc(l.Radius, 270 - sweep / 2, sweep), l, t));
                }
                break;
            case LayerType.Segments:
            {
                if (l.Radius <= 0 || t <= 0) break;
                var gapDegrees = gap / (2 * Math.PI * l.Radius) * 360;
                var sweep = Math.Min(359.9, 360.0 / l.Segments - gapDegrees);
                if (sweep <= 0) break;
                for (var i = 0; i < l.Segments; i++)
                    result = Union(result, Stroke(Arc(l.Radius, i * 360.0 / l.Segments - sweep / 2, sweep), l, t));
                break;
            }
            case LayerType.Custom:
                if (l.Points.Count >= 2)
                {
                    var shape = Polygon(l.Points.Select(p => new Point(p[0], p[1])).ToArray());
                    result = t > 0 ? Stroke(shape, l, t) : shape;
                }
                break;
        }
        return result ?? Geometry.Empty;
    }

    public static Matrix LayerMatrix(CrosshairLayer l)
    {
        var m = Matrix.Identity;
        m.Rotate(l.Rotation);
        m.Scale(l.ScaleX * l.Scale, l.ScaleY * l.Scale);
        m.Rotate(l.Angle);
        m.Translate(l.X, l.Y);
        return m;
    }

    public static Geometry Build(CrosshairLayer l) => Apply(Shape(l), LayerMatrix(l));

    public static Color Parse(string hex, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex.StartsWith('#') ? hex : "#" + hex); }
        catch { return fallback; }
    }
}

// Рисует прицел слоями. Нижний в списке слоёв рисуется первым: верхний слой списка — сверху.
public sealed class CrosshairVisual : FrameworkElement
{
    readonly VisualCollection visuals;
    readonly Stopwatch clock = new();
    CrosshairDoc doc;
    readonly List<(DrawingVisual Host, CrosshairLayer Layer)> animated = new();
    bool animate, hooked;

    public CrosshairVisual()
    {
        visuals = new VisualCollection(this);
        IsHitTestVisible = false;
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Stop();
    }

    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];

    public void Show(CrosshairDoc value, bool animation = false)
    {
        doc = value;
        animate = animation;
        visuals.Clear();
        animated.Clear();
        if (doc == null) { Stop(); return; }

        var tint = CrosshairGeometry.Parse(doc.Display.Tint, Colors.White);
        Brush Paint(string hex, double opacity, Color fallback)
        {
            var c = CrosshairGeometry.Parse(hex, fallback);
            var brush = new SolidColorBrush(Color.FromArgb(c.A, (byte)(c.R * tint.R / 255), (byte)(c.G * tint.G / 255), (byte)(c.B * tint.B / 255))) { Opacity = opacity };
            brush.Freeze();
            return brush;
        }

        for (var i = doc.Layers.Count - 1; i >= 0; i--)
        {
            var l = doc.Layers[i];
            if (!l.Visible) continue;
            var fill = CrosshairGeometry.Build(l);
            var host = new DrawingVisual();

            if (l.OutlineWidth > 0 && !fill.Bounds.IsEmpty)
            {
                var pen = new Pen(Brushes.Black, l.OutlineWidth * 2) { LineJoin = l.Rounding > 0 ? PenLineJoin.Round : PenLineJoin.Miter, MiterLimit = 4 };
                var ring = Geometry.Combine(Geometry.Combine(fill, fill.GetWidenedPathGeometry(pen), GeometryCombineMode.Union, null),
                    fill, GeometryCombineMode.Exclude, null);
                host.Children.Add(Part(ring, Paint(l.OutlineColor, l.OutlineOpacity, Colors.Black), l.OutlineBlur));
            }
            host.Children.Add(Part(fill, Paint(l.FillColor, l.FillOpacity, Colors.White), l.FillBlur));
            visuals.Add(host);
            if (animate && l.Animation.Enabled) animated.Add((host, l));
        }
        Opacity = doc.Display.Opacity;
        if (animated.Count > 0) Hook(); else Stop();
    }

    static DrawingVisual Part(Geometry geometry, Brush brush, double blur)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) dc.DrawGeometry(brush, null, geometry);
        if (blur > 0) visual.Effect = new BlurEffect { Radius = blur, KernelType = KernelType.Gaussian };
        return visual;
    }

    void Hook()
    {
        if (hooked || animated.Count == 0) return;
        hooked = true;
        clock.Restart();
        CompositionTarget.Rendering += Frame;
    }

    public void Stop()
    {
        if (!hooked) return;
        hooked = false;
        CompositionTarget.Rendering -= Frame;
    }

    void Frame(object sender, EventArgs e)
    {
        foreach (var (host, layer) in animated)
        {
            var a = layer.Animation;
            var phase = clock.Elapsed.TotalSeconds * a.Speed / a.Duration % 1;
            var k = (1 - Math.Cos(phase * 2 * Math.PI)) / 2;   // туда и обратно
            var m = Matrix.Identity;
            m.ScaleAt(a.ScaleFrom + (a.ScaleTo - a.ScaleFrom) * k, a.ScaleFrom + (a.ScaleTo - a.ScaleFrom) * k, layer.X, layer.Y);
            m.RotateAt(a.Spin * phase, layer.X, layer.Y);
            host.Transform = new MatrixTransform(m);
            host.Opacity = a.OpacityFrom + (a.OpacityTo - a.OpacityFrom) * k;
        }
    }

    public static Rect Bounds(CrosshairDoc doc)
    {
        var all = Rect.Empty;
        foreach (var l in doc.Layers.Where(l => l.Visible))
        {
            var b = CrosshairGeometry.Build(l).Bounds;
            if (b.IsEmpty) continue;
            var grow = l.OutlineWidth * 2 + Math.Max(l.FillBlur, l.OutlineBlur);
            b.Inflate(grow, grow);
            all.Union(b);
        }
        return all;
    }

    // квадратный холст с прицелом по центру, расстояние от центра до края
    public static int Extent(CrosshairDoc doc)
    {
        var b = Bounds(doc);
        if (b.IsEmpty) return 8;
        return (int)Math.Ceiling(new[] { -b.Left, b.Right, -b.Top, b.Bottom }.Max()) + 2;
    }

    public static void ExportPng(CrosshairDoc doc, string path)
    {
        var half = (int)Math.Ceiling(Extent(doc) * doc.Display.Scale);
        var size = half * 2;
        var shift = doc.Display.HalfPixel ? 0.5 : 0;
        var visual = new CrosshairVisual
        {
            RenderTransform = new MatrixTransform(doc.Display.Scale, 0, 0, doc.Display.Scale, half + shift, half + shift)
        };
        visual.Show(doc);
        var host = new System.Windows.Controls.Canvas { Width = size, Height = size };
        host.Children.Add(visual);
        host.Measure(new Size(size, size));
        host.Arrange(new Rect(0, 0, size, size));
        host.UpdateLayout();
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
