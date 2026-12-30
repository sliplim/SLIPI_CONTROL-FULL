using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
namespace SlipiControl;

public partial class MainViewModel
{
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(nint hwnd, string root, uint flags);

    public string SensorText { get; private set; } = "Чтение датчиков…";
    public string[] Categories => Library.Categories;
    string category = "Космос";
    public string Category { get => category; set { category = value; Notify(nameof(Gallery)); } }
    public List<Thumb> Gallery
    {
        get
        {
            Library.Prepare(category);
            return Directory.GetFiles(Library.Folder(category)).Where(Library.IsImage).Select(f => new Thumb(f)).ToList();
        }
    }
    public Thumb SelectedWallpaper { get => null; set { if (value != null) { Preview = value.Path; Notify(nameof(Preview)); } } }
    public ObservableCollection<double> GpuHistory { get; } = new(new double[60]);
    public string GpuText { get; private set; } = "Видеокарта: чтение датчиков…";
    public List<string> Monitors { get; private set; }
    public int Monitor { get; set; }
    public Dictionary<string, string> CursorSchemes { get; } = CursorService.Schemes();
    public string CursorScheme { get; set; }
    public List<TempFile> BigFiles { get; private set; } = new();
    public ICommand Admin { get; private set; }
    public ICommand EmptyBin { get; private set; }
    public ICommand FindBig { get; private set; }
    public ICommand RecycleBig { get; private set; }
    public ICommand MonitorApply { get; private set; }
    public ICommand RandomPick { get; private set; }
    public ICommand Rotate { get; private set; }
    public ICommand OpenLibrary { get; private set; }
    public ICommand Live { get; private set; }
    public ICommand StopLive { get; private set; }
    public ICommand CursorApply { get; private set; }
    public ICommand CursorRestore { get; private set; }

    LiveWallpaper live;

    void InitExtras()
    {
        Library.Create();
        var desktop = (IDesktopWallpaper)new DesktopWallpaperClass();
        Monitors = Enumerable.Range(1, (int)desktop.GetMonitorDevicePathCount()).Select(i => $"Монитор {i}").ToList();
        var rotation = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };

        string RandomImage()
        {
            var files = Directory.GetFiles(Library.Folder(Category))
                .Where(f => new[] { ".jpg", ".jpeg", ".png", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant())).ToArray();
            return files.Length == 0 ? null : files[Random.Shared.Next(files.Length)];
        }
        void Backup() => File.WriteAllText(Path.Combine(App.DataDir, "wallpaper.bak"), WallpaperService.Get());

        rotation.Tick += (_, _) => { if (RandomImage() is string f) WallpaperService.Set(f); };
        Rotate = new Command(() =>
        {
            if (rotation.IsEnabled) { rotation.Stop(); Say("Автосмена выключена."); return; }
            Backup(); rotation.Start();
            Say("Автосмена каждые 10 минут, пока программа открыта.");
        });
        RandomPick = new Command(() =>
        {
            Preview = RandomImage(); Notify(nameof(Preview));
            Say(Preview == null ? "В этой категории пока нет картинок: добавьте их в папку." : "Нажмите «Применить выбранные».");
        });
        OpenLibrary = new Command(() => Process.Start(new ProcessStartInfo(Library.Folder(Category)) { UseShellExecute = true }));
        MonitorApply = new Command(() =>
        {
            if (Preview == null) { Say("Сначала выберите изображение."); return; }
            Backup();
            desktop.SetWallpaper(desktop.GetMonitorDevicePathAt((uint)Monitor), Preview);
            Say("Обои установлены на выбранный монитор.");
        });
        Live = new Command(() =>
        {
            var dialog = new OpenFileDialog { Filter = "Видео|*.mp4;*.wmv" };
            if (dialog.ShowDialog() != true) return;
            live?.Close();
            live = new LiveWallpaper(dialog.FileName);
            live.Show();
        });
        StopLive = new Command(() => live?.Close());
        CursorApply = new Command(() => { if (CursorScheme != null) { CursorService.Apply(CursorScheme); Say("Схема курсоров применена."); } });
        CursorRestore = new Command(() => Say(CursorService.Restore() ? "Прежние курсоры восстановлены." : "Резервной копии курсоров нет."));

        EmptyBin = new Command(() => SHEmptyRecycleBin(0, null, 0));   // Windows сама спросит подтверждение
        FindBig = new Command(async () =>
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            BigFiles = await Task.Run(() => new DirectoryInfo(folder).EnumerateFiles("*", options)
                .Where(f => f.Length > 100 * 1048576L).OrderByDescending(f => f.Length)
                .Select(f => new TempFile(f.FullName, f.Length) { Selected = false }).ToList());
            Notify(nameof(BigFiles));
            Say($"Файлов больше 100 МБ в папке Downloads: {BigFiles.Count}");
        });
        RecycleBig = new Command(() =>
        {
            var chosen = BigFiles.Where(f => f.Selected).ToList();
            if (chosen.Count == 0 || !Ask($"Переместить в корзину файлов: {chosen.Count}?")) return;
            foreach (var f in chosen)
                FileSystem.DeleteFile(f.FullName, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
            BigFiles = BigFiles.Where(f => File.Exists(f.FullName)).ToList();
            Notify(nameof(BigFiles));
        });
        Admin = new Command(() =>
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        });

        InitProcesses();
        InitMore();
        _ = ReadSensors();
    }

    async Task ReadSensors()
    {
        try
        {
            var sensors = await Task.Run(() => new Sensors());
            while (true)
            {
                var main = Application.Current.MainWindow;
                var shown = main is { IsVisible: true };
                var full = shown && main.IsActive;
                var text = await Task.Run(() => sensors.Read(full));
                if (full) SensorText = text;
                Push(GpuHistory, sensors.GpuLoad);
                GpuLoad = sensors.GpuLoad; tempCpu = sensors.CpuTemp; tempGpu = sensors.GpuTemp;
                var gpuTemp = sensors.GpuTemp is float g ? $"{g:0} °C" : "нет датчика";
                var cpuTemp = sensors.CpuTemp is float c ? $"{c:0} °C" : "нет датчика (нужны PawnIO и права администратора)";
                GpuText = $"Видеокарта: {sensors.GpuLoad:0}%, {gpuTemp}. Температура CPU: {cpuTemp}";
                Notify(nameof(SensorText), nameof(GpuText));
                await Task.Delay(full ? 2000 : shown || Application.Current.Windows.Count > 1 ? 4000 : 15000);
            }
        }
        catch (Exception e)
        {
            SensorText = "Датчики недоступны: " + e.Message;
            Notify(nameof(SensorText));
        }
    }
}
