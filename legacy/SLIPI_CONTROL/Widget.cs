using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace SlipiControl;

// Живой FPS: PresentMon пишет кадры в поток, считаем их для активного окна.
static class Fps
{
    static Process process;
    static readonly ConcurrentQueue<(int Pid, double Ms, long At)> Frames = new();
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int pid);

    public static async Task<string> Start()
    {
        if (process is { HasExited: false }) return null;
        if (!Environment.IsPrivilegedProcess) return "FPS: нужны права администратора";
        var tool = Path.Combine(App.DataDir, "PresentMon.exe");
        if (!File.Exists(tool))
        {
            if (MessageBox.Show(Tr.T("Для FPS скачать PresentMon (Intel) с официального GitHub?"), "SLIPI CONTROL",
                MessageBoxButton.YesNo) != MessageBoxResult.Yes) return "FPS: PresentMon не установлен";
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SLIPI-CONTROL");
            using var json = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/GameTechDev/PresentMon/releases/latest"));
            var url = json.RootElement.GetProperty("assets").EnumerateArray()
                .Where(a => a.GetProperty("name").GetString() is var n && n.StartsWith("PresentMon-") && n.EndsWith("-x64.exe"))
                .Select(a => a.GetProperty("browser_download_url").GetString()).First();
            await File.WriteAllBytesAsync(tool, await http.GetByteArrayAsync(url));
        }
        process = Process.Start(new ProcessStartInfo(tool, "--output_stdout --stop_existing_session --session_name SLIPI_CONTROL")
            { CreateNoWindow = true, RedirectStandardOutput = true });
        int pidColumn = -1, timeColumn = -1;
        process.OutputDataReceived += (sender, e) =>
        {
            if (e.Data == null) return;
            var cells = e.Data.Split(',');
            if (timeColumn < 0)
            {
                pidColumn = Array.IndexOf(cells, "ProcessID");
                timeColumn = Array.FindIndex(cells, h => h is "MsBetweenPresents" or "msBetweenPresents" or "FrameTime");
            }
            else if (pidColumn >= 0 && cells.Length > timeColumn && int.TryParse(cells[pidColumn], out var pid)
                && double.TryParse(cells[timeColumn], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) && ms > 0)
            {
                Frames.Enqueue((pid, ms, Environment.TickCount64));
                while (Frames.TryPeek(out var old) && Environment.TickCount64 - old.At > 2000) Frames.TryDequeue(out _);
            }
        };
        process.BeginOutputReadLine();
        return null;
    }

    public static double For(string name)
    {
        var ids = Process.GetProcessesByName(name).Select(p => p.Id).ToHashSet();
        var recent = Frames.Where(f => ids.Contains(f.Pid) && Environment.TickCount64 - f.At < 2000).Select(f => f.Ms).ToList();
        return recent.Count == 0 ? 0 : 1000 / recent.Average();
    }

    public static string Current()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        var recent = Frames.Where(f => f.Pid == pid && Environment.TickCount64 - f.At < 2000).Select(f => f.Ms).ToList();
        return recent.Count == 0 ? "—" : $"{1000 / recent.Average():0}";
    }

    public static void Stop()
    {
        try { if (process is { HasExited: false }) process.Kill(); }
        catch (System.ComponentModel.Win32Exception) { }
        process = null;
        Frames.Clear();
    }
}

public partial class MainWindow
{
    Window widget;
    [DllImport("user32.dll")] static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(nint window, int index, int value);

    static string PositionFile => Path.Combine(App.DataDir, "widgetpos.txt");
    static int Position => File.Exists(PositionFile) && int.TryParse(File.ReadAllText(PositionFile), out var p) ? p : 0;

    static void MoveWidget(Window window)
    {
        var p = Position;
        var free = SystemParameters.PrimaryScreenWidth - window.ActualWidth;
        window.Left = (p % 3) switch { 0 => 10, 1 => free / 2, _ => free - 10 };
        window.Top = p < 3 ? 10 : SystemParameters.PrimaryScreenHeight - window.ActualHeight - 10;
    }

    void Place(object s, RoutedEventArgs e)
    {
        File.WriteAllText(PositionFile, (string)((FrameworkElement)s).Tag);
        if (widget != null) MoveWidget(widget);
    }

    async void ToggleWidget()
    {
        if (widget != null) { widget.Close(); return; }
        var vm = (MainViewModel)DataContext;
        var fps = new TextBlock { Text = "FPS —", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250)) };
        var rest = new TextBlock { FontSize = 12, Foreground = Brushes.White, Margin = new Thickness(12, 0, 0, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(fps); row.Children.Add(rest);
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            Topmost = true, ShowInTaskbar = false, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight,
            Content = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 5, 10, 5), Child = row,
                Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) }
        };
        // щелчки проходят сквозь виджет в игру
        window.SourceInitialized += (_, _) =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x80000 | 0x8000000);
        };
        window.SizeChanged += (_, _) => MoveWidget(window);
        string problem = "FPS: запуск…";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var ticks = 0;
        timer.Tick += async (_, _) =>
        {
            fps.Text = Tr.T(problem) ?? $"FPS {Fps.Current()}";
            rest.Text = WidgetLine(vm);
            fps.FontSize = rest.FontSize = Number("size", 12);
            ((Border)window.Content).Background = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(Number("alpha", 150), 30, 255), 0, 0, 0));
            window.Topmost = true;
            if (ticks++ % 2 == 0) await vm.PingOnce();
        };
        window.Closed += (_, _) => { timer.Stop(); Fps.Stop(); widget = null; };
        widget = window;
        window.Show();
        timer.Start();
        try
        {
            problem = await Fps.Start();
            if (widget != window) Fps.Stop();
            else if (!Environment.IsPrivilegedProcess && MessageBox.Show(Tr.T("Для счётчика FPS нужны права администратора. Перезапустить программу?"),
                "SLIPI CONTROL", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                vm.Admin.Execute(null);
        }
        catch (Exception e) { problem = "FPS: " + e.Message; }
    }

    void CloseSide(object s, RoutedEventArgs e) => Side.Visibility = Visibility.Collapsed;
    void TabChanged(object s, SelectionChangedEventArgs e)
    {
        if (e.Source == s && Side != null) Side.Visibility = Visibility.Collapsed;
    }

    async void Card(object s, RoutedEventArgs e)
    {
        var button = (Button)s;
        var tag = (string)button.Tag;
        var texts = ((StackPanel)((DockPanel)button.Parent).Children[1]).Children;
        PanelTitle.Text = ((TextBlock)texts[1]).Text;
        PanelHelp.Text = ((TextBlock)texts[2]).Text;
        Side.Visibility = Visibility.Visible;
        var vm = (MainViewModel)DataContext;
        if (tag.Contains(';')) { vm.Show("Откроется отдельное окно после подтверждения."); Run(s, e); }
        else if (tag == "widget") { ToggleWidget(); vm.Show(widget == null ? "Виджет выключен." : "Виджет включён. В игре используйте оконный режим без рамки."); }
        else if (tag == "update") { vm.Show("Проверяю обновление…"); await vm.CheckUpdate(true); vm.Show("Проверка завершена."); }
        else if (tag is "backup" or "security") { await vm.Tool(tag); vm.Show(vm.WorkText); }
        else await vm.Do(tag);
    }
}
