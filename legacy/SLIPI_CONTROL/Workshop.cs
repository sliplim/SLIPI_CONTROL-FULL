using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
namespace SlipiControl;

public class Item(string title, string sub, string key)
{
    public string Title => title;
    public string Sub => sub;
    public string Key => key;
    public bool Selected { get; set; }
}

public partial class MainViewModel
{
    public List<Item> Items { get; private set; } = new();
    public string WorkText { get; private set; } = "Выберите инструмент слева.";
    string mode = "";
    readonly Queue<long> pings = new();
    string pingText = "";

    void Work(string text) { WorkText = Tr.T(text); Notify(nameof(WorkText)); }
    void Show(string kind, List<Item> list, string text) { mode = kind; Items = list; Notify(nameof(Items)); Work(text); }

    public async Task PingOnce()
    {
        long time = -1;
        try { using var ping = new Ping(); var r = await ping.SendPingAsync("1.1.1.1", 1000); if (r.Status == IPStatus.Success) time = r.RoundtripTime; }
        catch (PingException) { }
        pings.Enqueue(time);
        if (pings.Count > 20) pings.Dequeue();
        var lost = 100 * pings.Count(x => x < 0) / pings.Count;
        var value = time < 0 ? "—" : time + (Tr.English ? " ms" : " мс");
        pingText = Tr.English ? $"   ping {value}, loss {lost}%" : $"   пинг {value}, потери {lost}%";
        Notify(nameof(PingText));
    }

    public string PingText => pingText.Trim();
    public void Show(string text) { Output = text; Notify(nameof(Output)); }

