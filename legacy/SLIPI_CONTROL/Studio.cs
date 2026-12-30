using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
namespace SlipiControl;

public partial class MainWindow
{
    static readonly (string Id, string Name, int Mods, int Key)[] Binds =
        [("record", "Запись экрана", 0, 0x78), ("widget", "Виджет FPS", 0, 0x77), ("cross", "Прицел", 0, 0x76),
         ("shot", "Скриншот", 0, 0x79), ("box", "Чёрный ящик", 0, 0x75), ("replay", "Сохранить повтор", 0, 0x73)];   // F9, F8, F7, F10, F6
    object recorder;

    static string BindFile(string id) => Path.Combine(App.DataDir, $"bind-{id}.txt");
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (int Mods, int Key)> bindCache = new();
    static (int Mods, int Key) Bind(int i) => bindCache.GetOrAdd(i, ReadBind);
    static (int Mods, int Key) ReadBind(int i)
    {
        var file = BindFile(Binds[i].Id);
        var parts = File.Exists(file) ? File.ReadAllText(file).Split(',') : [];
        // Старые сочетания с Ctrl/Alt заменяются клавишей по умолчанию; 0 — не назначено.
        return parts.Length == 2 && parts[0] == "0" && int.TryParse(parts[1], out var k) ? (0, k) : (0, Binds[i].Key);
    }
    static string Describe((int Mods, int Key) b)
    {
        if (b.Key == 0) return Tr.English ? "Not set" : "Не назначено";
        var key = KeyInterop.KeyFromVirtualKey(b.Key);
        return key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
    }

    static bool Register(int i) => true;   // клавиши ловит общий перехватчик из Loc.cs

    void Status(string text) {
        AddNotice(text); text = Tr.T(text); if (clipStatus != null) clipStatus.Text = text; }

    void Do(string id)
    {
        try
        {
            if (id == "record") Record();
            else if (id == "widget") ToggleWidget();
            else if (id == "cross") Crosshair();
            else if (id == "shot") Shot();
            else if (id == "replay") _ = SaveReplay();
            else ((MainViewModel)DataContext).Hotkey();
        }
        catch (Exception e)
        {
            File.AppendAllText(Path.Combine(App.DataDir, "log.txt"), $"{DateTime.Now:s} {id}: {e}\n");
            Status("Не получилось: " + e.Message);
            if (id == "record" && MessageBox.Show(Tr.T("Запись не запустилась. Возможно, нужен Visual C++ Redistributable. Открыть его загрузку у Microsoft?"),
                "SLIPI CONTROL", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("https://aka.ms/vs/17/release/vc_redist.x64.exe") { UseShellExecute = true });
        }
    }

    static string RecordingFolderFile => Path.Combine(App.DataDir, "record-folder.txt");

    static string RecordingFolder()
    {
        var configured = File.Exists(RecordingFolderFile) ? File.ReadAllText(RecordingFolderFile).Trim() : "";
        var folder = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "SLIPI")
            : configured;
        Directory.CreateDirectory(folder);
        return folder;
    }

    static string RecordingFile() =>
        Path.Combine(RecordingFolder(), $"SLIPI_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.mp4");

    // Отдельные методы: если библиотека не загрузится, ошибку поймает Do.
    void Record()
    {
        if (recorder != null) { StopRecording(); return; }
        if (replay != null) { Status(L("Сначала выключите повтор на вкладке «Клипы».", "Turn replay off in the Clips tab first.")); return; }
        StartRecording(File.Exists(Path.Combine(App.DataDir, "mic.txt")));
    }

    void StartRecording(bool microphone)
    {
        var options = ClipOptions(microphone);
        var active = ScreenRecorderLib.Recorder.CreateRecorder(options);
        active.OnRecordingComplete += (sender, e) => Dispatcher.BeginInvoke(() => { Status("Видео сохранено: " + e.FilePath); _ = RefreshClips(); });
        active.OnRecordingFailed += (sender, e) => Dispatcher.BeginInvoke(() => { recorder = null; Title = "SLIPI CONTROL"; UpdateRecordButton(); Status("Ошибка записи: " + e.Error); });
        recordingDone = new TaskCompletionSource();
        var done = recordingDone;
        active.OnRecordingComplete += (sender, e) => done.TrySetResult();
        active.OnRecordingFailed += (sender, e) => done.TrySetResult();
        active.Record(RecordingFile());
        recorder = active;
        Title = "● SLIPI CONTROL";
        UpdateRecordButton();
        Status("Идёт запись. Нажмите бинд или кнопку ещё раз, чтобы остановить.");
        System.Media.SystemSounds.Asterisk.Play();
    }

