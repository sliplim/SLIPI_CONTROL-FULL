using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
namespace SlipiControl;

public partial class MainWindow
{
    void Redesign()
    {
        if (Tabs.Items[0] is TabItem home) home.Content = BuildHome();
    }

    Border CardBox(UIElement child) => new() { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 10, 10), Child = child };

    UIElement BuildHome()
    {
        var vm = (MainViewModel)DataContext;
        var updates = new List<Action>();

        var stats = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
        void Stat(string title, Func<double> load, Func<string> detail, System.Collections.ObjectModel.ObservableCollection<double> history)
        {
            var ring = new Ring { Width = 66, Height = 66 };
            var value = Text("—", 24); var small = Text("", 11, 0.6);
            var words = new StackPanel { Margin = new Thickness(10, 0, 0, 0), Children = { Text(title, 13), value, small } };
            var box = new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { ring, words } } } };
            box.Children.Add(new Graph { Values = history, Height = 34, NoLabels = true });
            stats.Children.Add(CardBox(box));
            updates.Add(() => { var v = load(); ring.Value = v; ring.Text = ""; value.Text = $"{v:0}%"; small.Text = detail(); });
        }
        var vram = new System.Collections.ObjectModel.ObservableCollection<double>(new double[60]);
        double VramLoad() => Sensors.VramTotal > 0 ? 100.0 * Sensors.VramUsed / Sensors.VramTotal : 0;
        Stat("CPU", () => vm.CpuLoad, () => Sensors.CpuClock > 0 ? $"{Sensors.CpuClock / 1000:0.00} GHz" : "", vm.CpuHistory);
        Stat("GPU", () => vm.GpuLoad, () => Sensors.GpuClock > 0 ? $"{Sensors.GpuClock:0} MHz" : "", vm.GpuHistory);
        Stat("RAM", () => vm.RamLoad, () => { var m = SystemService.Memory(); return $"{(m.TotalPhys - m.AvailPhys) / 1073741824.0:0.0} / {m.TotalPhys / 1073741824.0:0} GB"; }, vm.RamHistory);
        Stat("VRAM", VramLoad, () => Sensors.VramTotal > 0 ? $"{Sensors.VramUsed / 1024:0.0} / {Sensors.VramTotal / 1024:0} GB" : L("нет датчика", "no sensor"), vram);
        updates.Add(() => { vram.RemoveAt(0); vram.Add(VramLoad()); });

        var logo = new ContentControl { Width = 120, Height = 120, Margin = new Thickness(0, 0, 18, 0) };
        var game = Text("", 22); var profile = Text("", 12); profile.Foreground = Hex("#A78BFA");
        var time = Text("", 26); var state = Text("", 12, 0.8);
        var info = new StackPanel { Children = { game, profile, time, state } };
        var session = CardBox(new StackPanel { Children = { Head(L("Текущая игровая сессия", "Current game session")),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { logo, info } } } });
        string shown = null; var started = DateTime.Now;
        updates.Add(() =>
        {
            var p = activeProfile;
            if (p?.Game != shown)
            {
                shown = p?.Game; started = DateTime.Now;
                logo.Content = p == null ? Glyph("\uE7FC", 48) : Logo(p.Exe, p.Title ?? p.Game, 110);
            }
            logo.Content ??= Glyph("\uE7FC", 48);
            game.Text = p == null ? L("Игра не запущена", "No game running") : p.Title ?? p.Game;
            profile.Text = p == null ? L("Добавьте игру в разделе «Игры»", "Add a game in Games") : L("Профиль активен", "Profile active");
            time.Text = p == null ? "00:00:00" : (DateTime.Now - started).ToString(@"hh\:mm\:ss");
            state.Text = $"{(recorder != null ? "● " : "○ ")}{L("Запись", "Recording")}     {(replay != null ? "● " : "○ ")}{L("Повтор", "Replay")}";
        });

        var quick = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        void Quick(string glyph, string name, Action run)
        {
            var button = new Button { Content = new StackPanel { Children = { Glyph(glyph, 20), new TextBlock { Text = name, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) } } } };
            button.Click += (sender, e) => run();
            quick.Children.Add(button);
        }
        Quick("\uE7C8", L("Запись", "Record"), () => Do("record"));
        Quick("\uE72C", L("Сохранить повтор", "Save replay"), () => Do("replay"));
        Quick("\uE7FC", L("Открыть игры", "Games"), () => Tabs.SelectedIndex = 1);
        Quick("\uE9D2", L("Мониторинг", "Monitoring"), () => Tabs.SelectedIndex = 4);
        Quick("\uE7B3", "HUD", () => Do("widget"));
        Quick("\uE713", L("Настройки", "Settings"), () => Tabs.SelectedIndex = 7);

        var graphs = new StackPanel { Children = { Head(L("Нагрузка за последнюю минуту", "Load, last minute")),
            Text("CPU", 11, 0.6), new Graph { Values = vm.CpuHistory, Height = 80 }, Text("GPU", 11, 0.6), new Graph { Values = vm.GpuHistory, Height = 80 } } };

        var status = new StackPanel { Children = { Head(L("Состояние системы", "System status")) } };
        void Line(string name, Func<(string Text, double Value)> read)
        {
            var value = Text("", 12);
            var bar = new ProgressBar { Height = 5, BorderThickness = new Thickness(0), Background = Hex("#262033"), Foreground = Hex("#8B5CF6"), Margin = new Thickness(0, 4, 0, 10) };
            status.Children.Add(Text(name, 11, 0.6)); status.Children.Add(value); status.Children.Add(bar);
            updates.Add(() => { var r = read(); value.Text = r.Text; bar.Value = r.Value; });
        }
        Line(L("Температура CPU", "CPU temperature"), () => Sensors.CpuTemperature > 0 ? ($"{Sensors.CpuTemperature:0} °C", Sensors.CpuTemperature) : (L("нет датчика", "no sensor"), 0));
        Line(L("Температура GPU", "GPU temperature"), () => Sensors.GpuTemperature > 0 ? ($"{Sensors.GpuTemperature:0} °C", Sensors.GpuTemperature) : (L("нет датчика", "no sensor"), 0));
        Line(L("Заполнение дисков", "Disk usage"), () => ($"{vm.DiskLoad:0}%", vm.DiskLoad));
        var net = Text("", 12);
        status.Children.Add(Text(L("Сеть", "Network"), 11, 0.6)); status.Children.Add(net);
        updates.Add(() => net.Text = vm.NetState);

        Grid Row(UIElement wide, UIElement narrow)
        {
            var grid = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) }, new ColumnDefinition() } };
            Grid.SetColumn(narrow, 1);
            grid.Children.Add(wide); grid.Children.Add(narrow);
            return grid;
        }
        var frames = new System.Collections.ObjectModel.ObservableCollection<double>(new double[60]);
        var frameTimes = new System.Collections.ObjectModel.ObservableCollection<double>(new double[60]);
        var fpsText = Text(L("FPS: нажмите «Включить»", "FPS: press Enable"), 18); var msText = Text("Frametime: —", 12, 0.7);
        var enable = Make(L("Включить FPS", "Enable FPS"), async () => { var problem = await Fps.Start(); if (problem != null) { fpsText.Text = Tr.T(problem); AddNotice(problem); } });
        var frameCard = CardBox(new StackPanel { Children = { Head("FPS / Frametime"), fpsText, new Graph { Values = frames, Height = 70, NoLabels = true },
            msText, new Graph { Values = frameTimes, Height = 50, NoLabels = true }, enable } });
        updates.Add(() =>
        {
            var fps = activeProfile == null ? 0 : Fps.For(activeProfile.Game);
            frames.RemoveAt(0); frames.Add(Math.Min(100, fps / 3));            // шкала до 300 FPS
            frameTimes.RemoveAt(0); frameTimes.Add(fps > 0 ? Math.Min(100, 1000 / fps * 2) : 0);   // шкала до 50 мс
            if (fps <= 0) return;
            fpsText.Text = $"{fps:0} FPS"; msText.Text = $"Frametime: {1000 / fps:0.0} ms";
        });
        var page = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel { Children = { stats, Row(session, CardBox(quick)), frameCard, Row(CardBox(graphs), CardBox(status)) } } };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (sender, e) => { if (page.IsVisible && WindowState != WindowState.Minimized) foreach (var update in updates) update(); };
        timer.Start();
        return page;
    }
}
