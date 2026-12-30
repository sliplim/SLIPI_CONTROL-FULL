using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace SlipiControl;

public enum LayerType { Cross, Circle, Dot, Lines, Square, Triangle, Arrows, Brackets, Segments, Chevron, Custom }
public enum LineStyle { Solid, Dashed, Dotted }

public sealed class LayerAnimation
{
    public bool Enabled { get; set; }
    public double OpacityFrom { get; set; } = 1;
    public double OpacityTo { get; set; } = 1;
    public double ScaleFrom { get; set; } = 1;
    public double ScaleTo { get; set; } = 1;
    public double Spin { get; set; }              // градусов за цикл
    public double Duration { get; set; } = 1;     // секунды
    public double Speed { get; set; } = 1;
}

public sealed class CrosshairLayer
{
    public string Name { get; set; } = "Cross";
    public LayerType Type { get; set; }
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    public string Variant { get; set; } = "";     // T / In / Out / Round / Square / Corner
    public LineStyle LineStyle { get; set; }
    public int Count { get; set; } = 4;
    public int Segments { get; set; } = 4;
    public double Length { get; set; } = 6;
    public double Thickness { get; set; } = 2;
    public double Gap { get; set; } = 3;
    public double Rotation { get; set; }
    public double Rounding { get; set; }
    public double Size { get; set; } = 4;
    public double Radius { get; set; } = 12;
    public double Spacing { get; set; } = 4;
    public string FillColor { get; set; } = "#FFFFFF";
    public double FillOpacity { get; set; } = 1;
    public double FillBlur { get; set; }
    public string OutlineColor { get; set; } = "#000000";
    public double OutlineOpacity { get; set; } = 1;
    public double OutlineWidth { get; set; }
    public double OutlineBlur { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double ScaleX { get; set; } = 1;
    public double ScaleY { get; set; } = 1;
    public double Scale { get; set; } = 1;
    public double Angle { get; set; }             // поворот всего слоя (трансформация)
    public List<double[]> Points { get; set; } = new();
    public LayerAnimation Animation { get; set; } = new();

    public static CrosshairLayer Create(LayerType type)
    {
        var l = new CrosshairLayer { Type = type, Name = type == LayerType.Custom ? "Custom Shape" : type.ToString() };
        switch (type)
        {
            case LayerType.Circle: l.Radius = 12; break;
            case LayerType.Dot: l.Size = 4; l.Count = 1; l.Rounding = 1; break;
            case LayerType.Lines: l.Count = 3; l.Length = 10; l.Gap = 6; break;
            case LayerType.Square: l.Size = 14; break;
            case LayerType.Triangle: l.Size = 16; l.Count = 1; l.Radius = 0; break;
            case LayerType.Arrows: l.Length = 8; l.Size = 6; l.Gap = 6; l.Thickness = 0; l.Variant = "In"; break;
            case LayerType.Brackets: l.Variant = "Round"; l.Radius = 15; l.Length = 80; l.Size = 18; l.Gap = 10; break;
            case LayerType.Segments: l.Radius = 13; l.Thickness = 3; l.Gap = 8; break;
            case LayerType.Chevron: l.Count = 1; l.Size = 12; l.Length = 7; l.Gap = 0; break;
            case LayerType.Custom: l.Thickness = 0; l.Points = [[0, -8], [7, 6], [0, 2], [-7, 6]]; break;
        }
        return l;
    }

    // защита от мусора в импортированных файлах
    public void Sanitize()
    {
        static double C(double v, double min, double max, double fallback) => double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
        Name ??= Type.ToString();
        Variant ??= "";
        if (!Enum.IsDefined(Type)) Type = LayerType.Cross;
        if (!Enum.IsDefined(LineStyle)) LineStyle = LineStyle.Solid;
        Count = Math.Clamp(Count, 1, 36); Segments = Math.Clamp(Segments, 1, 36);
        Length = C(Length, 0, 360, 6); Thickness = C(Thickness, 0, 64, 2); Gap = C(Gap, 0, 200, 3);
        Rotation = C(Rotation, -360, 360, 0); Rounding = C(Rounding, 0, 1, 0);
        Size = C(Size, 0, 200, 4); Radius = C(Radius, 0, 200, 12); Spacing = C(Spacing, 0, 100, 4);
        FillOpacity = C(FillOpacity, 0, 1, 1); FillBlur = C(FillBlur, 0, 30, 0);
        OutlineOpacity = C(OutlineOpacity, 0, 1, 1); OutlineWidth = C(OutlineWidth, 0, 16, 0); OutlineBlur = C(OutlineBlur, 0, 30, 0);
        X = C(X, -500, 500, 0); Y = C(Y, -500, 500, 0);
        ScaleX = C(ScaleX, 0.1, 10, 1); ScaleY = C(ScaleY, 0.1, 10, 1); Scale = C(Scale, 0.1, 10, 1); Angle = C(Angle, -360, 360, 0);
        FillColor ??= "#FFFFFF"; OutlineColor ??= "#000000";
        Points = (Points ?? new()).Where(p => p is { Length: 2 } && double.IsFinite(p[0]) && double.IsFinite(p[1])).Take(128).ToList();
        Animation ??= new();
        Animation.OpacityFrom = C(Animation.OpacityFrom, 0, 1, 1); Animation.OpacityTo = C(Animation.OpacityTo, 0, 1, 1);
        Animation.ScaleFrom = C(Animation.ScaleFrom, 0.1, 5, 1); Animation.ScaleTo = C(Animation.ScaleTo, 0.1, 5, 1);
        Animation.Spin = C(Animation.Spin, -360, 360, 0);
        Animation.Duration = C(Animation.Duration, 0.1, 10, 1); Animation.Speed = C(Animation.Speed, 0.1, 5, 1);
    }
}

public sealed class DisplaySettings
{
    public double Scale { get; set; } = 1;
    public double Opacity { get; set; } = 1;
    public string Tint { get; set; } = "#FFFFFF";
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    public bool HalfPixel { get; set; }
}

public sealed class CrosshairDoc
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Новый прицел";
    public string Category { get; set; } = "Cross";
    public bool Favorite { get; set; }
    public List<CrosshairLayer> Layers { get; set; } = new();
    public DisplaySettings Display { get; set; } = new();
    [JsonIgnore] public bool BuiltIn { get; set; }