    void StopRecording()
    {
        ((ScreenRecorderLib.Recorder)recorder).Stop();
        recorder = null;
        Title = "SLIPI CONTROL";
        UpdateRecordButton();
        System.Media.SystemSounds.Exclamation.Play();
    }

    void Shot()
    {
        var area = System.Windows.Forms.SystemInformation.VirtualScreen;
        using var bitmap = new System.Drawing.Bitmap(area.Width, area.Height);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(area.Left, area.Top, 0, 0, bitmap.Size);
        var file = Path.Combine(ShotFolder(), $"SLIPI_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png");
        bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
        System.Media.SystemSounds.Asterisk.Play();
        Status("Скриншот сохранён: " + file);
        _ = RefreshClips();
    }

    void Crosshair() => ToggleCrosshairOverlay();

    static void Tester()
    {
        var info = new TextBlock { Foreground = Brushes.White, Margin = new Thickness(20), TextWrapping = TextWrapping.Wrap,
            Text = "Нажимайте клавиши и кнопки мыши в этом окне." };
        var window = new Window { Title = "SLIPI CONTROL", Width = 460, Height = 260, Content = info, Focusable = true,
            Background = new SolidColorBrush(Color.FromRgb(18, 17, 22)), WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var held = new HashSet<Key>();
        var clicks = new Dictionary<MouseButton, int>();
        var bounces = 0;
        window.KeyDown += (sender, e) => { held.Add(e.Key); info.Text = L($"Нажаты: {string.Join(", ", held)}", $"Pressed: {string.Join(", ", held)}"); };
        window.KeyUp += (sender, e) => { held.Remove(e.Key); info.Text = L($"Отпущена: {e.Key}\nЕщё удерживаются: {string.Join(", ", held)}", $"Released: {e.Key}\nStill held: {string.Join(", ", held)}"); };
        var last = new Dictionary<MouseButton, int>();
        window.MouseDown += (sender, e) =>
        {
            if (last.TryGetValue(e.ChangedButton, out var at) && e.Timestamp - at < 80) bounces++;
            last[e.ChangedButton] = e.Timestamp;
            clicks[e.ChangedButton] = clicks.GetValueOrDefault(e.ChangedButton) + 1;
            info.Text = string.Join("\n", clicks.Select(c => $"{c.Key}: {c.Value}")) + L($"\nПодозрительно быстрых повторов (дребезг): {bounces}", $"\nSuspiciously fast repeats (key bounce): {bounces}");
        };
        window.Show();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct RmProcess
    {
        public int Pid; public System.Runtime.InteropServices.ComTypes.FILETIME Started;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string App;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
        public int Type; public uint State; public uint Session;
        [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
    }
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint session, int flags, StringBuilder key);
    [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint session);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint session, uint files, string[] names, uint apps, nint appList, uint services, string[] serviceList);
    [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcess[] list, out uint reasons);

    void WhoHolds()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Какой файл занят?" };
        if (dialog.ShowDialog() != true) return;
        if (RmStartSession(out var session, 0, new StringBuilder(64)) != 0) { Status("Windows не дала проверить файл."); return; }
        try
        {
            RmRegisterResources(session, 1, [dialog.FileName], 0, 0, 0, null);
            var list = new RmProcess[32];
            uint count = 32;
            var result = RmGetList(session, out _, ref count, list, out _);
            Status(result != 0 ? "Не удалось получить список." : count == 0 ? "Этот файл сейчас никто не держит."
                : L("Файл держат:\n", "File is held by:\n") + string.Join("\n", list.Take((int)count).Select(p => $"{p.App} (PID {p.Pid})")));
        }
        finally { RmEndSession(session); }
    }

    static Button Make(string text, Action run)
    {
        var button = new Button { Content = Tr.T(text), FontFamily = new FontFamily("Segoe UI"), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (sender, e) => run();
        return button;
    }
    static TextBlock Head(string text) => new() { Text = Tr.T(text), FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 8), TextWrapping = TextWrapping.Wrap };
    static TabItem Page(string name, string glyph, StackPanel panel) => new()
        { Header = name, Tag = glyph, Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };

