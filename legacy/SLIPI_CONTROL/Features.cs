using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
namespace SlipiControl;

public partial class MainViewModel
{
    public string Output { get; private set; } = "Выберите действие. Наведите на кнопку, чтобы узнать, что она делает.";
    string game = ReadData("game.txt");
    public string Game { get => game; set { game = value.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase); File.WriteAllText(Data("game.txt"), game); } }
    bool gaming;
    static string Data(string name) => Path.Combine(App.DataDir, name);
    static string ReadData(string name) => File.Exists(Data(name)) ? File.ReadAllText(Data(name)) : "";
    public string WidgetText => $"CPU {CpuRing}   GPU {GpuRing}   {(Tr.English ? "RAM" : "ОЗУ")} {RamLoad:0}%";
    public string Alert() => tempCpu > 90 || tempGpu > 85 ? "Высокая температура компонентов"
        : RamLoad > 90 ? "Оперативная память почти заполнена" : DiskLoad > 90 ? "Заканчивается место на дисках" : null;

    public async Task Do(string action)
    {
        Output = "Собираю данные, это может занять время…";
        Notify(nameof(Output));
        try
        {
            Output = action switch
            {
                "pc" => await Task.Run(AboutPc),
                "log" => await Task.Run(Problems),
                "map" => await Task.Run(DiskMap),
                "dup" => await Task.Run(Duplicates),
                "net" => await Task.Run(CheckNetwork),
                "snap" => Snapshot(),
                "report" => Report(await Task.Run(AboutPc)),
                "box" => BlackBox(),
                "session" => File.Exists(Data("session.txt")) ? ReadData("session.txt")
                    : "Отчёта ещё нет. Впишите имя процесса игры в поле справа, поиграйте и закройте игру (SLIPI CONTROL должна работать).",
                "changes" => await Task.Run(() => Changes(DateTime.Today.AddDays(-7))),
                "after" => DateTime.TryParse(Since, out var day) ? await Task.Run(() => Changes(day.AddDays(-1))) : "Впишите дату в формате ДД.ММ.ГГГГ.",
                "games" => Games(),
                "speed" => await Speed(),
                "forecast" => Forecast(),
                "diary" => Diary(),
                _ => Profile(action)
            };
        }
        catch (Exception e)
        {
            File.AppendAllText(Data("log.txt"), $"{DateTime.Now:s} {action}: {e}\n");
            Output = $"Не получилось ({e.GetType().Name}): {e.Message}\nПодробности: {Data("log.txt")}";
        }
        Notify(nameof(Output));
    }

    public void CheckGame()
    {
        if (game.Length == 0) return;
        var running = Process.GetProcessesByName(game).Length > 0;
        if (running == gaming) return;
        gaming = running;
        Session(running);
    }

    string Profile(string name)
    {
        var plan = name == "game" ? "SCHEME_MIN" : name == "quiet" ? "SCHEME_MAX" : "SCHEME_BALANCED";
        Process.Start(new ProcessStartInfo("powercfg", "/setactive " + plan) { CreateNoWindow = true });
        var noRecording = name == "game";
        if (Tweaks[0].Off != noRecording) Tweaks[0].Off = noRecording;
        return name == "game" ? "Профиль «Игры»: высокая производительность, запись игр выключена."
            : name == "quiet" ? "Профиль «Тихий»: экономия энергии." : "Профиль «Работа»: сбалансированный план.";
    }

    static List<ManagementBaseObject> Wmi(string query)
    {
        using var searcher = new ManagementObjectSearcher(query);
        return searcher.Get().Cast<ManagementBaseObject>().ToList();
    }

    static string V(object value) => value?.ToString() ?? "—";

    static string AboutPc()
    {
        var lines = new List<string>();
        var tips = new List<string>();
        foreach (var b in Wmi("SELECT * FROM Win32_BIOS")) lines.Add($"Версия BIOS: {V(b["SMBIOSBIOSVersion"])}");
        foreach (var m in Wmi("SELECT * FROM Win32_PhysicalMemory"))
        {
            int rated = Convert.ToInt32(m["Speed"]), now = Convert.ToInt32(m["ConfiguredClockSpeed"]);
            long size = Convert.ToInt64(m["Capacity"]);
            lines.Add($"Память, слот {V(m["DeviceLocator"])}: {size / 1073741824} ГБ, {now} МГц (модуль: {rated} МГц)");
            if (now > 0 && now < rated) tips.Add("Память работает ниже своей частоты: проверьте XMP/DOCP в BIOS.");
        }
        foreach (var g in Wmi("SELECT * FROM Win32_VideoController"))
        {
            int hz = Convert.ToInt32(g["CurrentRefreshRate"]), max = Convert.ToInt32(g["MaxRefreshRate"]);
            var date = V(g["DriverDate"]);
            if (date.Length >= 8) date = $"{date[6..8]}.{date[4..6]}.{date[..4]}";
            lines.Add($"{V(g["Name"])}: драйвер {V(g["DriverVersion"])} от {date}, {V(g["CurrentHorizontalResolution"])} px, {hz} Гц");
            if (hz > 0 && max > hz + 5) tips.Add($"Экран работает на {hz} Гц, адаптер поддерживает до {max} Гц: проверьте параметры дисплея.");
        }
        foreach (var d in Wmi("SELECT * FROM Win32_DiskDrive")) lines.Add($"Диск {V(d["Model"])}: состояние {V(d["Status"])}");
        foreach (var d in Wmi("SELECT * FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")) tips.Add($"Устройство с ошибкой: {V(d["Name"])}");
        return string.Join("\n", lines) + "\n\nЧто проверить:\n" + (tips.Count > 0 ? string.Join("\n", tips.Distinct()) : "замечаний нет")
            + "\n\nТемпературы и износ SSD смотрите на вкладке «Мониторинг».";
    }

    static string Problems()
    {
        var lines = new List<string>();
        void Read(string title, string log, string filter)
        {
            lines.Add(title);
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, filter) { ReverseDirection = true });
                for (var i = 0; i < 6; i++)
                {
                    using var e = reader.ReadEvent();
                    if (e == null) break;
                    var boot = Regex.Match(e.ToXml(), "Name='BootTime'>(\\d+)<");
                    var detail = boot.Success ? $"{int.Parse(boot.Groups[1].Value) / 1000} с" : e.Properties.Count > 0 ? e.Properties[0].Value : "";
                    lines.Add($"   {e.TimeCreated:g}   {detail}");
                }
            }
            catch (Exception ex) { lines.Add("   нет доступа: " + ex.Message); }
        }
        Read("Синие экраны:", "System", "*[System[Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting']]]");
        Read("Вылеты программ:", "Application", "*[System[Provider[@Name='Application Error'] and EventID=1000]]");
        Read("Время загрузки Windows (нужны права администратора):", "Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[EventID=100]]");
        return string.Join("\n", lines);
    }

    static System.IO.EnumerationOptions Deep(bool recurse) => new()
        { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    static string DiskMap()
    {
        var lines = new List<string>();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            lines.Add($"Диск {drive.Name}, самые большие папки:");
            lines.AddRange(drive.RootDirectory.EnumerateDirectories("*", Deep(false))
                .Select(d => (d.Name, Size: FolderSize(d)))
                .OrderByDescending(x => x.Size).Take(10)
                .Select(x => $"   {x.Size / 1073741824.0:0.0} ГБ   {x.Name}"));
        }
        return string.Join("\n", lines);
    }

    static long FolderSize(DirectoryInfo folder)
    {
        try { return folder.EnumerateFiles("*", Deep(true)).Sum(f => f.Length); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    static string Duplicates()
    {
        static string Hash(FileInfo file)
        {
            try { using var stream = file.OpenRead(); return Convert.ToHexString(SHA256.HashData(stream)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return file.FullName; }
        }
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var groups = new DirectoryInfo(folder).EnumerateFiles("*", Deep(true)).Where(f => f.Length > 1048576)
            .GroupBy(f => f.Length).Where(g => g.Count() > 1).SelectMany(g => g)
            .GroupBy(Hash).Where(g => g.Count() > 1)
            .Select(g => string.Join("\n", g.Select(f => "   " + f.FullName))).ToList();
        return groups.Count == 0 ? "Одинаковых файлов больше 1 МБ в Загрузках нет."
            : "Одинаковые файлы (ничего не удаляется):\n\n" + string.Join("\n\n", groups);
    }

    static string CheckNetwork()
    {
        var lines = new List<string>();
        foreach (var host in new[] { "1.1.1.1", "8.8.8.8" })
        {
            using var ping = new Ping();
            var times = new List<long>();
            for (var i = 0; i < 10; i++)
            {
                try { var reply = ping.Send(host, 1000); if (reply.Status == IPStatus.Success) times.Add(reply.RoundtripTime); }
                catch (PingException) { }
            }
            var average = times.Count > 0 ? $"{times.Average():0} мс" : "нет ответа";
            lines.Add($"{host}: {average}, потери {(10 - times.Count) * 10}%");
        }
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
            lines.Add($"{n.Name}: {n.NetworkInterfaceType}, {n.Speed / 1000000} Мбит/с");
        return string.Join("\n", lines);
    }

    string Snapshot()
    {
        var m = SystemService.Memory();
        File.AppendAllText(Data("snapshots.txt"),
            $"{DateTime.Now:g}: процессов {Process.GetProcesses().Length}, занято ОЗУ {(m.TotalPhys - m.AvailPhys) / 1073741824.0:0.0} ГБ\n");
        return "Замеры (сравните до и после настройки):\n" + ReadData("snapshots.txt") + "\nИстория изменений:\n" + ReadData("diary.txt");
    }

    string Report(string about)
    {
        var file = Data("report.html");
        var body = System.Net.WebUtility.HtmlEncode($"{Hardware}\n\n{Health}\n\n{about}");
        File.WriteAllText(file, $"<meta charset=\"utf-8\"><title>SLIPI CONTROL</title><h1>SLIPI CONTROL</h1><pre>{body}</pre>");
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        return "Отчёт сохранён: " + file;
    }
}
