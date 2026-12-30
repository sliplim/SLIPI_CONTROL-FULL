using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace SlipiControl;

public class Desk
{
    public bool Bar { get; set; }
    public bool Floating { get; set; } = true;
    public bool Bottom { get; set; }
    public bool Dock { get; set; }
    public bool Clock { get; set; }
    public bool Monitor { get; set; }
    public bool OnTop { get; set; }
    public bool HideTaskbar { get; set; }
    public double Size { get; set; } = 36;
    public double Opacity { get; set; } = 0.85;
    public double Radius { get; set; } = 14;
    public string Accent { get; set; } = "#8B5CF6";
    public string Theme { get; set; } = "#130C24";
    public List<string> Pins { get; set; } = ["explorer.exe", "notepad.exe", "taskmgr.exe", "calc.exe"];
}

public partial class MainWindow
{
    static string DeskFile => Path.Combine(App.DataDir, "desktop.json");
    Desk desk = File.Exists(DeskFile) ? JsonSerializer.Deserialize<Desk>(File.ReadAllText(DeskFile)) : new Desk();
    readonly List<Window> deskWindows = [];
    DispatcherTimer deskTimer;

    [StructLayout(LayoutKind.Sequential)] struct AppBar { public int Size; public nint Window; public uint Message, Edge; public int L, T, R, B; public nint Param; }
    [DllImport("shell32.dll")] static extern nint SHAppBarMessage(uint message, ref AppBar data);
    bool taskbarHidden;

    // Автоскрытие штатной панели: обратимо, возвращается при выключении и выходе.
    void Taskbar(bool hide)
    {
        if (hide == taskbarHidden) return;
        var data = new AppBar { Size = Marshal.SizeOf<AppBar>(), Param = hide ? 1 : 2 };
        SHAppBarMessage(10, ref data);
        taskbarHidden = hide;
    }

