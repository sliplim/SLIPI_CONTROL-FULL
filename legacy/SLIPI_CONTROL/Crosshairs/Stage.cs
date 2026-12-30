using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SlipiControl;

// Рабочий холст: сетка, оси, масштаб, панорама, выделение и перетаскивание мышью.
public sealed class CrosshairStage : Grid
{
    enum Drag { None, Pan, Move, Scale, ScaleX, ScaleY, Vertex }

    sealed class Layer_(Action<DrawingContext> draw) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => draw(dc);
    }

    readonly CrosshairVisual visual = new();
    readonly Layer_ front;
    CrosshairDoc doc;
    Drag drag;
    Point start, center;
    Vector pan, startPan;
    double startX, startY, startScale;
    int vertex, gesture;

    public double Zoom { get; private set; } = 8;
    public int Selected { get; set; }
    public bool ShowGrid = true, Snap, Animate;
    public int GridSize = 1;

    public event Action<int> Picked;            // выбран слой
    public event Action<string> Edited;         // слой изменён мышью (ключ для отмены)
    public event Action ZoomChanged;

    public CrosshairStage()
    {
        Background = Ui.Field;
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
        front = new Layer_(DrawSelection) { IsHitTestVisible = false };
        Children.Add(visual);
        Children.Add(front);
        SizeChanged += (_, _) => Refresh();
        MouseWheel += (_, e) => { ZoomAt(Zoom * (e.Delta > 0 ? 1.25 : 0.8), e.GetPosition(this)); e.Handled = true; };
        MouseDown += Down;
        MouseMove += Move;
        MouseUp += (_, _) => End();
        LostMouseCapture += (_, _) => drag = Drag.None;
    }

    CrosshairLayer Current => doc != null && Selected >= 0 && Selected < doc.Layers.Count ? doc.Layers[Selected] : null;
    double Shift => doc?.Display.HalfPixel == true ? 0.5 : 0;
    Point Origin => new(Math.Floor(ActualWidth / 2) + pan.X, Math.Floor(ActualHeight / 2) + pan.Y);
    Point ToScreen(Point w) => new(Origin.X + (w.X + Shift) * Zoom, Origin.Y + (w.Y + Shift) * Zoom);
    Point ToWorld(Point s) => new((s.X - Origin.X) / Zoom - Shift, (s.Y - Origin.Y) / Zoom - Shift);

    public void Show(CrosshairDoc value) { doc = value; Refresh(); }

    public void Refresh()
    {
        if (doc != null)
        {
            var o = ToScreen(new Point());
            visual.RenderTransform = new MatrixTransform(Zoom, 0, 0, Zoom, o.X, o.Y);
            visual.Show(new CrosshairDoc { Layers = doc.Layers }, Animate);
        }
        InvalidateVisual();
        front.InvalidateVisual();
    }

    public void ZoomTo(double value) => ZoomAt(value, new Point(ActualWidth / 2, ActualHeight / 2));
    public void Recenter() { pan = new Vector(); Refresh(); }

    void ZoomAt(double value, Point anchor)
    {
        value = Math.Clamp(value, 1, 64);
        var before = anchor - Origin;
        pan += before - before * (value / Zoom);
        Zoom = value;
        Refresh();
        ZoomChanged?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var o = Origin;
        double w = ActualWidth, h = ActualHeight;
        if (ShowGrid)
        {
            var step = GridSize * Zoom;
            while (step < 6) step *= 2;
            var minor = new Pen(new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)), 1);
            var major = new Pen(new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)), 1);
            for (var i = (int)Math.Ceiling(-o.X / step); o.X + i * step < w; i++)
                dc.DrawLine(i % 10 == 0 ? major : minor, new Point(Math.Round(o.X + i * step) + .5, 0), new Point(Math.Round(o.X + i * step) + .5, h));
            for (var i = (int)Math.Ceiling(-o.Y / step); o.Y + i * step < h; i++)
                dc.DrawLine(i % 10 == 0 ? major : minor, new Point(0, Math.Round(o.Y + i * step) + .5), new Point(w, Math.Round(o.Y + i * step) + .5));
        }
        var axis = new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1);
        dc.DrawLine(axis, new Point(Math.Round(o.X) + .5, 0), new Point(Math.Round(o.X) + .5, h));
        dc.DrawLine(axis, new Point(0, Math.Round(o.Y) + .5), new Point(w, Math.Round(o.Y) + .5));
    }

    Rect SelectionBox()
    {
        if (Current is not { Visible: true } l) return Rect.Empty;
        var b = CrosshairGeometry.Build(l).Bounds;
        if (b.IsEmpty) return b;
        var box = new Rect(ToScreen(b.TopLeft), ToScreen(b.BottomRight));
        box.Inflate(4, 4);
        return box;
    }

    static Point[] Handles(Rect r) => [r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft, new(r.Right, r.Top + r.Height / 2), new(r.Left + r.Width / 2, r.Bottom)];

    Point VertexScreen(CrosshairLayer l, int i) => ToScreen(CrosshairGeometry.LayerMatrix(l).Transform(new Point(l.Points[i][0], l.Points[i][1])));

    void DrawSelection(DrawingContext dc)
    {
        // точка центра
        dc.DrawEllipse(Ui.Accent, null, Origin, 2.5, 2.5);
        var box = SelectionBox();
        if (box.IsEmpty) return;
        var l = Current;
        dc.DrawRectangle(null, new Pen(Ui.Accent, 1) { DashStyle = DashStyles.Dash }, box);
        if (!l.Locked)
        {
            foreach (var p in Handles(box)) dc.DrawRectangle(Brushes.White, new Pen(Ui.Accent, 1), new Rect(p.X - 3.5, p.Y - 3.5, 7, 7));
            if (l.Type == LayerType.Custom)
                for (var i = 0; i < l.Points.Count; i++) dc.DrawEllipse(Ui.Accent, new Pen(Brushes.White, 1), VertexScreen(l, i), 4.5, 4.5);
        }
        var text = new FormattedText($"X: {l.X:0.##}   Y: {l.Y:0.##}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Consolas"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var at = new Point(box.Left, box.Bottom + 8);
        dc.DrawRoundedRectangle(Ui.Fill, null, new Rect(at.X, at.Y, text.Width + 12, text.Height + 6), 5, 5);
        dc.DrawText(text, new Point(at.X + 6, at.Y + 3));
    }

    int Hit(Point world)
    {
        for (var i = 0; i < doc.Layers.Count; i++)   // первый в списке лежит сверху
        {
            var l = doc.Layers[i];
            if (l.Visible && CrosshairGeometry.Build(l).FillContains(world, 4 / Zoom, ToleranceType.Absolute)) return i;
        }
        return -1;
    }

    void Begin(Drag kind)
    {
        drag = kind;
        gesture++;
        var l = Current;
        if (l != null) { startX = l.X; startY = l.Y; startScale = kind == Drag.ScaleX ? l.ScaleX : kind == Drag.ScaleY ? l.ScaleY : l.Scale; }
        startPan = pan;
        CaptureMouse();
    }

    void End() { drag = Drag.None; ReleaseMouseCapture(); }

    void Down(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (doc == null) return;
        start = e.GetPosition(this);
        var l = Current;
        var vertexHit = -1;
        if (l is { Type: LayerType.Custom, Locked: false, Visible: true })
            for (var i = 0; i < l.Points.Count; i++)
                if ((VertexScreen(l, i) - start).Length < 7) { vertexHit = i; break; }

        if (e.ChangedButton == MouseButton.Right && vertexHit >= 0 && l.Points.Count > 3)
        {
            l.Points.RemoveAt(vertexHit);
            Edited?.Invoke("vertex-remove" + ++gesture);
        }
        else if (e.ChangedButton != MouseButton.Left || Keyboard.IsKeyDown(Key.Space)) Begin(Drag.Pan);
        else if (vertexHit >= 0) { vertex = vertexHit; Begin(Drag.Vertex); }
        else if (e.ClickCount == 2 && l is { Type: LayerType.Custom, Locked: false }) AddVertex(l, ToWorld(start));
        else
        {
            var box = SelectionBox();
            if (!box.IsEmpty && l is { Locked: false })
            {
                var handles = Handles(box);
                for (var i = 0; i < handles.Length; i++)
                    if ((handles[i] - start).Length < 7)
                    {
                        center = ToScreen(new Point(l.X, l.Y));
                        Begin(i < 4 ? Drag.Scale : i == 4 ? Drag.ScaleX : Drag.ScaleY);
                        return;
                    }
            }
            var hit = Hit(ToWorld(start));
            if (hit < 0 && !(box.Contains(start) && !box.IsEmpty)) { Picked?.Invoke(-1); return; }
            if (hit >= 0) Picked?.Invoke(hit);
            if (Current is { Locked: false }) Begin(Drag.Move);
        }
    }

    void AddVertex(CrosshairLayer l, Point world)
    {
        var inverse = CrosshairGeometry.LayerMatrix(l);
        inverse.Invert();
        var p = inverse.Transform(world);
        // вставляем в ближайшую сторону
        double Distance(int i)
        {
            var a = new Point(l.Points[i][0], l.Points[i][1]);
            var b = new Point(l.Points[(i + 1) % l.Points.Count][0], l.Points[(i + 1) % l.Points.Count][1]);
            var ab = b - a;
            var t = ab.LengthSquared == 0 ? 0 : Math.Clamp((p - a) * ab / ab.LengthSquared, 0, 1);
            return (p - (a + ab * t)).Length;
        }
        var at = l.Points.Count < 2 ? l.Points.Count : Enumerable.Range(0, l.Points.Count).MinBy(Distance) + 1;
        l.Points.Insert(at, [Math.Round(p.X), Math.Round(p.Y)]);
        Edited?.Invoke("vertex-add" + ++gesture);
    }

    void Move(object sender, MouseEventArgs e)
    {
        if (drag == Drag.None) return;
        var now = e.GetPosition(this);
        if (drag == Drag.Pan) { pan = startPan + (now - start); Refresh(); return; }
        var l = Current;
        if (l == null) return;
        var delta = (now - start) / Zoom;
        double Align(double v) => Snap ? Math.Round(v / GridSize) * GridSize : Math.Round(v);
        if (drag == Drag.Move)
        {
            if ((now - start).Length < 2) return;
            l.X = Math.Clamp(Align(startX + delta.X), -500, 500);
            l.Y = Math.Clamp(Align(startY + delta.Y), -500, 500);
        }
        else if (drag == Drag.Vertex)
        {
            var inverse = CrosshairGeometry.LayerMatrix(l);
            inverse.Invert();
            var p = inverse.Transform(ToWorld(now));
            l.Points[vertex] = [Align(p.X), Align(p.Y)];
        }
        else
        {
            var from = start - center;
            var to = now - center;
            var factor = drag == Drag.ScaleX ? Math.Abs(to.X) / Math.Max(1, Math.Abs(from.X))
                : drag == Drag.ScaleY ? Math.Abs(to.Y) / Math.Max(1, Math.Abs(from.Y))
                : to.Length / Math.Max(1, from.Length);
            var value = Math.Clamp(Math.Round(startScale * factor * 20) / 20, 0.1, 10);
            if (drag == Drag.ScaleX) l.ScaleX = value;
            else if (drag == Drag.ScaleY) l.ScaleY = value;
            else l.Scale = value;
        }
        Edited?.Invoke("drag" + gesture);
    }
}
