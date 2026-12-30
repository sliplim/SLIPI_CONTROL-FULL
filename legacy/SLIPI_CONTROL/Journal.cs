using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace SlipiControl;

record Sample(DateTime Time, double Cpu, double Ram, double Gpu, float? TempCpu, float? TempGpu, string Top, double TopCpu);

public partial class MainViewModel
{
    readonly List<Sample> box = new();
    Dictionary<int, TimeSpan> times = new();
    DateTime lastRecord = DateTime.Now, sessionStart;
    int records;

    static void Log(string text) => File.AppendAllText(Data("diary.txt"), $"{DateTime.Now:g}: {text}\n");

    // Чёрный ящик: снимок каждые 5 секунд, хранится 4 часа в памяти.
    readonly HashSet<int> denied = [];

    public void Record()
    {
        var seconds = Math.Max(1, (DateTime.Now - lastRecord).TotalSeconds);
        lastRecord = DateTime.Now;
        var next = new Dictionary<int, TimeSpan>();
        var top = "—";
        double topCpu = 0;
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                if (p.Id == 0 || denied.Contains(p.Id)) continue;
                try
                {
                    var used = p.TotalProcessorTime;
                    next[p.Id] = used;
                    if (!times.TryGetValue(p.Id, out var old)) continue;
                    var load = (used - old).TotalSeconds / seconds / Environment.ProcessorCount * 100;
                    if (load > topCpu && p.ProcessName != game) (top, topCpu) = (p.ProcessName, load);
                }
                catch { denied.Add(p.Id); }   // защищённые процессы недоступны без прав администратора
            }
        times = next;
        box.Add(new Sample(DateTime.Now, CpuLoad, RamLoad, GpuLoad, tempCpu, tempGpu, top, topCpu));
        if (box.Count > 2880) box.RemoveAt(0);
        if (records++ % 12 == 0)
        {
            Trend();
            File.AppendAllText(Data("usage.txt"), DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\n");
        }
    }

    static string Summarize(List<Sample> s)
    {
        if (s.Count == 0) return "Записей пока нет, подождите немного.";
        var lines = new List<string>
        {
            $"Процессор: в среднем {s.Average(x => x.Cpu):0}%, пик {s.Max(x => x.Cpu):0}%",
            $"Память: пик {s.Max(x => x.Ram):0}%",
            $"Видеокарта: в среднем {s.Average(x => x.Gpu):0}%, пик {s.Max(x => x.Gpu):0}%",
            $"Пик температур: CPU {s.Max(x => x.TempCpu)?.ToString("0") ?? "нет данных"}, GPU {s.Max(x => x.TempGpu)?.ToString("0") ?? "нет данных"}",
            "Кто нагружал процессор:"
        };
        lines.AddRange(s.GroupBy(x => x.Top).Select(g => (g.Key, Peak: g.Max(x => x.TopCpu)))
            .OrderByDescending(x => x.Peak).Take(3).Select(x => $"   {x.Key}: до {x.Peak:0}%"));
        var worst = s.MaxBy(x => x.TopCpu);
        var causes = new List<string>();
        if (worst.TopCpu > 20) causes.Add($"В {worst.Time:T} процесс {worst.Top} занял {worst.TopCpu:0}% процессора.");
        if (s.Max(x => x.Ram) > 90) causes.Add("Не хватало оперативной памяти.");
        if (s.Max(x => x.TempCpu) > 85 || s.Max(x => x.TempGpu) > 85) causes.Add("Был перегрев.");
        lines.Add("\nВывод: " + (causes.Count > 0 ? string.Join(" ", causes) : "явной причины нет (диск и сеть не записываются)."));
        return string.Join("\n", lines);
    }

    string BlackBox()
    {
        var text = "Чёрный ящик, последняя минута:\n\n" + Summarize(box.Where(x => x.Time > DateTime.Now.AddMinutes(-1)).ToList());
        Log("разбор чёрного ящика. " + text[(text.LastIndexOf('\n') + 1)..]);
        return text;
    }

    public void Hotkey() { Output = BlackBox(); Notify(nameof(Output)); }