    Window DeskWindow(UIElement child, Func<Size, Point> place, double radius, double width = double.NaN)
    {
        var background = new SolidColorBrush(Color.FromRgb(14, 11, 22)) { Opacity = desk.Opacity };
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
            ShowActivated = false, Topmost = desk.OnTop, ResizeMode = ResizeMode.NoResize, Foreground = Brushes.White,
            SizeToContent = double.IsNaN(width) ? SizeToContent.WidthAndHeight : SizeToContent.Height,
            Content = new Border { CornerRadius = new CornerRadius(radius), Background = background, Padding = new Thickness(12, 4, 12, 4),
                BorderBrush = Hex(desk.Accent), BorderThickness = new Thickness(radius > 0 ? 1 : 0), Child = child }
        };
        if (!double.IsNaN(width)) window.Width = width;
        void Move() { var p = place(new Size(window.ActualWidth, window.ActualHeight)); window.Left = p.X; window.Top = p.Y; }
        window.SizeChanged += (s, e) => Move();
        window.Show();
        deskWindows.Add(window);
        return window;
    }

    Button DeskButton(object content, string tip, Action run)
    {
        var button = new Button { Content = content, ToolTip = tip, Background = Brushes.Transparent, Margin = new Thickness(2, 0, 2, 0) };
        button.Click += (s, e) => { try { run(); } catch (Exception x) { AddNotice(x.Message); } };
        return button;
    }

    void ApplyDesk()
    {
        File.WriteAllText(DeskFile, JsonSerializer.Serialize(desk));
        foreach (var window in deskWindows) window.Close();
        deskWindows.Clear();
        deskTimer?.Stop();
        Taskbar(desk.HideTaskbar);
        Background = new LinearGradientBrush(((SolidColorBrush)new BrushConverter().ConvertFrom("#0A0812")).Color,
            (Color)ColorConverter.ConvertFromString(desk.Theme), 45);
        var updates = new List<Action>();
        var vm = (MainViewModel)DataContext;
        var screen = SystemParameters.WorkArea;
        var gap = desk.Floating ? 10.0 : 0;
        if (desk.Bar)
        {
            var row = new DockPanel { Height = desk.Size, LastChildFill = true };
            var start = DeskButton("◆ SLIPI", "SLIPI CONTROL", () => { Show(); WindowState = WindowState.Normal; Activate(); });
            var stats = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var time = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.SemiBold };
            System.Windows.Controls.DockPanel.SetDock(start, Dock.Left);
            System.Windows.Controls.DockPanel.SetDock(stats, Dock.Right);
            row.Children.Add(start); row.Children.Add(stats); row.Children.Add(time);
            updates.Add(() => { time.Text = DateTime.Now.ToString("HH:mm  •  ddd, d MMM"); stats.Text = $"CPU {vm.CpuLoad:0}%   GPU {vm.GpuLoad:0}%   RAM {vm.RamLoad:0}%"; });
            var width = desk.Floating ? screen.Width * 0.7 : screen.Width;
            DeskWindow(row, s => new Point(screen.Left + (screen.Width - s.Width) / 2, desk.Bottom ? screen.Bottom - s.Height - gap : screen.Top + gap),
                desk.Floating ? desk.Radius : 0, width);
        }
        if (desk.Dock)
        {
            var icons = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var pin in desk.Pins)
            {
                var path = File.Exists(pin) ? pin : Path.Combine(Environment.SystemDirectory, pin);
                if (!File.Exists(path)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), pin);
                var icon = new Image { Source = Icons.Get(path), Width = desk.Size, Height = desk.Size };
                icons.Children.Add(DeskButton(icon, Path.GetFileNameWithoutExtension(pin), () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })));
            }
            var lift = desk.Bar && desk.Bottom ? desk.Size + 24 : 0;
            DeskWindow(icons, s => new Point(screen.Left + (screen.Width - s.Width) / 2, screen.Bottom - s.Height - 10 - lift), desk.Radius);
        }
        void Widget(bool on, Func<string> text, double size, double top)
        {
            if (!on) return;
            var block = new TextBlock { FontSize = size, Margin = new Thickness(8), TextAlignment = TextAlignment.Center };
            updates.Add(() => block.Text = text());
            var window = DeskWindow(block, s => new Point(screen.Right - s.Width - 24, screen.Top + top), desk.Radius);
            window.MouseLeftButtonDown += (s, e) => window.DragMove();
        }
        Widget(desk.Clock, () => DateTime.Now.ToString("HH:mm\ndddd, d MMMM"), 24, 70);
        Widget(desk.Monitor, () => $"CPU {vm.CpuLoad:0}%\nGPU {vm.GpuLoad:0}%\nRAM {vm.RamLoad:0}%\n{vm.NetState}", 14, 190);
        if (updates.Count == 0) return;
        deskTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        deskTimer.Tick += (s, e) => updates.ForEach(u => u());
        updates.ForEach(u => u());
        deskTimer.Start();
    }

    UIElement BuildDesktop()
    {
        var page = new StackPanel();
        var vm = (MainViewModel)DataContext;
        void Rebuild() { ApplyDesk(); }
        CheckBox Switch(string text, bool value, Action<bool> set)
        {
            var box = new CheckBox { Style = (Style)FindResource("Switch"), Content = text, IsChecked = value };
            box.Click += (s, e) => { set(box.IsChecked == true); Rebuild(); };
            return box;
        }
        StackPanel Slide(string text, double min, double max, double value, Action<double> set)
        {
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            slider.PreviewMouseLeftButtonUp += (s, e) => { set(slider.Value); Rebuild(); };
            slider.KeyUp += (s, e) => { set(slider.Value); Rebuild(); };
            return new StackPanel { Margin = new Thickness(0, 6, 0, 0), Children = { Text(text, 12, 0.6), slider } };
        }
        WrapPanel Row(params (string Name, Action Run)[] items)
        {
            var row = new WrapPanel();
            foreach (var (name, run) in items) row.Children.Add(Make(name, run));
            return row;
        }
        void Fill()
        {
            page.Children.Clear();
            void Preset(bool bar, bool floating, bool bottom, bool dock, bool hide)
            { desk.Bar = bar; desk.Floating = floating; desk.Bottom = bottom; desk.Dock = dock; desk.HideTaskbar = hide; Rebuild(); Fill(); }
            page.Children.Add(Section(Head(L("Готовые стили", "Presets")), Row(
                ("Hyprland", () => Preset(true, true, false, false, true)), ("macOS", () => Preset(true, false, false, true, true)),
                (L("Плавающий Dock", "Floating dock"), () => Preset(false, true, true, true, true)), (L("Обычная Windows", "Plain Windows"), () => Preset(false, false, false, false, false)))));
            page.Children.Add(Section(Head(L("Панель", "Bar")),
                Switch(L("Панель SLIPI", "SLIPI bar"), desk.Bar, v => desk.Bar = v), Switch(L("Плавающая", "Floating"), desk.Floating, v => desk.Floating = v),
                Switch(L("Внизу экрана", "At the bottom"), desk.Bottom, v => desk.Bottom = v), Switch(L("Поверх окон", "Above windows"), desk.OnTop, v => desk.OnTop = v),
                Switch(L("Автоскрытие панели Windows", "Auto-hide Windows taskbar"), desk.HideTaskbar, v => desk.HideTaskbar = v),
                Slide(L("Размер", "Size"), 26, 60, desk.Size, v => desk.Size = v), Slide(L("Непрозрачность", "Opacity"), 0.2, 1, desk.Opacity, v => desk.Opacity = v),
                Slide(L("Скругление", "Roundness"), 0, 28, desk.Radius, v => desk.Radius = v)));
            var pins = new WrapPanel();
            foreach (var pin in desk.Pins)
                pins.Children.Add(Make("✕ " + Path.GetFileNameWithoutExtension(pin), () => { desk.Pins.Remove(pin); Rebuild(); Fill(); }));
            page.Children.Add(Section(Head("Dock"), Switch(L("Показывать Dock", "Show dock"), desk.Dock, v => desk.Dock = v), pins,
                Make(L("Добавить программу", "Add an app"), () =>
                {
                    var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "EXE, LNK|*.exe;*.lnk", DereferenceLinks = false };
                    if (dialog.ShowDialog() != true) return;
                    desk.Pins.Add(dialog.FileName); Rebuild(); Fill();
                })));
            page.Children.Add(Section(Head(L("Виджеты рабочего стола (можно перетаскивать)", "Desktop widgets (draggable)")),
                Switch(L("Часы", "Clock"), desk.Clock, v => desk.Clock = v), Switch(L("Система", "System"), desk.Monitor, v => desk.Monitor = v)));
            void Theme(string back, string accent) { desk.Theme = back; desk.Accent = accent; Rebuild(); }
            page.Children.Add(Section(Head(L("Тема и цвет панелей", "Theme and bar colour")), Row(
                ("SLIPI Dark", () => Theme("#130C24", "#8B5CF6")), ("SLIPI Purple", () => Theme("#2A1152", "#A855F7")),
                ("SLIPI Minimal", () => Theme("#0C0C0F", "#3F3F46")), (L("Розовый акцент", "Pink accent"), () => Theme("#1F0C1C", "#EC4899")))));
            var windows = new WrapPanel();
            foreach (var tweak in vm.Customs)
            {
                var box = new CheckBox { Style = (Style)FindResource("Switch"), Content = Tr.T(tweak.Title), Width = 360, Margin = new Thickness(0, 4, 20, 4), DataContext = tweak };
                box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, "Off");
                windows.Children.Add(box);
            }
            Button Command(string name, ICommand command) => Make(name, () => command.Execute(null));
            page.Children.Add(Section(Head(L("Windows: панель задач, Проводник, обои", "Windows: taskbar, Explorer, wallpaper")), windows,
                new WrapPanel { Children = { Command(L("Выбрать обои", "Choose wallpaper"), vm.Pick), Command(L("Применить обои", "Apply wallpaper"), vm.Apply),
                    Command(L("Вернуть прежние", "Restore previous"), vm.Undo), Command(L("Светлая / тёмная", "Light / dark"), vm.Theme) } }));
        }
        Fill();
        Loaded += (s, e) => Rebuild();
        Closed += (s, e) => { foreach (var window in deskWindows) window.Close(); Taskbar(false); };
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    readonly List<string> notices = [];
    TextBlock noticeCount;

    void AddNotice(string text)
    {
        notices.Insert(0, $"{DateTime.Now:HH:mm}  {Tr.T(text)}");
        if (notices.Count > 50) notices.RemoveAt(50);
        if (noticeCount != null) noticeCount.Text = $" {notices.Count}";
    }

    void InitHeader()
    {
        noticeCount = new TextBlock { FontSize = 11, Foreground = Brushes.White };
        var bell = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph("\uEA8F", 14), noticeCount } } };
        var list = new StackPanel();
        var popup = new Popup { PlacementTarget = bell, StaysOpen = false, AllowsTransparency = true,
            Child = new Border { Width = 340, MaxHeight = 360, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Background = Hex("#14101F"),
                BorderBrush = Hex("#2B2145"), BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = list } } };
        bell.Click += (s, e) =>
        {
            list.Children.Clear();
            foreach (var n in notices.DefaultIfEmpty(L("Уведомлений нет", "No notifications")))
                list.Children.Add(new TextBlock { Text = n, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            if (notices.Count > 0) list.Children.Add(Make(L("Очистить", "Clear"), () => { notices.Clear(); noticeCount.Text = ""; popup.IsOpen = false; }));
            popup.IsOpen = true;
        };
        var language = new Button { Content = "RU / EN" };
        language.Click += (s, e) => Tr.Save(Tr.English ? "ru" : "en");
        foreach (var button in new[] { language, bell })
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            CaptionButtons.Children.Insert(0, button);
        }
    }
}
