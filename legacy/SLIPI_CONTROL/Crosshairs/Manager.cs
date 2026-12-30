using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SlipiControl;

// Прозрачное окно поверх всего. Щелчки проходят насквозь, фокус не забирает.
public sealed class CrosshairOverlay
{
    [DllImport("user32.dll")] static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    Window window;
    CrosshairVisual visual;
    DispatcherTimer timer;
    CrosshairDoc doc;

    public bool IsOn => window != null;

    public void Show(CrosshairDoc value)
    {
        doc = value.Clone();
        if (window == null)
        {
            visual = new CrosshairVisual();
            var canvas = new Canvas();
            canvas.Children.Add(visual);
            window = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                Topmost = true, ShowInTaskbar = false, ShowActivated = false, Focusable = false, IsHitTestVisible = false,
                Width = 1, Height = 1, Content = canvas, Title = "SLIPI Crosshair"
            };
            var created = window;
            window.SourceInitialized += (_, _) =>
            {
                var handle = new WindowInteropHelper(created).Handle;
                // TRANSPARENT | TOOLWINDOW | LAYERED | NOACTIVATE
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x80 | 0x80000 | 0x8000000);
            };
            window.Closed += (_, _) => { visual.Stop(); timer.Stop(); if (window == created) window = null; };
            window.Show();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => Place();
            timer.Start();
        }
        Place();
        visual.Show(doc, true);
    }

    // позиция считается в физических пикселях: 1 пиксель прицела = 1 пиксель экрана
    void Place()
    {
        if (window == null) return;
        var handle = new WindowInteropHelper(window).Handle;
        var dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var d = doc.Display;
        var half = (int)Math.Ceiling(CrosshairVisual.Extent(doc) * d.Scale * 2) + 4;   // запас под анимацию
        var shift = d.HalfPixel ? 0.5 : 0;
        var k = d.Scale / dpi;
        visual.RenderTransform = new MatrixTransform(k, 0, 0, k, (half + shift) / dpi, (half + shift) / dpi);
        var x = GetSystemMetrics(0) / 2 - half + d.OffsetX;
        var y = GetSystemMetrics(1) / 2 - half + d.OffsetY;
        SetWindowPos(handle, -1, x, y, half * 2, half * 2, 0x0010);   // HWND_TOPMOST, без активации
    }

    public void Hide()
    {
        window?.Close();
        window = null;
    }
}

public sealed class CrosshairManager
{
    public CrosshairData Data { get; private set; }
    public List<CrosshairDoc> Builtins { get; private set; }
    public CrosshairOverlay Overlay { get; } = new();

    public CrosshairManager()
    {
        Data = CrosshairStore.Load();
        LoadBuiltins();
    }

    void LoadBuiltins()
    {
        Builtins = CrosshairLibrary.All();
        foreach (var d in Builtins)
        {
            d.Favorite = Data.Favorites.Contains(d.Id);
            if (Data.Display.TryGetValue(d.Id, out var display)) d.Display = display;
        }
    }

    public IEnumerable<CrosshairDoc> All => Builtins.Where(d => !Data.Hidden.Contains(d.Id)).Concat(Data.Items);
    public IEnumerable<string> Categories => CrosshairLibrary.Categories.Concat(Data.Categories)
        .Concat(Data.Items.Select(d => d.Category)).Distinct(StringComparer.OrdinalIgnoreCase);
    public CrosshairDoc Find(string id) => All.FirstOrDefault(d => d.Id == id);
    public CrosshairDoc Active => Find(Data.ActiveId) ?? All.FirstOrDefault();

    public void Save() => CrosshairStore.Save(Data);

    public void Apply(CrosshairDoc doc)
    {
        Data.ActiveId = doc.Id;
        Save();
        Overlay.Show(doc);
    }

    // включённый оверлей перечитывает активный прицел
    public void Refresh()
    {
        if (!Overlay.IsOn) return;
        if (Active is { } doc) Overlay.Show(doc);
        else Overlay.Hide();
    }

    public void Store(CrosshairDoc doc)
    {
        doc.Sanitize();
        var i = Data.Items.FindIndex(d => d.Id == doc.Id);
        if (i >= 0) Data.Items[i] = doc.Clone(); else Data.Items.Add(doc.Clone());
        Save();
        Refresh();
    }

    public CrosshairDoc Copy(CrosshairDoc source, string name)
    {
        var copy = source.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.BuiltIn = false;
        copy.Favorite = false;
        copy.Name = name;
        return copy;
    }

    public void Delete(CrosshairDoc doc)
    {
        if (doc.BuiltIn) Data.Hidden.Add(doc.Id);
        else Data.Items.RemoveAll(d => d.Id == doc.Id);
        Save();
        Refresh();
    }

    public void Favorite(CrosshairDoc doc)
    {
        doc.Favorite = !doc.Favorite;
        if (doc.BuiltIn) { if (doc.Favorite) Data.Favorites.Add(doc.Id); else Data.Favorites.Remove(doc.Id); }
        Save();
    }

    public void SaveDisplay(CrosshairDoc doc)
    {
        if (doc.BuiltIn) Data.Display[doc.Id] = doc.Display;
        Save();
        if (doc.Id == Data.ActiveId) Refresh();
    }

    public void RestoreBuiltins() { Data.Hidden.Clear(); Save(); }

    // принимает один прицел, список или резервную копию
    public int Import(string path)
    {
        if (new FileInfo(path).Length > 5_000_000) throw new InvalidDataException(Ui.L("Файл слишком большой.", "File is too large."));
        var text = File.ReadAllText(path);
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        bool Has(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.EnumerateObject().Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        List<CrosshairDoc> items;
        if (root.ValueKind == JsonValueKind.Array) items = JsonSerializer.Deserialize<List<CrosshairDoc>>(text, CrosshairStore.Json);
        else if (Has(root, "Items")) items = JsonSerializer.Deserialize<CrosshairData>(text, CrosshairStore.Json).Items;
        else if (Has(root, "Layers")) items = [JsonSerializer.Deserialize<CrosshairDoc>(text, CrosshairStore.Json)];
        else throw new InvalidDataException(Ui.L("Это не файл прицелов SLIPI.", "Not a SLIPI crosshair file."));

        var count = 0;
        foreach (var doc in items.Where(d => d?.Layers is { Count: > 0 }))
        {
            doc.Sanitize();
            doc.Id = Guid.NewGuid().ToString("N");   // не затираем существующие
            Data.Items.Add(doc);
            count++;
        }
        Save();
        return count;
    }

    public void Backup(string path) => CrosshairStore.Write(path, JsonSerializer.Serialize(Data, CrosshairStore.Json));

    public void Restore(string path)
    {
        var restored = JsonSerializer.Deserialize<CrosshairData>(File.ReadAllText(path), CrosshairStore.Json);
        if (restored?.Format != "slipi-crosshairs" || restored.Items == null)
            throw new InvalidDataException(Ui.L("Это не резервная копия библиотеки.", "Not a library backup."));
        Backup(Path.Combine(App.DataDir, $"crosshairs-before-restore-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
        Data = CrosshairStore.Clean(restored);
        LoadBuiltins();
        Save();
        Refresh();
    }
}