    void Session(bool started)
    {
        if (started) { sessionStart = DateTime.Now; return; }
        var minutes = (DateTime.Now - sessionStart).TotalMinutes;
        File.WriteAllText(Data("session.txt"), $"Игра {game}, {sessionStart:g}, {minutes:0} мин\n\n"
            + Summarize(box.Where(x => x.Time >= sessionStart).ToList()));
        Log($"игра {game}, {minutes:0} мин");
        var played = box.Where(x => x.Time >= sessionStart).ToList();
        File.AppendAllText(Data("games.txt"), $"{game}|{sessionStart:g}|{minutes:0}|{played.Max(x => x.TempCpu) ?? 0:0}|{played.Max(x => x.TempGpu) ?? 0:0}\n");
    }

    static Dictionary<string, double> ReadTrend() => ReadData("trend.txt")
        .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('|'))
        .ToDictionary(p => p[0] + "|" + p[1], p => double.Parse(p[2], CultureInfo.InvariantCulture));

    void Trend()
    {
        var trend = ReadTrend();
        var day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            trend[$"{day}|{d.Name}"] = d.TotalFreeSpace / 1073741824.0;
        var hot = box.Where(x => x.Gpu > 70 && x.TempGpu != null).ToList();
        if (hot.Count > 0) trend[$"{day}|gpu"] = Math.Max(trend.GetValueOrDefault($"{day}|gpu"), hot.Max(x => (double)x.TempGpu));
        File.WriteAllLines(Data("trend.txt"), trend.Select(p => $"{p.Key}|{p.Value.ToString(CultureInfo.InvariantCulture)}"));
    }

    static string Forecast()
    {
        var lines = new List<string> { "Прогноз по накопленной истории:" };
        foreach (var group in ReadTrend().GroupBy(p => p.Key.Split('|')[1]))
        {
            var list = group.Select(p => (Day: DateTime.Parse(p.Key.Split('|')[0], CultureInfo.InvariantCulture), p.Value))
                .OrderBy(x => x.Day).ToList();
            var first = list[0];
            var last = list[^1];
            var days = (last.Day - first.Day).Days;
            var name = group.Key == "gpu" ? "Видеокарта под нагрузкой" : "Диск " + group.Key;
            if (days < 3) lines.Add($"{name}: мало истории, нужно хотя бы 3 дня.");
            else if (group.Key == "gpu")
                lines.Add($"{name}: было {first.Value:0} °C, стало {last.Value:0} °C."
                    + (last.Value - first.Value > 8 ? " Проверьте пыль и вентиляторы." : ""));
            else
            {
                var rate = (first.Value - last.Value) / days;
                lines.Add(rate > 0.1 ? $"{name}: заполнится примерно через {last.Value / rate:0} дн." : $"{name}: место заметно не убывает.");
            }
        }
        return string.Join("\n", lines);
    }

    static List<string> State()
    {
        var list = ReadApps().Select(a => "Программа: " + a.Name).ToList();
        list.AddRange(StartupService.Load().Select(s => "Автозагрузка: " + s.Name));
        foreach (var d in Wmi("SELECT DeviceName, DriverVersion FROM Win32_PnPSignedDriver"))
            list.Add($"Драйвер: {V(d["DeviceName"])} {V(d["DriverVersion"])}");
        return list.Distinct().ToList();
    }

    public static void SaveState()
    {
        Directory.CreateDirectory(Data("state"));
        var file = Path.Combine(Data("state"), DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt");
        if (!File.Exists(file)) File.WriteAllLines(file, State());
    }

    static string Changes(DateTime from)
    {
        SaveState();
        var files = Directory.GetFiles(Data("state")).Order().ToList();
        var week = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var basis = files.LastOrDefault(f => string.CompareOrdinal(Path.GetFileNameWithoutExtension(f), week) <= 0) ?? files[0];
        var old = File.ReadAllLines(basis);
        var now = State();
        var result = now.Except(old).Select(x => "+ " + x).Concat(old.Except(now).Select(x => "− " + x)).ToList();
        return $"Что изменилось с {Path.GetFileNameWithoutExtension(basis)} (+ появилось, − пропало):\n\n"
            + (result.Count > 0 ? string.Join("\n", result) : "Изменений в программах, драйверах и автозагрузке нет.");
    }

    static string Diary() => "Дневник компьютера, новое сверху:\n\n"
        + string.Join("\n", ReadData("diary.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries).AsEnumerable().Reverse().Take(200));
}
