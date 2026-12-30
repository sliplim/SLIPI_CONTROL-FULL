using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
namespace SlipiControl;

public static class Icons
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public nint hIcon; public int iIcon; public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string displayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string typeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(nint h, uint flags, [Out] char[] name, ref int size);
    static readonly ConcurrentDictionary<string, ImageSource> Cache = new();

    public static string PathOf(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == 0) return null;
        var buffer = new char[1024];
        var size = buffer.Length;
        var ok = QueryFullProcessImageName(h, 0, buffer, ref size);
        CloseHandle(h);
        return ok ? new string(buffer, 0, size) : null;
    }

    // Значок файла; если путь недоступен, стандартный значок программы.
    public static ImageSource Get(string path) => Cache.GetOrAdd(path ?? "", p =>
    {
        var info = new SHFILEINFO();
        var exists = File.Exists(p);
        SHGetFileInfo(exists ? p : ".exe", 0x80, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), exists ? 0x100u : 0x110u);
        if (info.hIcon == 0) return null;
        var image = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        image.Freeze();
        DestroyIcon(info.hIcon);
        return image;
    });
}

static class CursorArt
{
    public static Dictionary<string, string> Create(string[] names)
    {
        var folder = Path.Combine(App.DataDir, "Cursors");
        Directory.CreateDirectory(folder);
        var result = new Dictionary<string, string>();
        foreach (var (title, color) in new[] { ("Синий", "#4C8DFF"), ("Мятный", "#1FBF8F"), ("Розовый", "#FF6FB5"), ("Оранжевый", "#FF9F43"),
            ("Фиолетовый", "#9B6CFF"), ("Красный", "#FF4D4D"), ("Золотой", "#F2C14E"), ("Чёрный", "#111111") })
        {
            var arrow = Path.Combine(folder, title + "-arrow.cur");
            var hand = Path.Combine(folder, title + "-hand.cur");
            Save(arrow, color, "M 2,2 L 2,25 L 8,20 L 12,29 L 17,27 L 13,18 L 21,18 Z", 2, 2);
            Save(hand, color, "M 10,3 L 15,3 L 15,14 L 27,17 L 25,29 L 12,29 L 4,19 L 7,16 L 10,19 Z", 12, 3);
            result["SLIPI " + title] = string.Join(",", names.Select(n => n == "Arrow" ? arrow : n == "Hand" ? hand : ""));
        }
        return result;
    }

    static void Save(string file, string color, string shape, short hotX, short hotY)
    {
        if (File.Exists(file)) return;
        const int n = 32;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawGeometry(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), new Pen(Brushes.White, 1.5), Geometry.Parse(shape));
        var bitmap = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[n * n * 4];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, n * 4, 0);
        using var w = new BinaryWriter(File.Create(file));
        w.Write((short)0); w.Write((short)2); w.Write((short)1);
        w.Write((byte)n); w.Write((byte)n); w.Write((short)0);
        w.Write(hotX); w.Write(hotY);
        w.Write(40 + pixels.Length + n * 4); w.Write(22);
        w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32); w.Write(new byte[24]);
        for (var y = n - 1; y >= 0; y--) w.Write(pixels, y * n * 4, n * 4);
        w.Write(new byte[n * 4]);
    }
}

public record AppRow(string Name, string Publisher, string Size, string UninstallCommand, string IconPath)
{
    public ImageSource Icon => Icons.Get(IconPath);
}

public partial class MainViewModel
{
    List<AppRow> apps = new();
    string appSearch = "";
    public string AppSearch { get => appSearch; set { appSearch = value; Notify(nameof(InstalledApps)); } }
    public List<AppRow> InstalledApps => apps.Where(a => a.Name.Contains(appSearch, StringComparison.OrdinalIgnoreCase)).ToList();
    public AppRow SelectedApp { get; set; }
    public List<Tweak> Customs { get; } = Tweak.Custom();
    public ICommand Uninstall { get; private set; }
    public ICommand ApplyAll { get; private set; }
    public ICommand RevertAll { get; private set; }

    static List<AppRow> ReadApps()
    {
        var list = new List<AppRow>();
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var root in new[] { Registry.LocalMachine.OpenSubKey(path), Registry.CurrentUser.OpenSubKey(path),
            Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall") })
        {
            if (root == null) continue;
            using (root)
                foreach (var n in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(n);
                    if (k?.GetValue("DisplayName") is not string name || k.GetValue("UninstallString") is not string command
                        || k.GetValue("SystemComponent") is 1) continue;
                    var size = k.GetValue("EstimatedSize") is int kb ? $"{kb / 1024} МБ" : "—";
                    var icon = k.GetValue("DisplayIcon")?.ToString().Split(',')[0].Trim('"');
                    list.Add(new AppRow(name, k.GetValue("Publisher")?.ToString() ?? "—", size, command, icon));
                }
        }
        return list.DistinctBy(a => a.Name).OrderBy(a => a.Name).ToList();
    }

    void InitMore()
    {
        apps = ReadApps();
        Uninstall = new Command(() =>
        {
            var app = SelectedApp;
            if (app == null) { Say("Выберите программу."); return; }
            if (!Ask($"Запустить удаление «{app.Name}»?")) return;
            var s = app.UninstallCommand.Trim();
            var end = s.StartsWith('"') ? s.IndexOf('"', 1) + 1 : s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4;
            if (end > 3) Process.Start(new ProcessStartInfo(s[..end].Trim('"'), s[end..]) { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true });
        });
        ApplyAll = new Command(() =>
        {
            if (!Ask("Применить все настройки, для которых не нужны права администратора?")) return;
            foreach (var t in Tweaks.Where(t => !t.Admin)) t.Off = true;
        });
        RevertAll = new Command(() =>
        {
            foreach (var t in Tweaks.Where(t => !t.Admin && t.Off)) t.Off = false;
        });
    }
}