    void InitStudio()
    {
        var settings = new StackPanel();
        settings.Children.Add(Head(Tr.English ? "Hotkeys: click a field and press a key. It works in every app" : "Бинды: щёлкните по полю и нажмите клавишу. Она действует во всех программах"));
        for (var i = 0; i < Binds.Length; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock { Text = Tr.T(Binds[i].Name), Width = 180, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(HotkeyField(i));
            settings.Children.Add(row);
        }
        settings.Children.Add(Head("Язык / Language"));
        foreach (var (name, code) in new[] { ("Русский", "ru"), ("English", "en") })
            settings.Children.Add(Make(name, () => Tr.Save(code)));
        settings.Children.Add(Head(Tr.English ? "Updates" : "Обновление"));
        settings.Children.Add(Make(Tr.English ? "Check for updates" : "Проверить обновление",
            async () => await ((MainViewModel)DataContext).CheckUpdate(true)));

        AddExtraSettings(settings);
        settings.Children.Add(Make(L("Перезапустить Проводник (применить оформление)", "Restart Explorer (apply appearance)"), () =>
        { foreach (var p in System.Diagnostics.Process.GetProcessesByName("explorer")) p.Kill(); }));
        Tabs.Items.Add(CreateCrosshairPage());
        InitClips();
        InitGames();
        Tabs.Items.Add(Page("Настройки", "\uE713", settings));
        AddDiagnosticTools();
        ConsolidateNavigation();
        Loaded += (sender, e) => Tr.Start();
        Closing += (sender, e) => { if (recorder != null) StopRecording(); };
        SourceInitialized += (sender, e) => StartHotkeys();
    }

    // Keep the existing feature pages intact, but expose only six primary destinations.
    void ConsolidateNavigation()
    {
        var pages = Tabs.Items.OfType<TabItem>().ToList();
        TabItem Take(string header) => pages.FirstOrDefault(t => string.Equals(t.Header as string, header, StringComparison.OrdinalIgnoreCase));
        TabItem overview = Take("Обзор");
        TabItem games = Take("Игры");
        TabItem optimization = Take("Оптимизация");
        TabItem cleanup = Take("Очистка");
        TabItem diagnostics = Take("Диагностика");
        TabItem personalization = Take("Персонализация");
        TabItem history = Take("История");
        TabItem clips = Take("Клипы");
        TabItem crosshair = Take("Прицелы");
        TabItem settings = Take("Настройки");

        // Detach old pages before re-parenting their content into grouped destinations.
        Tabs.Items.Clear();
        TabControl Group(params TabItem[] items)
        {
            var group = new TabControl { Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), ItemContainerStyle = (Style)FindResource("Sub") };
            foreach (var item in items.Where(x => x != null)) group.Items.Add(item);
            return group;
        }
        TabItem Root(string ru, string en, string glyph, object content) => new()
        {
            Header = ru, Tag = glyph, Content = content
        };

        if (overview != null) { overview.Header = "Главная"; Tabs.Items.Add(overview); }
        if (games != null) { games.Header = Tr.English ? "Games" : "Игры"; Tabs.Items.Add(games); }
        if (crosshair != null) { crosshair.Header = Tr.English ? "Crosshair" : "Прицел"; Tabs.Items.Add(crosshair); }
        if (clips != null) { clips.Header = "Клипы"; Tabs.Items.Add(clips); }
        if (diagnostics != null)
        {
            diagnostics.Header = "Мониторинг";
            Tabs.Items.Add(diagnostics);
        }
        if (personalization != null) { personalization.Header = "Персонализация"; personalization.Content = BuildDesktop(); Tabs.Items.Add(personalization); }
        if (optimization != null)
        {
            var parts = new List<TabItem> { new() { Header = "Настройки Windows", Content = optimization.Content } };
            optimization.Content = null;
            if (cleanup != null) { parts.Add(new() { Header = "Очистка", Content = cleanup.Content }); cleanup.Content = null; }
            optimization.Header = "Оптимизация";
            optimization.Content = Group(parts.ToArray());
            Tabs.Items.Add(optimization);
        }
        if (history != null && diagnostics?.Content is DockPanel holder && holder.Children.OfType<TabControl>().FirstOrDefault() is { } views)
        {
            var past = new TabItem { Header = "История", Content = history.Content, Style = null };
            history.Content = null;
            views.Items.Add(past);
        }
        if (settings != null) { settings.Header = "Настройки"; Tabs.Items.Add(settings); }
        InitHeader();

        // Refresh the shared capture library whenever its destination is selected.
        Tabs.SelectionChanged += async (_, e) =>
        {
            if (e.Source == Tabs && Tabs.SelectedItem is TabItem selected &&
                string.Equals(selected.Header as string, Tr.English ? "Clips" : "Клипы", StringComparison.OrdinalIgnoreCase))
                await RefreshClips();
        };
    }

}
