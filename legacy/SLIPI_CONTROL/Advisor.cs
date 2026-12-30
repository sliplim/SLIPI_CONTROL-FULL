using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
namespace SlipiControl;

public partial class MainViewModel
{
    public string Since { get; set; } = DateTime.Today.AddDays(-3).ToString("d");

    static string Games()
    {
        var rows = ReadData("games.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim().Split('|')).ToList();
        if (rows.Count == 0) return "Истории игр пока нет. Впишите имя процесса игры в поле справа и поиграйте.";
        return "Карточки игр\n\n" + string.Join("\n\n", rows.GroupBy(r => r[0]).Select(g =>
            $"🎮 {g.Key}\n   Всего: {g.Sum(r => int.Parse(r[2]))} мин, сессий: {g.Count()}\n"
            + $"   Пик CPU: {g.Max(r => int.Parse(r[3]))} °C, пик GPU: {g.Max(r => int.Parse(r[4]))} °C (0 — нет датчика)\n"
            + string.Join("\n", g.TakeLast(5).Select(r => $"   {r[1]}: {r[2]} мин"))));
    }

    static async Task<string> Speed()
    {
        using var http = new HttpClient();
        var watch = Stopwatch.StartNew();
        var data = await http.GetByteArrayAsync("https://speed.cloudflare.com/__down?bytes=25000000");
        return $"Скорость загрузки: около {data.Length * 8 / 1e6 / watch.Elapsed.TotalSeconds:0} Мбит/с (скачано 25 МБ с Cloudflare).";
    }

    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    DateTime quietShown;

    // Тихий час: напоминает один раз в день, если за компьютером никого нет 10 минут и не идёт игра.
    public bool QuietTime()
    {
        var info = new LASTINPUTINFO { Size = 8 };
        if (gaming || quietShown == DateTime.Today || !GetLastInputInfo(ref info)) return false;
        if ((uint)Environment.TickCount - info.Time < 600_000) return false;
        quietShown = DateTime.Today;
        return true;
    }
}