    public CrosshairDoc Clone()
    {
        var copy = JsonSerializer.Deserialize<CrosshairDoc>(JsonSerializer.Serialize(this, CrosshairStore.Json), CrosshairStore.Json);
        copy.BuiltIn = BuiltIn;
        return copy;
    }

    public void Sanitize()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id;
        Name = string.IsNullOrWhiteSpace(Name) ? "Без названия" : Name.Trim();
        Category = string.IsNullOrWhiteSpace(Category) ? "Cross" : Category.Trim();
        Layers = (Layers ?? new()).Where(l => l != null).Take(64).ToList();
        foreach (var l in Layers) l.Sanitize();
        Display ??= new();
        Display.Scale = double.IsFinite(Display.Scale) ? Math.Clamp(Display.Scale, 0.25, 5) : 1;
        Display.Opacity = double.IsFinite(Display.Opacity) ? Math.Clamp(Display.Opacity, 0, 1) : 1;
        Display.Tint ??= "#FFFFFF";
        Display.OffsetX = Math.Clamp(Display.OffsetX, -2000, 2000);
        Display.OffsetY = Math.Clamp(Display.OffsetY, -2000, 2000);
    }
}

public sealed class CrosshairData
{
    public string Format { get; set; } = "slipi-crosshairs";
    public int Version { get; set; } = 1;
    public List<CrosshairDoc> Items { get; set; } = new();          // свои прицелы
    public List<string> Categories { get; set; } = new();           // свои категории
    public HashSet<string> Favorites { get; set; } = new();
    public HashSet<string> Hidden { get; set; } = new();            // удалённые встроенные
    public Dictionary<string, DisplaySettings> Display { get; set; } = new();  // настройки показа встроенных
    public string ActiveId { get; set; }
}

public static class CrosshairStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    static string FilePath => Path.Combine(App.DataDir, "crosshair-library.json");

    public static CrosshairData Load()
    {
        if (File.Exists(FilePath))
        {
            try { return Clean(JsonSerializer.Deserialize<CrosshairData>(File.ReadAllText(FilePath), Json)); }
            catch (Exception e)
            {
                // повреждённый файл не затираем: откладываем копию
                File.Copy(FilePath, FilePath + $".broken-{DateTime.Now:yyyyMMdd-HHmmss}", true);
                File.AppendAllText(Path.Combine(App.DataDir, "log.txt"), $"{DateTime.Now:s} crosshairs: {e}\n");
                return new CrosshairData();
            }
        }
        var data = new CrosshairData();
        Migrate(data);
        return data;
    }

    public static CrosshairData Clean(CrosshairData data)
    {
        data ??= new();
        data.Items = (data.Items ?? new()).Where(d => d != null).ToList();
        foreach (var d in data.Items) d.Sanitize();
        data.Categories ??= new();
        data.Favorites ??= new();
        data.Hidden ??= new();
        data.Display ??= new();
        return data;
    }

    public static void Save(CrosshairData data) => Write(FilePath, JsonSerializer.Serialize(data, Json));

    public static void Write(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, true);
    }

    // прицелы из прошлой версии (crosshairs.json) переносятся один раз, старый файл остаётся
    static void Migrate(CrosshairData data)
    {
        var old = Path.Combine(App.DataDir, "crosshairs.json");
        if (!File.Exists(old)) return;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(old));
            foreach (var e in json.RootElement.EnumerateArray())
            {
                string Text(string n, string d) => e.TryGetProperty(n, out var v) ? v.GetString() ?? d : d;
                double Number(string n, double d) => e.TryGetProperty(n, out var v) ? v.GetDouble() : d;
                var kind = Text("Kind", "Cross");
                var size = Number("Size", 28);
                var t = Number("Thickness", 2);
                var color = Text("Color", "#FFFFFF");
                var doc = new CrosshairDoc { Name = Text("Name", "Мой прицел") };
                CrosshairLayer Add(LayerType type)
                {
                    var l = CrosshairLayer.Create(type);
                    l.FillColor = color; l.Thickness = t;
                    doc.Layers.Add(l);
                    return l;
                }
                if (kind == "Dot") { Add(LayerType.Dot).Size = t * 2.4; doc.Category = "Dot"; }
                else if (kind is "Circle" or "RingCross")
                {
                    Add(LayerType.Circle).Radius = size / 2; doc.Category = "Circle";
                    if (kind == "RingCross") { var c = Add(LayerType.Cross); c.Gap = size * .58; c.Length = size * .27; }
                }
                else if (kind == "Chevron") { var c = Add(LayerType.Chevron); c.Size = size; c.Length = size * .58; doc.Category = "Chevrons"; }
                else
                {
                    var c = Add(LayerType.Cross); c.Gap = size / 6; c.Length = size / 3;
                    if (kind == "TShape") { c.Variant = "T"; doc.Category = "T-Shape"; }
                }
                doc.Sanitize();
                data.Items.Add(doc);
            }
        }
        catch (Exception e) { File.AppendAllText(Path.Combine(App.DataDir, "log.txt"), $"{DateTime.Now:s} migrate: {e}\n"); }
    }
}
