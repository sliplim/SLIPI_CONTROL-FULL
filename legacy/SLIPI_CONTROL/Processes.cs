using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace SlipiControl;

public record ProcRow(int Id, string Name, double Cpu, double Ram, string Publisher, bool Protected, string Exe)
{
    public ImageSource Icon => Icons.Get(Exe);
    public string CpuLabel => $"{Cpu:0.0}%";
    public string RamLabel => $"{Ram:0} МБ";
}

public partial class MainViewModel
{
    List<ProcRow> all = new();
    string search = "";
    public string Search { get => search; set { search = value; Notify(nameof(Processes)); } }
    public List<ProcRow> Processes => all.Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
    public ProcRow SelectedProcess { get; set; }
    public ICommand Reload { get; private set; }
    public ICommand Kill { get; private set; }
    public ICommand WhySlow { get; private set; }

    static TimeSpan CpuTime(Process p) { try { return p.TotalProcessorTime; } catch { return TimeSpan.Zero; } }

    static async Task<List<ProcRow>> ReadProcesses()
    {
        var before = Process.GetProcesses().ToDictionary(p => p.Id, CpuTime);
        var watch = Stopwatch.StartNew();
        await Task.Delay(1000);
        string[] system = ["System", "Idle", "csrss", "wininit", "winlogon", "services", "lsass", "smss", "dwm", "fontdrvhost"];
        var rows = new List<ProcRow>();
        foreach (var p in Process.GetProcesses())
        {
            var cpu = before.TryGetValue(p.Id, out var old)
                ? Math.Max(0, (CpuTime(p) - old).TotalMilliseconds / watch.Elapsed.TotalMilliseconds / Environment.ProcessorCount * 100) : 0;
            var publisher = "—";
            var exe = Icons.PathOf(p.Id);
            try { publisher = FileVersionInfo.GetVersionInfo(exe).CompanyName ?? "—"; } catch { }
            rows.Add(new ProcRow(p.Id, p.ProcessName, cpu, p.WorkingSet64 / 1048576.0, publisher,
                p.SessionId == 0 || p.Id == Environment.ProcessId || system.Contains(p.ProcessName), exe));
        }
        return rows.OrderByDescending(r => r.Cpu).ThenByDescending(r => r.Ram).ToList();
    }

    async Task RefreshProcesses()
    {
        all = await Task.Run(ReadProcesses);
        Notify(nameof(Processes));
    }

    void InitProcesses()
    {
        Reload = new Command(async () => await RefreshProcesses());
        Kill = new Command(async () =>
        {
            var p = SelectedProcess;
            if (p == null) { Say("Выберите процесс в списке."); return; }
            if (p.Protected) { Say("Это системный процесс или сама программа, завершение запрещено."); return; }
            if (!Ask($"Завершить «{p.Name}»? Несохранённые данные пропадут.")) return;
            using (var process = Process.GetProcessById(p.Id)) process.Kill();
            await RefreshProcesses();
        });
        WhySlow = new Command(async () =>
        {
            await RefreshProcesses();
            var cpu = all[0];
            var ram = all.MaxBy(p => p.Ram);
            MessageBox.Show($"Больше всего процессора: {cpu.Name}, {cpu.CpuLabel}.\nБольше всего памяти: {ram.Name}, {ram.RamLabel}.\n\n" +
                (cpu.Cpu > 30 ? $"{cpu.Name} заметно нагружает процессор: сохраните работу и закройте его, если он не нужен."
                              : "Сейчас ни один процесс не нагружает процессор выше 30%."), "SLIPI CONTROL");
        });
        _ = RefreshProcesses();
    }
}