    static async Task<string> Ps(string script, bool admin = false)
    {
        var args = "-NoProfile -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(
            "[Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script));
        var info = admin
            ? new ProcessStartInfo("powershell.exe", args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }
            : new ProcessStartInfo("powershell.exe", args) { CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        using var process = Process.Start(info);
        var text = admin ? "" : await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return text;
    }

    static List<string[]> Rows(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r').Split('|')).ToList();
    static string Quote(string s) => "'" + s.Replace("'", "''") + "'";

    public async Task Tool(string action)
    {
        try
        {
            Work("Выполняется…");
            if (action == "apps") await ListApps();
            else if (action == "tasks") await ListTasks();
            else if (action == "left") await ListLeftovers();
            else if (action == "apply") await ApplyItems();
            else if (action == "backup") await BackupFolder();
            else if (action == "security") await Security();
        }
        catch (Exception e)
        {
            File.AppendAllText(Data("log.txt"), $"{DateTime.Now:s} {action}: {e}\n");
            Work($"Не получилось: {e.Message}");
        }
    }

    async Task ListApps()
    {
        string[] optional = ["BingNews", "BingWeather", "GetHelp", "Getstarted", "Solitaire", "FeedbackHub", "ZuneMusic", "ZuneVideo",
            "WindowsMaps", "OfficeHub", "People", "Todos", "PowerAutomate", "Clipchamp", "Teams", "YourPhone", "SkypeApp", "MixedReality"];
        var list = Rows(await Ps("Get-AppxPackage | ForEach-Object { $_.Name + '|' + $_.PackageFullName }"))
            .Where(r => r.Length == 2 && optional.Any(o => r[0].Contains(o, StringComparison.OrdinalIgnoreCase)))
            .Select(r => new Item(r[0], "Встроенное приложение", r[1])).ToList();
        Show("apps", list, $"Найдено: {list.Count}. Отметьте ненужные и нажмите «Применить». Вернуть можно через Microsoft Store.");
    }

    async Task ListTasks()
    {
        var list = Rows(await Ps("Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\\Microsoft\\*' -and ($_.Triggers | Where-Object { $_.CimClass.CimClassName -match 'Logon|Boot' }) } | ForEach-Object { $_.TaskPath + '|' + $_.TaskName + '|' + $_.State }"))
            .Where(r => r.Length == 3).Select(r => new Item(r[1], r[2] == "Disabled" ? "Отключена" : "Включена", r[0] + "|" + r[1] + "|" + r[2])).ToList();
        Show("tasks", list, $"Задач при запуске Windows: {list.Count}. «Применить» переключает отмеченные: включённые отключит, отключённые включит.");
    }

    async Task ListLeftovers()
    {
        var known = string.Join(" ", ReadApps().SelectMany(a => new[] { a.Name, a.Publisher })
            .Concat(Process.GetProcesses().Select(p => p.ProcessName))).Replace(" ", "").ToLowerInvariant();
        string[] keep = ["microsoft", "windows", "temp", "packages", "programs", "slipi", "nvidia", "amd", "intel", "crashdumps", "d3dscache"];
        var list = await Task.Run(() => new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData }
            .SelectMany(f => new DirectoryInfo(Environment.GetFolderPath(f)).GetDirectories())
            .Where(d => d.LastWriteTime < DateTime.Now.AddDays(-90) && !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Where(d => d.Name.Length > 2 && !keep.Any(k => d.Name.Contains(k, StringComparison.OrdinalIgnoreCase))
                && !known.Contains(d.Name.Replace(" ", "").ToLowerInvariant()))
            .Select(d => new Item(d.Name, d.FullName, d.FullName)).ToList());
        Show("left", list, $"Возможные остатки: {list.Count}. Это догадка по названиям: проверьте каждую папку. Отмеченные уйдут в корзину.");
    }

    async Task ApplyItems()
    {
        var chosen = Items.Where(i => i.Selected).ToList();
        if (chosen.Count == 0 || !Ask($"Выбрано: {chosen.Count}. Применить?\n\n{string.Join("\n", chosen.Take(10).Select(i => i.Title))}")) { Work("Ничего не изменено."); return; }
        if (mode == "apps")
        {
            foreach (var i in chosen) await Ps("Remove-AppxPackage -Package " + Quote(i.Key));
            await ListApps();
        }
        else if (mode == "tasks")
        {
            var script = string.Join("; ", chosen.Select(i => i.Key.Split('|'))
                .Select(k => $"{(k[2] == "Disabled" ? "Enable" : "Disable")}-ScheduledTask -TaskPath {Quote(k[0])} -TaskName {Quote(k[1])}"));
            await Ps(script, true);
            await ListTasks();
        }
        else if (mode == "left")
        {
            foreach (var i in chosen)
                FileSystem.DeleteDirectory(i.Key, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
            await ListLeftovers();
        }
        Log($"мастерская: применено пунктов {chosen.Count}");
    }

    async Task BackupFolder()
    {
        var from = new OpenFolderDialog { Title = "Какую папку копировать" };
        var to = new OpenFolderDialog { Title = "Куда копировать (лучше другой диск)" };
        if (from.ShowDialog() != true || to.ShowDialog() != true) { Work("Отменено."); return; }
        var source = from.FolderName;
        var target = Path.Combine(to.FolderName, "SLIPI_Backup", new DirectoryInfo(source).Name.Replace(":\\", ""));
        if (Path.GetFullPath(target).StartsWith(Path.GetFullPath(source).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
        { Work("Нельзя копировать папку внутрь самой себя."); return; }
        Work("Копирую…");
        var (copied, failed) = await Task.Run(() =>
        {
            int ok = 0, bad = 0;
            var options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var file in new DirectoryInfo(source).EnumerateFiles("*", options))
            {
                try
                {
                    var copy = new FileInfo(Path.Combine(target, Path.GetRelativePath(source, file.FullName)));
                    if (copy.Exists && copy.LastWriteTimeUtc >= file.LastWriteTimeUtc) continue;
                    copy.Directory.Create();
                    file.CopyTo(copy.FullName, true);
                    ok++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { bad++; }
            }
            return (ok, bad);
        });
        Log($"резервная копия {source}: файлов {copied}");
        Work($"Скопировано новых и изменённых файлов: {copied}, не удалось: {failed}.\nКопия: {target}");
    }

    async Task Security()
    {
        var text = await Ps("try { $s = Get-MpComputerStatus -ErrorAction Stop; 'Защитник, защита в реальном времени: ' + $(if ($s.RealTimeProtectionEnabled) {'включена'} else {'выключена (возможно, работает другой антивирус)'}); 'Базы обновлены: ' + $s.AntivirusSignatureLastUpdated } catch { 'Защитник: нет данных' }; " +
            "Get-NetFirewallProfile | ForEach-Object { 'Брандмауэр ' + $_.Name + ': ' + $(if ($_.Enabled -eq 'True') {'включён'} else {'выключен'}) }; " +
            "$h = Get-HotFix | Sort-Object InstalledOn -Descending | Select-Object -First 1; 'Последнее обновление Windows: ' + $h.HotFixID + ' от ' + $h.InstalledOn");
        Work(text.Trim() + "\n\nНичего не изменено.");
    }
}
