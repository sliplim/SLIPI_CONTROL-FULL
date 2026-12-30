using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
namespace SlipiControl;

class Sensors
{
    public static float VramUsed, VramTotal, CpuClock, GpuClock, CpuTemperature, GpuTemperature;
    readonly Computer pc = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsStorageEnabled = true, IsMotherboardEnabled = true };
    public Sensors() => pc.Open();
    public float GpuLoad;
    public float? GpuTemp, CpuTemp;

    public string Read(bool full)
    {
        var lines = new List<string>();
        GpuLoad = 0; GpuTemp = null; CpuTemp = null;
        // Диски и плату опрашивать дорого: только когда окно на виду и не чаще раза в 30 секунд.
        var slow = full && Environment.TickCount64 - lastSlow > 30000;
        if (slow) lastSlow = Environment.TickCount64;
        foreach (var h in pc.Hardware)
        {
            var light = h.HardwareType is HardwareType.Cpu or HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;
            if (light || full) Add(h, lines, light || slow);
        }
        return string.Join("\n", lines);
    }

    long lastSlow = -30000;

    void Add(IHardware h, List<string> lines, bool update)
    {
        if (update) h.Update();
        lines.Add("\n" + h.Name);
        foreach (var s in h.Sensors)
        {
            if (s.Value is not float v) continue;
            if (h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel && s.Name == "GPU Core")
            {
                if (s.SensorType == SensorType.Load) GpuLoad = Math.Max(GpuLoad, v);
                if (s.SensorType == SensorType.Temperature) GpuTemp = Math.Max(GpuTemp ?? 0, v);
            }
            if (h.HardwareType == HardwareType.Cpu && s.SensorType == SensorType.Temperature && v > 0) CpuTemp ??= v;
            if (s.SensorType == SensorType.SmallData && s.Name == "GPU Memory Used") VramUsed = v;
            if (s.SensorType == SensorType.SmallData && s.Name == "GPU Memory Total") VramTotal = v;
            if (s.SensorType == SensorType.Clock && s.Name == "GPU Core") { GpuClock = v; }
            if (h.HardwareType == HardwareType.Cpu && s.SensorType == SensorType.Clock && s.Name.StartsWith("Core #1")) CpuClock = v;
            if (s.SensorType == SensorType.Temperature && s.Name == "GPU Core") GpuTemperature = v;
            if (h.HardwareType == HardwareType.Cpu && s.SensorType == SensorType.Temperature && v > 0 && (s.Name.Contains("Package") || s.Name.Contains("Tctl"))) CpuTemperature = v;
            var text = s.SensorType switch
            {
                SensorType.Level => $"{v:0}%",
                SensorType.Data => $"{v:0.0} ГБ",
                SensorType.Load => $"{v:0}%",
                SensorType.Temperature => $"{v:0} °C",
                SensorType.Clock => $"{v:0} МГц",
                SensorType.Power => $"{v:0.0} Вт",
                SensorType.SmallData => $"{v:0} МБ",
                SensorType.Throughput => $"{v / 1048576:0.0} МБ/с",
                _ => null
            };
            if (text != null) lines.Add($"   {s.Name}: {text}");
        }
        foreach (var sub in h.SubHardware) Add(sub, lines, update);
    }
}

[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
    uint GetMonitorDevicePathCount();
}
[ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaperClass { }

// Неофициальный механизм WorkerW: обновления Windows могут его сломать.
class LiveWallpaper : Window
{
    delegate bool EnumProc(nint h, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint p, nint after, string c, string t);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, nint l);
    [DllImport("user32.dll")] static extern nint SendMessageTimeout(nint h, uint m, nint w, nint l, uint f, uint t, out nint r);
    [DllImport("user32.dll")] static extern nint SetParent(nint child, nint parent);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);

    public LiveWallpaper(string video)
    {
        WindowStyle = WindowStyle.None; ShowInTaskbar = false; ShowActivated = false;
        var media = new MediaElement { LoadedBehavior = MediaState.Manual, IsMuted = true, Stretch = Stretch.UniformToFill, Source = new Uri(video) };
        media.MediaEnded += (_, _) => { media.Position = TimeSpan.Zero; media.Play(); };
        Content = media;
        Loaded += (_, _) =>
        {
            var progman = FindWindow("Progman", null);
            SendMessageTimeout(progman, 0x052C, 0xD, 1, 0, 1000, out _);
            nint worker = 0;
            EnumWindows((top, _) =>
            {
                if (FindWindowEx(top, 0, "SHELLDLL_DefView", null) != 0) worker = FindWindowEx(0, top, "WorkerW", null);
                return true;
            }, 0);
            if (worker == 0) worker = FindWindowEx(progman, 0, "WorkerW", null);   // Windows 11 24H2+
            if (worker == 0) { MessageBox.Show(Tr.T("Эта версия Windows не дала встроить живые обои."), "SLIPI CONTROL"); Close(); return; }
            var me = new WindowInteropHelper(this).Handle;
            SetParent(me, worker);
            SetWindowPos(me, 0, 0, 0, GetSystemMetrics(78), GetSystemMetrics(79), 0x14);
            media.Play();
        };
    }
}

static class CursorService
{
    static readonly string[] Names = ["Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No", "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person"];
    static string Backup => Path.Combine(App.DataDir, "cursors.json");

    public static Dictionary<string, string> Schemes()
    {
        var result = CursorArt.Create(Names);
        foreach (var (hive, path) in new[] {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes"),
            (Registry.CurrentUser, @"Control Panel\Cursors\Schemes") })
        {
            using var key = hive.OpenSubKey(path);
            foreach (var n in key?.GetValueNames() ?? Array.Empty<string>()) result[n] = key.GetValue(n)?.ToString() ?? "";
        }
        return result;
    }

    public static void Apply(string scheme)
    {
        var files = scheme.Split(',');
        using var key = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors");
        if (!File.Exists(Backup))
            File.WriteAllText(Backup, JsonSerializer.Serialize(Names.ToDictionary(n => n,
                n => key.GetValue(n, "", RegistryValueOptions.DoNotExpandEnvironmentNames).ToString())));
        Write(key, Names.Select((n, i) => (n, i < files.Length ? files[i] : "")));
    }

    public static bool Restore()
    {
        if (!File.Exists(Backup)) return false;
        using var key = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors");
        Write(key, JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Backup)).Select(p => (p.Key, p.Value)));
        return true;
    }

    static void Write(RegistryKey key, IEnumerable<(string, string)> values)
    {
        foreach (var (n, v) in values) key.SetValue(n, v, RegistryValueKind.ExpandString);
        Native.SystemParametersInfo(0x57, 0, null, 3);
    }
}
