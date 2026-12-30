using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace SlipiControl;

public record DiskRow(double Percent, string Text);

public class Thumb(string path)
{
    public string Path => path;
    public ImageSource Image
    {
        get
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 260;
            b.UriSource = new Uri(path);
            b.EndInit();
            return b;
        }
    }
}

public class Graph : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values),
        typeof(ObservableCollection<double>), typeof(Graph), new PropertyMetadata(null, (d, e) =>
            ((ObservableCollection<double>)e.NewValue).CollectionChanged += (_, _) => ((Graph)d).InvalidateVisual()));
    public ObservableCollection<double> Values
    {
        get => (ObservableCollection<double>)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public bool NoLabels { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth - 40, h = ActualHeight - 8;
        var line = new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), 1);
        for (var p = 0; p <= 100; p += 25)
        {
            var y = 4 + h - h * p / 100;
            dc.DrawLine(line, new Point(0, y), new Point(w, y));
            if (p % 50 == 0 && !NoLabels)
                dc.DrawText(new FormattedText($"{p}%", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 10, Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(w + 6, y - 7));
        }
        if (Values is not { Count: > 1 }) return;
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            c.BeginFigure(new Point(0, 4 + h), true, true);
            for (var i = 0; i < Values.Count; i++)
                c.LineTo(new Point(i * w / (Values.Count - 1), 4 + h - h * Values[i] / 100), true, true);
            c.LineTo(new Point(w, 4 + h), false, false);
        }
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(45, 139, 92, 246)),
            new Pen(new SolidColorBrush(Color.FromRgb(139, 92, 246)), 1.5), shape);
    }
}

static class Library
{
    public static readonly string[] Categories = ["Природа", "Автомобили", "Игры", "Минимализм", "Космос", "Аниме", "Абстракция", "Неон", "Градиенты"];
    public static string Folder(string c) => System.IO.Path.Combine(App.DataDir, "Wallpapers", c);
    public static bool IsImage(string f) => new[] { ".jpg", ".jpeg", ".png", ".bmp" }.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant());

    static SolidColorBrush Fill(string hex, double opacity = 1) =>
        new((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };

    static readonly string[][] Palettes = [["#1B1F3A", "#E8795A", "#FFD29D"], ["#04101C", "#1F6F8B", "#B8F2E6"], ["#190A2B", "#9D3C72", "#FFBABA"],
        ["#020B07", "#1FBF8F", "#D7FFF1"], ["#0A0A12", "#3D5AFE", "#FF4081"], ["#1A0505", "#D7263D", "#F2C14E"], ["#050505", "#5C6370", "#E8E9EB"], ["#12062E", "#7B2FF7", "#22D1EE"]];

    public static void Create()
    {
        foreach (var category in Categories) Directory.CreateDirectory(Folder(category));
    }

    public static void Prepare(string category)
    {
        for (var v = 0; v < Palettes.Length; v++) Draw(category, v, Palettes[v]);
    }

    static void Draw(string category, int variant, string[] p)
    {
        var file = System.IO.Path.Combine(Folder(category), $"art{variant + 1}.jpg");
        if (File.Exists(file)) return;
        var rnd = new Random(variant * 31 + category.Length);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Fill(p[0]).Color, Fill(p[1]).Color, 90), null, new Rect(0, 0, 1920, 1080));
            void Circle(double x, double y, double r, string color, double o = 1) => dc.DrawEllipse(Fill(color, o), null, new Point(x, y), r, r);
            void Line(double x1, double y1, double x2, double y2, string color, double t) => dc.DrawLine(new Pen(Fill(color, .8), t), new Point(x1, y1), new Point(x2, y2));
            void Hills(double top, double swing, string color, double o)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(0, 1080), true, true);
                    for (var x = 0; x <= 1920; x += 160) c.LineTo(new Point(x, top + rnd.NextDouble() * swing), true, true);
                    c.LineTo(new Point(1920, 1080), true, false);
                }
                dc.DrawGeometry(Fill(color, o), null, g);
            }
            switch (category)
            {
                case "Природа":
                    Circle(1350, 430, 150, p[2]);
                    for (var i = 0; i < 4; i++) Hills(500 + i * 130, 200, "#05070A", .3 + i * .22);
                    break;
                case "Автомобили":
                    Circle(960, 560, 240, p[2], .9);
                    dc.DrawRectangle(Fill("#08080C"), null, new Rect(0, 600, 1920, 480));
                    for (var i = -6; i <= 6; i++) Line(960, 600, 960 + i * 330, 1080, i % 2 == 0 ? p[1] : p[2], Math.Abs(i) < 3 ? 8 : 3);
                    break;
                case "Игры":
                    for (var i = 0; i < 260; i++)
                        dc.DrawRectangle(Fill(p[1 + i % 2], rnd.NextDouble()), null, new Rect(rnd.Next(48) * 40, 1040 - rnd.Next(rnd.Next(1, 16)) * 40, 36, 36));
                    break;
                case "Минимализм":
                    Circle(1380, 540, 260, p[2], .85);
                    Line(200, 760, 900, 760, p[2], 6);
                    break;
                case "Космос":
                    for (var i = 0; i < 600; i++) Circle(rnd.Next(1920), rnd.Next(1080), rnd.NextDouble() * 2.2, "#FFFFFF", rnd.NextDouble());
                    Circle(1450, 380, 200, p[1]);
                    Circle(1500, 350, 170, p[2], .25);
                    break;
                case "Аниме":
                    for (var i = 0; i < 90; i++) Circle(rnd.Next(1920), 650 + rnd.Next(250), 40 + rnd.Next(110), "#FFFFFF", .16);
                    for (var i = 0; i < 160; i++) dc.DrawEllipse(Fill("#FFC1D9", .9), null, new Point(rnd.Next(1920), rnd.Next(1080)), 11, 5);
                    Hills(900, 80, "#120A18", 1);
                    break;
                case "Неон":
                    for (var i = 0; i <= 12; i++) { Line(i * 160, 540, i * 320 - 960, 1080, p[1], 3); Line(0, 540 + i * i * 4, 1920, 540 + i * i * 4, p[1], 2); }
                    for (var i = 1; i < 9; i++) Circle(960, 420, i * 30, p[2], .12);
                    break;
                case "Градиенты":
                    for (var i = 0; i < 6; i++) Circle(rnd.Next(1920), rnd.Next(1080), 250 + rnd.Next(400), p[1 + i % 2], .3);
                    break;
                default:
                    for (var i = 0; i < 7; i++) Hills(200 + i * 110, 260, p[1 + i % 2], .28);
                    break;
            }
        }
        var bitmap = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var jpg = new JpegBitmapEncoder { QualityLevel = 92 };
        jpg.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        jpg.Save(stream);
    }
}
