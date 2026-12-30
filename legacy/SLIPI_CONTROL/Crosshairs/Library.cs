using System.Globalization;
using System.Windows;

namespace SlipiControl;

// 125 встроенных прицелов. Строка: «Название|слой;слой».
// +  L T G        перекрестие      T  L T G      T-образный       x  L T G   косое (X)
// y  N L T G      N лучей          o  R T [dash|dot]  кольцо      d  S / q S точка круглая / квадратная
// r  N S R        кольцо точек     sq S T        квадрат (T=0 — залитый)
// tri S T         треугольник      ar N L W G in|out  стрелки    ch N W H T G   шевроны
// br R T ARC      дуги-скобки      bs H W T G    [ ] скобки       bc S L T  уголки
// sg N R T GAP    сегменты         ln N L T G S  лесенка линий
// Добавки: @45 поворот, #RRGGBB цвет, !1 контур, %60 непрозрачность, ~1 скругление, y6 смещение по Y
public static class CrosshairLibrary
{
    public static readonly string[] Categories =
        ["Cross", "Circle", "Dot", "Arrows", "Cross-Dot", "T-Shape", "Segments", "Brackets", "Chevrons"];

    static readonly Dictionary<string, string> Specs = new()
    {
        ["Cross"] = """
Simple|+ 6 2 3
Simple-Mini|+ 4 2 2 !1
Simple-Medium|+ 9 2 4
Simple-Out|+ 8 3 8 !1
Simple-Nano|+ 2 2 1 !1
Classic-Green|+ 6 2 3 #39FF14 !1
Thin-Long|+ 14 1 4
Heavy|+ 8 4 4 !1
Round-Soft|+ 8 4 3 ~1 !1
Sniper-Fine|+ 24 1 6 %80
Solid-Plus|+ 7 2 0 !1
Block-Plus|+ 5 4 0 !1
Clover-X|x 5 3 3 ~1 !1
Saber-X|x 12 2 4
Star-Six|y 6 7 2 3
Star-Eight|y 8 6 1 4
Trident|y 3 9 2 3
Propeller|y 3 10 4 4 ~1 #FFD400 !1
Penta|y 5 6 2 4 #00E5FF
Double-Cross|+ 5 2 3;x 3 1 8
Compass|+ 10 2 5;x 4 2 5 #FF4655
Tactical-Ticks|+ 4 2 3;+ 3 2 14 %70
Needle|+ 11 1 1 #FF2D55
Wide-Gap|+ 6 2 14 !1
Frost|+ 7 2 4 #A5F3FC ~1
Amber|+ 5 3 5 #FFB000 !1
Royal|+ 9 2 2 #A855F7 !1
Ghost|+ 8 2 4 %45
Tilted|+ 8 2 4 @22
""",
        ["Circle"] = """
Simple-Ring|o 12 2
Ring-Thin|o 9 1
Ring-Bold|o 10 4 !1
Ring-Mini|o 4 2 !1
Ring-Large|o 22 1 %80
Ring-Double|o 8 1;o 14 1 %70
Ring-Triple|o 5 1;o 10 1;o 15 1
Ring-Dashed|o 13 2 dash
Ring-Dotted|o 13 2 dot
Dot-Ring-12|r 12 2 13
Dot-Ring-8|r 8 3 11 !1
Ring+Dot|o 14 1;d 5 #39FF14
Red-Halo|o 11 2 #FF4655 !1
Cyan-Halo|o 16 3 #00E5FF %75
Target|o 6 1;o 13 2 #FFD400
Orbit|o 10 1;r 4 4 16
Gunsight|o 16 1;+ 5 1 14
Donut|o 7 5 %55
Ring-Ticks|o 11 2;+ 5 2 11
""",
        ["Dot"] = """
Dot-1px|q 1
Square-2x2|q 2
Square-4x4|q 4
Square-6x6|q 6 !1
Dot-Micro|d 3 !1
Simple-4x4|d 4 !1
Dot-Medium|d 6 !1
Simple-Big|d 11 !1
Dot-Huge|d 16 %70
Green-Dot|d 5 #39FF14 !1
Red-Dot|d 5 #FF2D55 !1
Glow-Cyan|d 14 #00E5FF %35;d 4 #FFFFFF
Bullseye|d 3 #FF4655;o 5 2
Diamond|q 6 @45 !1
Twin-Dots|r 2 3 6 !1
Triple-Dots|r 3 3 7
Quad-Dots|r 4 3 8 @45 #FFD400
""",
        ["Arrows"] = """
Simple-Big-Arrows|ar 4 10 6 8 in;d 5
Dot-Arrows-In|ar 4 5 5 7 in !1;d 4
Dot-Arrows-Out|ar 4 7 9 7 out !1;d 6
Royal-Y-Shape|ar 3 8 8 9 out #A855F7 !1;d 4 #FFD400
Pincer|ar 2 10 7 5 in @90
X-Arrows|ar 4 8 6 6 in @45 !1
Hex-Arrows|ar 6 6 4 8 in
Octo-Darts|ar 8 5 3 10 in %85
Outward-Big|ar 4 12 12 10 out #FF4655 !1
Needle-Arrows|ar 4 16 3 4 in
Arrow-Lines|ar 2 5 6 16 out @90;ln 1 7 2 0 0;+ 2 2 1
Triangle-Focus|ar 3 9 10 6 in @180 #00E5FF
""",
        ["Cross-Dot"] = """
Classic-Dot|+ 6 2 4;d 2
Green-Dot-Cross|+ 7 2 5 !1;d 4 #39FF14 !1
Micro-Dot|+ 3 1 3;q 1
Cross-Ring-Dot|+ 8 2 8;o 8 2 dash #00E5FF;d 3
CrossX-Dot|x 7 2 4 !1;d 3
Ring+Cross|o 14 3 !1;+ 5 2 0
Heavy-Dot|+ 6 4 6 !1;d 6 !1
Y-Dot|y 3 7 2 5;d 3 #FF4655
Long-Dot|+ 16 1 7;d 3
Star-Dot|y 8 4 1 6;d 4
Square-Dot-Cross|+ 5 2 7;sq 7 1
""",
        ["T-Shape"] = """
Micro-T|T 4 2 2 !1
Simple-T|T 7 2 3
T-Bold|T 8 4 4 !1
T-Long|T 16 1 5
T-Green|T 6 2 4 #39FF14 !1
T-Dot|T 7 2 5;d 3
T-Chevron|T 6 3 6 !1;ch 1 9 5 2 0
T-Wide|T 8 2 12 ~1
T-Ring|T 5 2 9;o 7 1
T-Red-Core|T 9 2 2 #FF4655;q 2 #FFFFFF
""",
        ["Segments"] = """
Quad-Arc|sg 4 13 3 10 @45
Rusty-RedDot|sg 4 14 3 9 #FF2D55;d 4 #FF2D55
Tri-Arc|sg 3 13 2 8
Hex-Ring|sg 6 12 2 4
Twelve-Ticks|sg 12 14 4 4
Half-Moons|sg 2 12 3 10 @90
Lines-Dot|ln 1 6 2 9 0;d 2
Range-Ladder|ln 4 10 1 6 5
SQ-Dot|bc 16 4 2;+ 2 1 3;q 2
Repair-Progress|br 13 3 180 @90 %35
""",
        ["Brackets"] = """
Simple-Brackets|br 15 2 80
Brackets-Dot|br 14 2 100;d 3
Brackets-Plus|br 15 2 70;+ 2 2 0
Brackets-Ring|br 16 3 70 !1;o 6 2
Horizon|br 14 4 90 @90;d 4
Thick-Guards|br 12 6 100 %60;d 3
Square-Brackets|bs 18 4 2 10 !1
Corner-Box|bc 22 6 2
Bracket-Scope|bs 24 6 1 14 #00E5FF;+ 3 1 2
""",
        ["Chevrons"] = """
Chevron|ch 1 12 7 2 0 !1
Chevron-Mini|ch 1 8 5 2 0
Chevron-Bold|ch 1 16 9 4 0 !1
Chevron-Stack|ch 1 12 6 2 0;ch 1 12 6 2 6 %60
Chevron-Quad|ch 4 8 4 2 8 @180
Chevron-Dot|ch 1 14 7 2 5 #39FF14;d 3
Chevron-Trio|ch 3 8 5 2 8 #FF4655
Chevron-Wings|ch 2 10 6 2 9 @90
"""
    };

