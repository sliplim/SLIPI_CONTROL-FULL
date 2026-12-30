using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SlipiControl;

public partial class MainWindow
{
    record Found(string Title, string Exe, string Source);
    WrapPanel gameCards;

    static SolidColorBrush GameHex(string c) => (SolidColorBrush)new BrushConverter().ConvertFrom(c);
    static TextBlock Text(string s, double size = 13, double opacity = 1) => new() { Text = s, FontSize = size, Opacity = opacity, TextTrimming = TextTrimming.CharacterEllipsis };
    static void SaveProfiles(List<GameProfile> all) => File.WriteAllText(ProfilesFile, JsonSerializer.Serialize(all));

    static FrameworkElement Logo(string exe, string title, double size)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            return new Image { Width = size, Height = size, Source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()) };
        }
        catch
        {
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(10), Background = GameHex("#2C2739"),
                Child = new TextBlock { Text = title[..1].ToUpper(), Foreground = GameHex("#A78BFA"), FontSize = size / 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }
    }

    Border Tile(UIElement child, double width, Action click)
    {
        var scale = new ScaleTransform(1, 1);
        var tile = new Border { Style = (Style)FindResource("Card"), Width = width, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(12),
            Cursor = Cursors.Hand, Focusable = true, Child = child, RenderTransform = scale, RenderTransformOrigin = new Point(0.5, 0.5) };
        void Zoom(double to)
        {
            var move = new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(120));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, move);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, move);
        }
        tile.MouseEnter += (s, e) => Zoom(1.025);
        tile.MouseLeave += (s, e) => Zoom(1);
        tile.MouseLeftButtonUp += (s, e) => click();
        tile.KeyDown += (s, e) => { if (e.Key == Key.Enter) click(); };
        return tile;
    }

    void InitGames()
    {
        // игра из старого поля «имя процесса» становится обычным профилем
        var old = ((MainViewModel)DataContext).Game;
        if (!string.IsNullOrEmpty(old) && !Profiles().Any(x => x.Game.Equals(old, StringComparison.OrdinalIgnoreCase)))
            SaveProfiles([.. Profiles(), new GameProfile(old, false, false, false, true)]);
        var profileActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        profileActions.Children.Add(Make(L("Импорт профилей", "Import profiles"), ImportGameProfiles));
        profileActions.Children.Add(Make(L("Экспорт профилей", "Export profiles"), ExportGameProfiles));
        GameLibrary.Children.Add(profileActions);
        gameCards = new WrapPanel();
        GameLibrary.Children.Add(gameCards);
        RefreshGames();
    }


    void ExportGameProfiles()
    {
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "slipi-game-profiles.json", DefaultExt = ".json" };
            if (dialog.ShowDialog() != true) return;
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(Profiles(), new JsonSerializerOptions { WriteIndented = true }));
            Status(L("Игровые профили экспортированы.", "Game profiles exported."));
        }
        catch (Exception e) { Status(L("Не удалось экспортировать профили: ", "Could not export profiles: ") + e.Message); }
    }

    void ImportGameProfiles()
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json", Multiselect = false };
            if (dialog.ShowDialog() != true) return;
            var imported = JsonSerializer.Deserialize<List<GameProfile>>(File.ReadAllText(dialog.FileName)) ?? [];
            var merged = Profiles() ?? [];
            foreach (var profile in imported.Where(p => !string.IsNullOrWhiteSpace(p.Game)))
            {
                var index = merged.FindIndex(p => p.Game.Equals(profile.Game, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) merged[index] = profile; else merged.Add(profile);
            }
            SaveProfiles(merged);
            RefreshGames();
            Status(L($"Импортировано профилей: {imported.Count}.", $"Imported profiles: {imported.Count}."));
        }
        catch (Exception e) { Status(L("Не удалось импортировать профили: ", "Could not import profiles: ") + e.Message); }
    }


    void RefreshGames()
    {
        gameCards.Children.Clear();
        var games = Profiles().OrderBy(p => p.Title ?? p.Game).ToList();
        if (games.Count == 0)
        {
            var empty = Empty("\uE7FC", L("Добавьте первую игру", "Add your first game"),
                L("Выберите её из списка: название, значок и процесс определятся сами.", "Pick it from the list: name, icon and process are detected for you."));
            empty.Width = 330; empty.Margin = new Thickness(0, 0, 10, 10);
            gameCards.Children.Add(empty);
        }
        foreach (var p in games)
        {
            var title = p.Title ?? p.Game;
            var box = new StackPanel();
            var logo = Logo(p.Exe, title, 52); logo.HorizontalAlignment = HorizontalAlignment.Left;
            box.Children.Add(logo);
            var name = Text(title, 14); name.Margin = new Thickness(0, 10, 0, 2); name.FontWeight = FontWeights.SemiBold;
            box.Children.Add(name);
            var options = new[] { (p.Crosshair, L("прицел", "crosshair")), (p.Widget, L("виджет", "widget")), (p.Replay, L("повтор", "replay")), (p.Performance, L("мощность", "power")) };
            box.Children.Add(Text(string.Join(" · ", options.Where(o => o.Item1).Select(o => o.Item2)), 11, 0.55));
            var active = activeProfile?.Game == p.Game;
            var state = Text(active ? L("● Профиль активен", "● Profile active") : L("Нажмите, чтобы настроить", "Click to set up"), 11, active ? 1 : 0.5);
            state.Margin = new Thickness(0, 8, 0, 0);
            if (active) state.Foreground = GameHex("#A78BFA");
            box.Children.Add(state);
            var tile = Tile(box, 180, () => EditGame(p));
            if (active) tile.BorderBrush = GameHex("#A78BFA");
            gameCards.Children.Add(tile);
        }
        var add = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        add.Children.Add(Glyph("\uE710", 28));
        var label = Text(L("Добавить игру", "Add game")); label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(0, 8, 0, 0);
        add.Children.Add(label);
        gameCards.Children.Add(Tile(add, 150, PickGame));
        Appear(gameCards);
    }

    Window Dialog(string title, double height, UIElement content)
    {
        var window = new Window { Title = title, Owner = this, Width = 520, Height = height, WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, Foreground = Brushes.White, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        var head = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 12) };
        var close = new Button { Content = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), Margin = new Thickness(8, 0, 0, 0) };
        close.Click += (s, e) => window.Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var caption = Text(title, 17); caption.FontWeight = FontWeights.SemiBold; caption.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(caption);
        head.MouseLeftButtonDown += (s, e) => window.DragMove();
        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(content);
        window.Content = new Border { CornerRadius = new CornerRadius(16), Background = GameHex("#17151F"), BorderBrush = GameHex("#3B364A"),
            BorderThickness = new Thickness(1), Padding = new Thickness(18), Child = root };
        window.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) window.Close(); };
        window.Loaded += (s, e) => Appear((UIElement)window.Content);
        return window;
    }

    void EditGame(GameProfile p)
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(L("Название", "Name"), 12, 0.6));
        var name = Input(p.Title ?? p.Game, 320);
        name.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(name);
        CheckBox Option(string label, bool on)
        {
            var c = new CheckBox { Style = (Style)FindResource("Switch"), Content = label, IsChecked = on };
            panel.Children.Add(c);
            return c;
        }
        var cross = Option(L("Прицел", "Crosshair"), p.Crosshair);
        var meter = Option(L("Виджет FPS", "FPS widget"), p.Widget);
        var keep = Option(L("Мгновенный повтор", "Instant replay"), p.Replay);
        var power = Option(L("Высокая производительность", "High performance"), p.Performance);
        var window = Dialog(p.Title ?? p.Game, 400, panel);
        void Finish(GameProfile updated)
        {
            var all = Profiles().Where(x => !x.Game.Equals(p.Game, StringComparison.OrdinalIgnoreCase)).ToList();
            if (updated != null) all.Add(updated);
            else if (p.Game.Equals(((MainViewModel)DataContext).Game, StringComparison.OrdinalIgnoreCase)) ((MainViewModel)DataContext).Game = "";
            SaveProfiles(all);
            window.Close();
            RefreshGames();
        }
        var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(Accent(L("Сохранить", "Save"), () =>
        {
            Finish(p with { Title = name.Text.Trim() is { Length: > 0 } t ? t : p.Game, Crosshair = cross.IsChecked == true,
                Widget = meter.IsChecked == true, Replay = keep.IsChecked == true, Performance = power.IsChecked == true });
            if (keep.IsChecked == true) _ = EnsureFfmpeg();
        }));
        if (File.Exists(p.Exe)) row.Children.Add(Make(L("Запустить игру", "Launch game"), () =>
        {
            try { Process.Start(new ProcessStartInfo(p.Exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(p.Exe) }); window.Close(); }
            catch (Exception x) { MessageBox.Show(x.Message, "SLIPI CONTROL"); }
        }));
        row.Children.Add(Make(L("Удалить", "Delete"), () =>
        {
            if (MessageBox.Show(L("Удалить профиль?", "Delete profile?"), p.Title ?? p.Game, MessageBoxButton.YesNo) == MessageBoxResult.Yes) Finish(null);
        }));
        panel.Children.Add(row);
        window.ShowDialog();
    }

    void PickGame()
    {
        var root = new DockPanel();
        var search = Input("", double.NaN);
        search.ToolTip = L("Поиск", "Search");
        var status = Text("", 12, 0.7);
        var list = new StackPanel();
        var bottom = new WrapPanel();
        foreach (var (e, dock) in new (FrameworkElement, Dock)[] { (search, Dock.Top), (status, Dock.Top), (bottom, Dock.Bottom) })
        { DockPanel.SetDock(e, dock); root.Children.Add(e); }
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var window = Dialog(L("Выберите игру", "Choose a game"), 620, root);
        List<Found> found = [];

        void Add(Found f)
        {
            var game = Path.GetFileNameWithoutExtension(f.Exe);
            var all = Profiles();
            var i = all.FindIndex(x => x.Game.Equals(game, StringComparison.OrdinalIgnoreCase));
            // существующий профиль сохраняет свои настройки, получает только имя и значок
            if (i >= 0) all[i] = all[i] with { Title = all[i].Title ?? f.Title, Exe = f.Exe };
            else all.Add(new GameProfile(game, false, true, false, true, f.Title, f.Exe));
            SaveProfiles(all);
            ((dynamic)DataContext).Game = game;
            window.Close();
            RefreshGames();
        }
        void Show()
        {
            list.Children.Clear();
            var hits = found.Where(f => f.Title.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)).ToList();
            status.Text = hits.Count == 0 ? L("Ничего не найдено. Запустите игру и обновите список или выберите файл.", "Nothing found. Start the game and refresh, or choose its file.") : L("Найдено: ", "Found: ") + hits.Count;
            foreach (var f in hits.Take(150))
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                var logo = Logo(f.Exe, f.Title, 32); logo.Margin = new Thickness(0, 0, 12, 0);
                line.Children.Add(logo);
                var names = new StackPanel();
                names.Children.Add(Text(f.Title, 14));
                names.Children.Add(Text(f.Source, 11, 0.6));
                line.Children.Add(names);
                list.Children.Add(Tile(line, double.NaN, () => Add(f)));
            }
        }
        async Task Scan()
        {
            list.Children.Clear();
            status.Text = L("Ищем игры и приложения…", "Looking for games and apps…");
            try { found = await OnSta(Detect); Show(); }
            catch (Exception x) { status.Text = L("Не удалось получить список: ", "Could not list apps: ") + x.Message; }
        }
        search.TextChanged += (s, e) => Show();
        bottom.Children.Add(Make(L("Обновить список", "Refresh"), () => _ = Scan()));
        bottom.Children.Add(Make(L("Выбрать файл игры", "Choose game file"), () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "EXE|*.exe" };
            if (d.ShowDialog() == true) Add(new Found(Path.GetFileNameWithoutExtension(d.FileName), d.FileName, ""));
        }));
        _ = Scan();
        window.ShowDialog();
    }

    static Task<T> OnSta<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        var thread = new Thread(() => { try { done.SetResult(work()); } catch (Exception x) { done.SetException(x); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    static List<Found> Detect()
    {
        var all = new List<Found>();
        var deep = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 };
        void Try(Action a) { try { a(); } catch { } }

        Try(() => // Steam
        {
            var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            foreach (Match lib in Regex.Matches(File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\""))
                Try(() =>
                {
                    var apps = Path.Combine(lib.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
                    foreach (var acf in Directory.GetFiles(apps, "appmanifest_*.acf"))
                        Try(() =>
                        {
                            var text = File.ReadAllText(acf);
                            string Value(string key) => Regex.Match(text, $"\"{key}\"\\s+\"([^\"]+)\"").Groups[1].Value;
                            var exe = new DirectoryInfo(Path.Combine(apps, "common", Value("installdir"))).EnumerateFiles("*.exe", deep)
                                .Where(f => !Regex.IsMatch(f.Name, "unins|setup|redist|crash|launcher|anticheat|report|helper", RegexOptions.IgnoreCase))
                                .MaxBy(f => f.Length);
                            if (exe != null) all.Add(new Found(Value("name"), exe.FullName, "Steam"));
                        });
                });
        });
        Try(() => // Epic Games
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            foreach (var item in Directory.GetFiles(dir, "*.item"))
                Try(() =>
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(item));
                    string V(string k) => json.RootElement.GetProperty(k).GetString();
                    all.Add(new Found(V("DisplayName"), Path.GetFullPath(Path.Combine(V("InstallLocation"), V("LaunchExecutable"))), "Epic Games"));
                });
        });
        Try(() => // запущенные сейчас
        {
            foreach (var p in Process.GetProcesses())
                Try(() => { if (p.MainWindowHandle != 0 && p.Id != Environment.ProcessId) all.Add(new Found(p.MainWindowTitle is { Length: > 0 } t ? t : p.ProcessName, p.MainModule.FileName, L("Запущено сейчас", "Running now"))); });
        });
        Try(() => // меню «Пуск»
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var folder in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
                foreach (var link in Directory.EnumerateFiles(Environment.GetFolderPath(folder), "*.lnk", deep))
                    Try(() =>
                    {
                        string target = shell.CreateShortcut(link).TargetPath;
                        var name = Path.GetFileNameWithoutExtension(link);
                        if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target) && !Regex.IsMatch(name + Path.GetFileName(target), "unins|удал", RegexOptions.IgnoreCase))
                            all.Add(new Found(name, target, L("Приложение", "App")));
                    });
        });
        return all.DistinctBy(f => f.Exe.ToLowerInvariant()).OrderBy(f => f.Source is "Steam" or "Epic Games" ? 0 : 1).ThenBy(f => f.Title).ToList();
    }
}
