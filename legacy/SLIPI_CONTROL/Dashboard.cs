using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
namespace SlipiControl;

public class Ring : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Ring),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(Ring),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = Math.Min(center.X, center.Y) - 4;
        if (r <= 0) return;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(38, 41, 48)), 5), center, r, r);
        var angle = Math.Clamp(Value, 0, 99.9) * 3.6 * Math.PI / 180;
        var arc = new StreamGeometry();
        using (var c = arc.Open())
        {
            c.BeginFigure(new Point(center.X, center.Y - r), false, false);
            c.ArcTo(new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle)), new Size(r, r), 0,
                angle > Math.PI, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(167, 139, 250)), 5), arc);
        var text = new FormattedText(Text ?? "", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 18, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }
}

// Переключатель «отключить»: значения реестра сохраняются и возвращаются при выключении.
public class Tweak(string title, string about, string service, (string Key, string Name, object Off)[] values) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;
    public string Title => title;
    public string About => about;
    public string Help => Texts.TryGetValue(title, out var text) ? text : $"{title}. Выключите переключатель, чтобы вернуть как было.";
    static readonly Dictionary<string, string> Texts = new()
    {
        ["Фоновая запись игр (Game DVR)"] = "Запрещает Xbox Game Bar записывать игру в фоне. Может добавить немного FPS.",
        ["Фоновые приложения Store"] = "Не даёт приложениям из Store работать в фоне. Уведомления от них могут пропасть.",
        ["Прозрачность интерфейса"] = "Делает панель задач и меню непрозрачными.",
        ["Анимация окон"] = "Окна сворачиваются и открываются без анимации.",
        ["Советы и подсказки Windows"] = "Убирает всплывающие советы системы.",
        ["Реклама и навязанные приложения"] = "Убирает предложения в «Пуске» и тихую установку приложений.",
        ["Рекламный идентификатор"] = "Приложения не смогут подбирать рекламу по вашему ID.",
        ["Поиск Bing в «Пуске»"] = "Поиск в «Пуске» ищет только на компьютере, без интернета.",
        ["Без ускорения мыши"] = "Курсор двигается ровно на столько, на сколько движется мышь.",
        ["Меню без задержки"] = "Подменю открываются сразу.",
        ["Быстрая автозагрузка"] = "Программы из автозагрузки стартуют без искусственной паузы.",
        ["Без запроса залипания клавиш"] = "Пять нажатий Shift больше не открывают окно.",
        ["Индексация поиска (WSearch)"] = "Останавливает индексацию файлов. Меньше нагрузки на диск, но поиск медленнее.",
        ["Загрузка карт (MapsBroker)"] = "Отключает фоновое обновление офлайн-карт.",
        ["Телеметрия (служба DiagTrack)"] = "Останавливает службу отправки диагностических данных в Microsoft.",
        ["SysMain (Superfetch)"] = "Служба заранее грузит программы в память. Отключайте только при высокой нагрузке на диск."
    };
    public bool Admin => service != null;

    public bool Off
    {
        get => service != null
            ? Registry.GetValue($@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{service}", "Start", 2) is 4
            : values.All(v => Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + v.Key, v.Name, null), v.Off));
        set => _ = Change(value);
    }

    async Task Change(bool value)
    {
        try
        {
            await Apply(value);
            System.IO.File.AppendAllText(System.IO.Path.Combine(App.DataDir, "diary.txt"),
                $"{DateTime.Now:g}: {title}: {(value ? "применено" : "возвращено")}\n");
        }
        catch (Exception e) { MessageBox.Show(Tr.T("Не удалось изменить: ") + e.Message, "SLIPI CONTROL"); }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Off)));
    }

    async Task Apply(bool off)
    {
        if (service != null)
        {
            // запоминаем прежний тип запуска и возвращаем именно его
            using var saved = Registry.CurrentUser.CreateSubKey(@"Software\SLIPI CONTROL\Services");
            using var info = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");
            if (off && info?.GetValue("Start") is int start && start != 4)
                saved.SetValue(service, start == 3 ? "demand" : info.GetValue("DelayedAutostart") is 1 ? "delayed-auto" : "auto");
            var previous = saved.GetValue(service) as string ?? (service == "MapsBroker" ? "delayed-auto" : "auto");
            if (previous is not ("auto" or "demand" or "delayed-auto")) previous = "demand";
            var command = off ? $"sc config {service} start= disabled & sc stop {service}"
                : $"sc config {service} start= {previous}" + (previous == "demand" ? "" : $" & sc start {service}");
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + command)
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            await process.WaitForExitAsync();
            return;
        }
        using var backup = Registry.CurrentUser.CreateSubKey(@"Software\SLIPI CONTROL\Backup");
        foreach (var (path, name, offValue) in values)
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            var id = path + "|" + name;
            if (off)
            {
                var old = key.GetValue(name);
                if (old == null) backup.DeleteValue(id, false);
                else if (!Equals(old, offValue)) backup.SetValue(id, old);
                key.SetValue(name, offValue);
            }
            else if (backup.GetValue(id) is object saved) key.SetValue(name, saved);
            else key.DeleteValue(name, false);
        }
        Native.SendMessageTimeout(0xFFFF, 0x1A, 0, "TraySettings", 2, 200, out _);
        Native.SendMessageTimeout(0xFFFF, 0x1A, 0, "ImmersiveColorSet", 2, 200, out _);
        Native.SHChangeNotify(0x08000000, 0, 0, 0);
    }

    const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    const string Cv = @"Software\Microsoft\Windows\CurrentVersion\";

    public static List<Tweak> Custom() =>
    [
        new("Компактный Проводник", "Меньше отступы между файлами", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "UseCompactMode", 1)]),
        new("Проводник открывает «Этот компьютер»", "Вместо главной страницы", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 1)]),
        new("Флажки у файлов", "Выбор файлов галочками", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "AutoCheckSelect", 1)]),
        new("Не объединять окна на панели", "Каждое окно отдельной кнопкой", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarGlomLevel", 2)]),
        new("«Снять задачу» на панели задач", "Windows 11: пункт в меню значка", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 1)]),
        new("Цвет акцента на панели задач", "Работает в тёмной теме", null, [(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "ColorPrevalence", 1)]),
        new("Цвет акцента на заголовках окон", "Заголовки в вашем цвете", null, [(@"Software\Microsoft\Windows\DWM", "ColorPrevalence", 1)]),
        new("Больше значков в «Пуске»", "Windows 11: меньше рекомендаций", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_Layout", 1)]),
        new("Скрыть корзину", "Значок на рабочем столе", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{645FF040-5081-101B-9F08-00AA002F954E}", 1)]),
        new("Папка пользователя на столе", "Значок на рабочем столе", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{59031a47-3f72-44a7-89c5-5595fe6b30ee}", 0)]),
        new("Панель управления на столе", "Значок на рабочем столе", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", 0)]),
        new("Сеть на рабочем столе", "Значок на рабочем столе", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", 0)]),

        new("Панель задач слева (Windows 11)", "", null, [(Cv + @"Explorer\Advanced", "TaskbarAl", 0)]),
        new("Секунды в часах", "", null, [(Cv + @"Explorer\Advanced", "ShowSecondsInSystemClock", 1)]),
        new("Убрать кнопку представления задач", "", null, [(Cv + @"Explorer\Advanced", "ShowTaskViewButton", 0)]),
        new("Убрать поиск с панели задач", "", null, [(Cv + "Search", "SearchboxTaskbarMode", 0)]),
        new("Показывать расширения файлов", "", null, [(Cv + @"Explorer\Advanced", "HideFileExt", 0)]),
        new("Показывать скрытые файлы", "", null, [(Cv + @"Explorer\Advanced", "Hidden", 1)]),
        new("«Этот компьютер» на рабочем столе", "", null,
            [(Cv + @"Explorer\HideDesktopIcons\NewStartPanel", "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0)])
    ];

    public static List<Tweak> All() =>
    [
        new("Фоновая запись игр (Game DVR)", "Может отнимать FPS в играх", null,
            [(Cv + "GameDVR", "AppCaptureEnabled", 0), (@"System\GameConfigStore", "GameDVR_Enabled", 0)]),
        new("Прозрачность интерфейса", "Немного разгружает видеокарту", null,
            [(Cv + @"Themes\Personalize", "EnableTransparency", 0)]),
        new("Анимация окон", "Применяется после повторного входа", null,
            [(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0")]),
        new("Советы и подсказки Windows", "Меньше всплывающих советов", null,
            [(Cdm, "SoftLandingEnabled", 0), (Cdm, "SubscribedContent-338389Enabled", 0)]),
        new("Реклама и навязанные приложения", "Предложения в «Пуске» и тихая установка приложений", null,
            [(Cdm, "SystemPaneSuggestionsEnabled", 0), (Cdm, "SilentInstalledAppsEnabled", 0), (Cdm, "SubscribedContent-338388Enabled", 0)]),
        new("Рекламный идентификатор", "Персональная реклама в приложениях", null,
            [(Cv + "AdvertisingInfo", "Enabled", 0)]),
        new("Поиск Bing в «Пуске»", "Действует в основном в Windows 10", null,
            [(Cv + "Search", "BingSearchEnabled", 0)]),
        new("Без ускорения мыши", "После повторного входа", null,
            [(@"Control Panel\Mouse", "MouseSpeed", "0"), (@"Control Panel\Mouse", "MouseThreshold1", "0"), (@"Control Panel\Mouse", "MouseThreshold2", "0")]),
        new("Меню без задержки", "После повторного входа", null, [(@"Control Panel\Desktop", "MenuShowDelay", "0")]),
        new("Быстрая автозагрузка", "Убирает паузу перед запуском программ после входа", null, [(Cv + @"Explorer\Serialize", "StartupDelayInMSec", 0)]),
        new("Без запроса залипания клавиш", "Не мешает в играх, после повторного входа", null, [(@"Control Panel\Accessibility\StickyKeys", "Flags", "506")]),
        new("Загрузка карт (MapsBroker)", "Нужны права администратора", "MapsBroker", []),
        new("Без панели Xbox по кнопке", "Кнопка геймпада не открывает Game Bar", null, [(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0)]),
        new("Без анимаций панели задач", "Значки появляются мгновенно", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0)]),
        new("Без теней у значков", "Чуть меньше визуальных эффектов", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ListviewShadow", 0)]),
        new("Без Aero Peek", "Нет предпросмотра рабочего стола", null, [(@"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0)]),
        new("Без советов в Параметрах", "Убирает рекомендации Microsoft", null, [(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", 0), (@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", 0)]),
        new("Чистый экран блокировки", "Без подсказок поверх картинки", null, [(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled", 0)]),
        new("Не следить за запусками", "Windows не запоминает частые программы", null, [(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0)]),
        new("Без опросов Microsoft", "Не просить оставить отзыв", null, [(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0)]),
        new("Без персональных советов", "Не использовать диагностику для рекламы", null, [(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0)]),
        new("Быстрое закрытие зависших", "Зависшие программы закрываются при выключении. Несохранённое пропадёт", null, [(@"Control Panel\Desktop", "AutoEndTasks", "1"), (@"Control Panel\Desktop", "WaitToKillAppTimeout", "2000")]),
        new("Телеметрия (служба DiagTrack)", "Нужны права администратора", "DiagTrack", [])
    ];
}

public partial class MainViewModel
{
    public string UserName => Environment.UserName;
    public List<Tweak> Tweaks { get; } = Tweak.All();
    public List<Tweak> QuickTweaks => Tweaks.Take(3).ToList();
    public ObservableCollection<double> NetHistory { get; } = new(new double[60]);
    public double CpuLoad { get; private set; }
    public double RamLoad { get; private set; }
    public double GpuLoad { get; private set; }
    public double DiskLoad { get; private set; }
    public string CpuRing { get; private set; }
    public string GpuRing { get; private set; }
    public string RamState { get; private set; }
    public string DiskState { get; private set; }
    public string NetState { get; private set; }
    public string TempState { get; private set; }
    float? tempCpu, tempGpu;
    readonly double[] traffic = new double[60];

    void UpdateDashboard(double cpu, double ram, double down, double up, List<DriveInfo> drives)
    {
        CpuLoad = cpu;
        RamLoad = ram;
        DiskLoad = 100 - 100.0 * drives.Sum(d => d.TotalFreeSpace) / Math.Max(1, drives.Sum(d => d.TotalSize));
        Array.Copy(traffic, 1, traffic, 0, 59);
        traffic[59] = down;
        var peak = Math.Max(1, traffic.Max());
        for (var i = 0; i < 60; i++) NetHistory[i] = traffic[i] / peak * 100;
        CpuRing = tempCpu is float c ? $"{c:0}°" : $"{cpu:0}%";
        GpuRing = tempGpu is float g ? $"{g:0}°" : $"{GpuLoad:0}%";
        RamState = L($"Занято {ram:0}%", $"{ram:0}% used");
        DiskState = L($"Занято {DiskLoad:0}%", $"{DiskLoad:0}% used");
        NetState = L($"↓ {down:0} КБ/с   ↑ {up:0} КБ/с", $"↓ {down:0} KB/s   ↑ {up:0} KB/s");
        TempState = tempCpu == null && tempGpu == null ? L("● Температуры: нет данных", "● Temperatures: unavailable")
            : tempCpu > 85 || tempGpu > 85 ? L("● Температуры: высокие", "● Temperatures: high") : L("● Температуры: норма", "● Temperatures: normal");
        Notify(nameof(CpuLoad), nameof(RamLoad), nameof(GpuLoad), nameof(DiskLoad), nameof(CpuRing), nameof(GpuRing),
            nameof(RamState), nameof(DiskState), nameof(NetState), nameof(TempState), nameof(WidgetText));
    }
}