    static List<CrosshairDoc> cache;

    public static List<CrosshairDoc> All()
    {
        if (cache == null)
        {
            cache = new();
            foreach (var category in Categories)
                foreach (var line in Specs[category].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    cache.Add(Parse(category, line));
        }
        return cache.Select(d => d.Clone()).ToList();
    }

    static CrosshairDoc Parse(string category, string line)
    {
        var parts = line.Split('|');
        var doc = new CrosshairDoc { Id = "builtin:" + category + "/" + parts[0], Name = parts[0], Category = category, BuiltIn = true };
        foreach (var chunk in parts[1].Split(';')) doc.Layers.Add(ParseLayer(chunk.Trim()));
        // нечётная толщина первого слоя: полпикселя, чтобы линии были чёткими
        var first = doc.Layers[0];
        var width = first.Type == LayerType.Dot ? first.Size : first.Thickness;
        doc.Display.HalfPixel = Math.Abs(width % 2 - 1) < 0.01;
        return doc;
    }

    static CrosshairLayer ParseLayer(string text)
    {
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var numbers = new List<double>();
        foreach (var t in tokens.Skip(1))
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) numbers.Add(v);
        double N(int i) => numbers[i];

        var layer = new CrosshairLayer();
        switch (tokens[0])
        {
            case "+": case "T": case "x":
                layer = CrosshairLayer.Create(LayerType.Cross);
                layer.Length = N(0); layer.Thickness = N(1); layer.Gap = N(2);
                if (tokens[0] == "T") layer.Variant = "T";
                if (tokens[0] == "x") { layer.Rotation = 45; layer.Name = "Cross X"; }
                break;
            case "y":
                layer = CrosshairLayer.Create(LayerType.Cross);
                layer.Count = (int)N(0); layer.Length = N(1); layer.Thickness = N(2); layer.Gap = N(3);
                break;
            case "o":
                layer = CrosshairLayer.Create(LayerType.Circle);
                layer.Radius = N(0); layer.Thickness = N(1);
                if (tokens.Contains("dash")) layer.LineStyle = LineStyle.Dashed;
                if (tokens.Contains("dot")) layer.LineStyle = LineStyle.Dotted;
                break;
            case "d": case "q":
                layer = CrosshairLayer.Create(LayerType.Dot);
                layer.Size = N(0); layer.Rounding = tokens[0] == "d" ? 1 : 0;
                break;
            case "r":
                layer = CrosshairLayer.Create(LayerType.Dot);
                layer.Count = (int)N(0); layer.Size = N(1); layer.Radius = N(2);
                break;
            case "sq":
                layer = CrosshairLayer.Create(LayerType.Square);
                layer.Size = N(0); layer.Thickness = N(1);
                break;
            case "tri":
                layer = CrosshairLayer.Create(LayerType.Triangle);
                layer.Size = N(0); layer.Thickness = N(1);
                break;
            case "ar":
                layer = CrosshairLayer.Create(LayerType.Arrows);
                layer.Count = (int)N(0); layer.Length = N(1); layer.Size = N(2); layer.Gap = N(3);
                layer.Variant = tokens.Contains("out") ? "Out" : "In";
                break;
            case "ch":
                layer = CrosshairLayer.Create(LayerType.Chevron);
                layer.Count = (int)N(0); layer.Size = N(1); layer.Length = N(2); layer.Thickness = N(3); layer.Gap = N(4);
                break;
            case "br":
                layer = CrosshairLayer.Create(LayerType.Brackets);
                layer.Radius = N(0); layer.Thickness = N(1); layer.Length = N(2); layer.Variant = "Round";
                break;
            case "bs":
                layer = CrosshairLayer.Create(LayerType.Brackets);
                layer.Size = N(0); layer.Length = N(1); layer.Thickness = N(2); layer.Gap = N(3); layer.Variant = "Square";
                break;
            case "bc":
                layer = CrosshairLayer.Create(LayerType.Brackets);
                layer.Size = N(0); layer.Length = N(1); layer.Thickness = N(2); layer.Variant = "Corner";
                break;
            case "sg":
                layer = CrosshairLayer.Create(LayerType.Segments);
                layer.Segments = (int)N(0); layer.Radius = N(1); layer.Thickness = N(2); layer.Gap = N(3);
                break;
            case "ln":
                layer = CrosshairLayer.Create(LayerType.Lines);
                layer.Count = (int)N(0); layer.Length = N(1); layer.Thickness = N(2); layer.Gap = N(3); layer.Spacing = N(4);
                break;
        }

        foreach (var t in tokens.Skip(1))
        {
            double V() => double.Parse(t[1..], CultureInfo.InvariantCulture);
            if (t[0] == '@') layer.Rotation += V();
            else if (t[0] == '#') layer.FillColor = t;
            else if (t[0] == '!') layer.OutlineWidth = V();
            else if (t[0] == '%') layer.FillOpacity = V() / 100;
            else if (t[0] == '~') layer.Rounding = V();
            else if (t[0] == 'y' && t.Length > 1) layer.Y = V();
        }
        return layer;
    }
}
