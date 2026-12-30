using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
namespace SlipiControl;

public class Command(Action run) : ICommand
{
    public event EventHandler CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object p) => true;
    public void Execute(object p) => run();
}

public partial class MainViewModel : INotifyPropertyChanged
{
    static string L(string ru, string en) => Tr.English ? en : ru;
    public event PropertyChangedEventHandler PropertyChanged;
    void Notify(params string[] names)
    {
        foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public string Hardware => SystemService.Hardware();
    public string CpuText { get; private set; }
    public string RamText { get; private set; }
    public List<DiskRow> Disks { get; private set; }
    public string Summary { get; private set; }
    public string Health { get; private set; }
    public string Status { get; private set; }
    public string Preview { get; private set; }
    public ObservableCollection<double> CpuHistory { get; } = new(new double[60]);
    public ObservableCollection<double> RamHistory { get; } = new(new double[60]);
    public List<TempFile> Files { get; private set; } = new();
    public List<StartupItem> Startup { get; } = StartupService.Load();
    public ICommand Scan { get; }
    public ICommand Clean { get; }
    public ICommand Pick { get; }
    public ICommand Apply { get; }
    public ICommand Undo { get; }
    public ICommand Theme { get; }

    long idle, total, rx, tx;

    static bool Ask(string text) => MessageBox.Show(Tr.T(text), "SLIPI CONTROL",
        MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    void Say(string text) { Status = Tr.T(text); Notify(nameof(Status)); }

    public MainViewModel()
    {
        var backup = Path.Combine(App.DataDir, "wallpaper.bak");

        Scan = new Command(async () =>
        {
            Say(L("Поиск…", "Searching…"));
            Files = await Task.Run(() => CleanupService.Scan());
            Notify(nameof(Files));
            Say(L($"Найдено файлов старше суток: {Files.Count}, {Files.Sum(f => f.Size) / 1048576.0:0} МБ", $"Files older than one day: {Files.Count}, {Files.Sum(f => f.Size) / 1048576.0:0} MB"));
        });
        Clean = new Command(async () =>
        {
            var chosen = Files.Where(f => f.Selected).ToList();
            if (chosen.Count == 0 || !Ask(L($"Удалить файлов: {chosen.Count}? Восстановить их будет нельзя.", $"Delete {chosen.Count} files? This cannot be undone."))) return;
            var deleted = await Task.Run(() => CleanupService.Delete(chosen));
            Files = new();
            Notify(nameof(Files));
            Log(L($"очистка: удалено файлов {deleted}", $"cleanup: deleted {deleted} files"));
            Say(L($"Удалено {deleted} из {chosen.Count}. Занятые и недоступные файлы пропущены.", $"Deleted {deleted} of {chosen.Count}. Files in use or inaccessible were skipped."));
        });
        Pick = new Command(() =>
        {
            var dialog = new OpenFileDialog { Filter = L("Изображения|*.jpg;*.jpeg;*.png;*.bmp", "Images|*.jpg;*.jpeg;*.png;*.bmp") };
            if (dialog.ShowDialog() != true) return;
            Preview = dialog.FileName;
            Notify(nameof(Preview));
        });
        Apply = new Command(() =>
        {
            if (Preview == null) { Say(L("Сначала выберите изображение.", "Choose an image first.")); return; }
            if (!Ask(L("Установить выбранные обои?", "Set the selected wallpaper?"))) return;
            File.WriteAllText(backup, WallpaperService.Get());
            Say(WallpaperService.Set(Preview) ? L("Обои установлены.", "Wallpaper applied.") : L("Windows не приняла это изображение.", "Windows could not apply this image."));
        });
        Undo = new Command(() =>
        {
            if (!File.Exists(backup)) { Say(L("Сохранённых прежних обоев нет.", "No previous wallpaper backup was found.")); return; }
            Say(WallpaperService.Set(File.ReadAllText(backup)) ? L("Прежние обои восстановлены.", "Previous wallpaper restored.") : L("Не удалось восстановить обои.", "Could not restore the previous wallpaper."));
        });
        Theme = new Command(async () =>
        {
            var light = await Task.Run(() => ThemeService.Toggle());
            Say(light ? L("Включена светлая тема Windows.", "Windows light theme enabled.") : L("Включена тёмная тема Windows.", "Windows dark theme enabled."));
        });

        InitExtras();
        (idle, total) = SystemService.CpuTimes();
        (rx, tx) = SystemService.NetworkBytes();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
    }

    static void Push(ObservableCollection<double> history, double value)
    {
        history.RemoveAt(0);
        history.Add(value);
    }

    int skipped;
    long lastTick = Environment.TickCount64;

    void Tick()
    {
        // Окно в трее и виджета нет: достаточно раза в 5 секунд.
        if (Application.Current.Windows.OfType<Window>().All(w => !w.IsVisible) && ++skipped < 5) return;
        skipped = 0;
        var seconds = Math.Max(1, (Environment.TickCount64 - lastTick) / 1000.0);
        lastTick = Environment.TickCount64;
        var (i, t) = SystemService.CpuTimes();
        var cpu = t == total ? 0 : Math.Clamp(100.0 * (1 - (double)(i - idle) / (t - total)), 0, 100);
        (idle, total) = (i, t);
        var mem = SystemService.Memory();
        Push(CpuHistory, cpu);
        Push(RamHistory, mem.MemoryLoad);

        var (r, s) = SystemService.NetworkBytes();
        var down = Math.Max(0, r - rx) / 1024.0 / seconds;
        var up = Math.Max(0, s - tx) / 1024.0 / seconds;
        (rx, tx) = (r, s);

        const double GB = 1073741824.0;
        CpuText = L($"Процессор: {cpu:0}% (за 60 секунд)", $"CPU: {cpu:0}% (60-second average)");
        RamText = L($"ОЗУ: {mem.MemoryLoad}%, занято {(mem.TotalPhys - mem.AvailPhys) / GB:0.0} из {mem.TotalPhys / GB:0.0} ГБ", $"RAM: {mem.MemoryLoad}% used, {(mem.TotalPhys - mem.AvailPhys) / GB:0.0} of {mem.TotalPhys / GB:0.0} GB");

        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
        var up_ = TimeSpan.FromMilliseconds(Environment.TickCount64);
        Disks = drives.Select(d => { var used = 100 - 100.0 * d.TotalFreeSpace / d.TotalSize;
            return new DiskRow(used, L($"Диск {d.Name} занято {used:0}%, свободно {d.TotalFreeSpace / GB:0} ГБ", $"Drive {d.Name}: {used:0}% used, {d.TotalFreeSpace / GB:0} GB free")); }).ToList();
        Summary = L($"Сеть: приём {down:0} КБ/с, отдача {up:0} КБ/с\\nВремя работы: {up_.Days} д {up_.Hours} ч {up_.Minutes} мин",
            $"Network: ↓ {down:0} KB/s, ↑ {up:0} KB/s\\nUptime: {up_.Days}d {up_.Hours}h {up_.Minutes}m");

        var issues = new List<string>();
        if (mem.MemoryLoad > 85) issues.Add(L("Оперативная память используется интенсивно.", "Memory usage is high."));
        if (CpuHistory.TakeLast(10).Average() > 90) issues.Add(L("Процессор загружен выше 90% последние 10 секунд.", "CPU usage has been above 90% for the last 10 seconds."));
        foreach (var d in drives.Where(d => d.TotalFreeSpace < d.TotalSize / 10))
            issues.Add(L($"На диске {d.Name} меньше 10% свободного места.", $"Drive {d.Name} has less than 10% free space."));
        Health = issues.Count == 0
            ? L("Состояние компьютера: проблем с памятью, процессором и местом не видно.", "System status: no memory, CPU or storage issues detected.")
            : L("Состояние компьютера:\\n", "System status:\\n") + string.Join("\n", issues);

        UpdateDashboard(cpu, mem.MemoryLoad, down, up, drives);
        Notify(nameof(CpuText), nameof(RamText), nameof(Summary), nameof(Disks), nameof(Health));
    }
}
