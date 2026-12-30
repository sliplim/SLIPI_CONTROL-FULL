using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
namespace SlipiControl;

public partial class MainWindow
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IThumbFactory { [PreserveSig] int GetImage(ThumbSize size, int flags, out nint bitmap); }
    [StructLayout(LayoutKind.Sequential)] struct ThumbSize { public int Width, Height; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, nint context, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IThumbFactory factory);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint handle);

    static BitmapSource Thumbnail(string path)
    {
        try
        {
            var iid = typeof(IThumbFactory).GUID;
            SHCreateItemFromParsingName(path, 0, ref iid, out var factory);
            if (factory.GetImage(new ThumbSize { Width = 480, Height = 270 }, 0, out var handle) != 0) return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHBitmap(handle, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally { DeleteObject(handle); }
        }
        catch { return null; }
    }

    static TextBlock Glyph(string glyph, double size) => new() { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
        Foreground = Hex("#A78BFA"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    Border Section(params UIElement[] children)
    {
        var stack = new StackPanel();
        foreach (var child in children) stack.Children.Add(child);
        return new Border { Style = (Style)FindResource("Card"), Child = stack };
    }

    Border Empty(string glyph, string title, string hint)
    {
        var heading = Text(title, 16); heading.HorizontalAlignment = HorizontalAlignment.Center; heading.Margin = new Thickness(0, 10, 0, 4);
        var body = new TextBlock { Text = hint, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        return Section(Glyph(glyph, 34), heading, body);
    }

    static Button Accent(string text, Action run)
    {
        var button = Make(text, run);
        button.FontFamily = new FontFamily("Segoe UI");
        button.Background = Hex("#7C3AED");
        return button;
    }

    Button IconAction(string glyph, string label, Action run)
    {
        // Use readable text labels instead of private-use font glyphs, which can render as boxes on some Windows installations.
        var button = Make(label, run);
        button.Content = new TextBlock
        {
            Text = label,
            FontFamily = new FontFamily("Segoe UI"),
            VerticalAlignment = VerticalAlignment.Center
        };
        button.FontFamily = new FontFamily("Segoe UI");
        button.MinWidth = 116;
        return button;
    }

    static void Appear(UIElement element) => element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));

    void Choice(StackPanel panel, string title, string setting, string fallback, IEnumerable<(string Label, string Value)> options)
    {
        panel.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 8, 0, 4), Opacity = 0.65 });
        var chips = new ListBox { ItemsPanel = (ItemsPanelTemplate)FindResource("Wrap") };
        ScrollViewer.SetHorizontalScrollBarVisibility(chips, ScrollBarVisibility.Disabled);
        foreach (var (label, value) in options)
            chips.Items.Add(new ListBoxItem { Content = label, FontFamily = new FontFamily("Segoe UI"), Tag = value, IsSelected = ReadSetting(setting, fallback) == value });
        chips.SelectionChanged += (sender, e) =>
        {
            e.Handled = true;
            if (chips.SelectedItem is not ListBoxItem item) return;
            File.WriteAllText(ClipFile(setting), (string)item.Tag);
            if (setting == "length") ClipStatus(L("Новая длительность будет применяться к следующему сохранению.", "The new duration will be used for the next saved replay."));
        };
        panel.Children.Add(chips);
    }

    // A single recent-capture gallery: replay clips, manual recordings and screenshots.
    WrapPanel clipCards;
    int clipLoad;
    TextBlock captureCount;
    CheckBox micCaptureBox;
    CheckBox systemAudioBox;

    static string ClipFolder => RecordingFolder();

    static IEnumerable<FileInfo> CaptureFiles()
    {
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".png", ".jpg", ".jpeg" };
        foreach (var folder in new[] { RecordingFolder(), ShotFolder() }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<FileInfo> files;
            try { files = new DirectoryInfo(folder).EnumerateFiles().Where(f => extensions.Contains(f.Extension)).ToArray(); }
            catch { continue; }
            foreach (var file in files) yield return file;
        }
    }

    async Task RefreshClips()
    {
        if (clipCards == null) return;
        var load = ++clipLoad;
        clipCards.Children.Clear();
        clipCards.Children.Add(new TextBlock { Text = L("Обновляем галерею…", "Refreshing gallery…"), Opacity = 0.6, Margin = new Thickness(4) });
        try
        {
            var all = CaptureFiles().OrderByDescending(f => f.LastWriteTime).ToList();
            var files = all.Take(4).ToList();
            var images = await OnSta(() => files.Select(f => Thumbnail(f.FullName)).ToList());
            if (load != clipLoad) return;
            clipCards.Children.Clear();
            if (captureCount != null) captureCount.Text = L($"Всего материалов: {all.Count}", $"Total captures: {all.Count}");
            if (files.Count == 0)
            {
                var empty = Empty("\uE714", L("Здесь появятся ваши клипы и скриншоты", "Your clips and screenshots will appear here"),
                    L("Сохраните повтор, начните запись или сделайте скриншот.", "Save a replay, start recording or take a screenshot."));
                empty.MinWidth = 440;
                clipCards.Children.Add(empty);
            }
            for (var i = 0; i < files.Count; i++) clipCards.Children.Add(ClipCard(files[i], images[i]));
            Appear(clipCards);
        }
        catch (Exception e)
        {
            if (load != clipLoad) return;
            clipCards.Children.Clear();
            clipCards.Children.Add(Empty("\uE783", L("Не удалось загрузить галерею", "Could not load gallery"), e.Message));
        }
    }

    Border ClipCard(FileInfo file, BitmapSource image)
    {
        var video = file.Extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase);
        void Open() => Process.Start(new ProcessStartInfo(file.FullName) { UseShellExecute = true });
        var preview = new Border { Height = 112, CornerRadius = new CornerRadius(10), Background = Hex("#121116"), ClipToBounds = true,
            Child = Glyph(video ? "\uE768" : "\uE91B", 30) };
        if (image != null) preview.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        if (video)
        {
            var play = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = Hex("#990B0910"),
                Child = new TextBlock { Text = "\uE768", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 17, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            preview.Child = new Grid { Children = { play } };
        }
        var name = Text(Path.GetFileNameWithoutExtension(file.Name), 12); name.Margin = new Thickness(0, 8, 0, 2); name.TextTrimming = TextTrimming.CharacterEllipsis;
        var details = Text($"{file.LastWriteTime:dd.MM.yyyy HH:mm}  ·  {file.Length / 1048576.0:0.#} MB", 10, 0.55);
        var row = new UniformGrid { Columns = video ? 4 : 3, Margin = new Thickness(0, 8, 0, 0) };
        void AddAction(string glyph, string tip, Action run)
        {
            var button = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, ToolTip = tip,
                Margin = new Thickness(2), Padding = new Thickness(7, 6, 7, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Click += (sender, e) => { e.Handled = true; try { run(); } catch (Exception x) { ClipStatus(x.Message); } };
            row.Children.Add(button);
        }
        AddAction("\uE768", L("Открыть", "Open"), Open);
        if (video) AddAction("\uE8C6", L("Обрезать видео", "Trim video"), () => EditDialog(file.FullName));
        AddAction("\uE838", L("Показать в папке", "Show in folder"), () => Explore($"/select,\"{file.FullName}\""));
        AddAction("\uE74D", L("Удалить", "Delete"), () =>
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file.FullName, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin, Microsoft.VisualBasic.FileIO.UICancelOption.DoNothing);
            _ = RefreshClips();
        });
        var body = new StackPanel();
        body.Children.Add(preview);
        body.Children.Add(name);
        body.Children.Add(details);
        body.Children.Add(row);
        return Tile(body, 205, Open);
    }

    void EditDialog(string source)
    {
        var panel = new StackPanel();
        panel.Children.Add(Muted(L("Укажите фрагмент, который нужно сохранить. Исходный файл останется без изменений.", "Choose the section to keep. The original file will remain unchanged.")));
        var from = Input("0", 76); var to = Input("15", 76);
        var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (label, box) in new[] { (L("От, сек.  ", "From, sec.  "), from), (L("До, сек.  ", "To, sec.  "), to) })
        { row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(box); }
        panel.Children.Add(row);
        var window = Dialog(Path.GetFileName(source), 260, panel);
        var actions = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        actions.Children.Add(Accent(L("Создать обрезанную копию", "Create trimmed copy"), async () =>
        {
            if (!double.TryParse(from.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ||
                !double.TryParse(to.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) || b <= a)
            { ClipStatus(L("Проверьте начало и конец фрагмента.", "Check the start and end values.")); return; }
            window.Close();
            try { await EditClip(source, a, b, 0); await RefreshClips(); }
            catch (Exception e) { ClipStatus(e.Message); }
        }));
        panel.Children.Add(actions);
        window.ShowDialog();
    }

    void InitClips()
    {
        var panel = new StackPanel();
        replayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ReplaySegmentSeconds) };
        replayTimer.Tick += async (sender, e) =>
        {
            if (replayBusy || replay == null) return;
            replayBusy = true;
            try { await Rotate(); }
            catch (Exception x) { ClipStatus(x.Message); }
            replayBusy = false;
        };

        // Capture controls and replay are deliberately together: one capture area, one gallery.
        var hero = new StackPanel();
        hero.Children.Add(Head(L("Захват игрового момента", "Capture your gameplay")));
        hero.Children.Add(Muted(L("Сохраняйте последние секунды, записывайте видео целиком или делайте скриншоты — всё появится в одной галерее.",
            "Save the last seconds, record a full session or take screenshots — everything appears in one gallery.")));
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
        recordButton = Accent(L("●  Начать запись", "●  Start recording"), () => Do("record"));
        var shotButton = IconAction("\uE91B", L("Скриншот", "Screenshot"), () => Do("shot"));
        var saveButton = IconAction("\uE768", L("Сохранить повтор", "Save replay"), () => _ = SaveAndRefresh());
        actions.Children.Add(recordButton); actions.Children.Add(shotButton); actions.Children.Add(saveButton);
        hero.Children.Add(actions);
        clipStatus = Muted(L("Готово к захвату.", "Ready to capture."));
        clipStatus.Margin = new Thickness(0, 8, 0, 0);
        hero.Children.Add(clipStatus);
        panel.Children.Add(Section(hero));

        var replayOptions = new StackPanel();
        replayBox = new CheckBox { Style = (Style)FindResource("Switch"), Content = L("Буфер повтора", "Replay buffer"), FontSize = 15 };
        replayBox.Click += async (sender, e) => await SetReplay(replayBox.IsChecked == true);
        Choice(replayOptions, L("Длительность сохраняемого повтора", "Replay duration"), "length", "30", [("15 сек.", "15"), ("30 сек.", "30"), ("60 сек.", "60"), ("120 сек.", "120"), ("180 сек.", "180"), ("240 сек.", "240"), ("300 сек. · 5 мин.", "300")]);
        panel.Children.Add(Section(replayBox, replayOptions));

        var quality = new StackPanel();
        Choice(quality, L("Частота кадров", "Frame rate"), "fps", "60", [("30 FPS", "30"), ("60 FPS", "60")]);
        Choice(quality, L("Качество видео", "Video quality"), "mbit", "12", [(L("Экономное", "Low"), "6"), (L("Сбалансированное", "Balanced"), "12"), (L("Высокое", "High"), "24")]);
        micCaptureBox = new CheckBox { Content = L("Записывать микрофон", "Record microphone"), IsChecked = File.Exists(Path.Combine(App.DataDir, "mic.txt")), Margin = new Thickness(0, 10, 0, 4) };
        micCaptureBox.Click += (_, _) => { var file = Path.Combine(App.DataDir, "mic.txt"); if (micCaptureBox.IsChecked == true) File.WriteAllText(file, "1"); else if (File.Exists(file)) File.Delete(file); };
        systemAudioBox = new CheckBox { Content = L("Записывать системный звук", "Record system audio"), IsChecked = ReadSetting("speaker-enabled", "1") != "0", Margin = new Thickness(0, 4, 0, 4) };
        systemAudioBox.Click += (_, _) => File.WriteAllText(ClipFile("speaker-enabled"), systemAudioBox.IsChecked == true ? "1" : "0");
        quality.Children.Add(Head(L("Звук", "Audio")));
        quality.Children.Add(systemAudioBox);
        quality.Children.Add(micCaptureBox);
        try
        {
            var system = (L("Устройство по умолчанию", "Default device"), "");
            Choice(quality, L("Устройство вывода", "Output device"), "speaker", "", new[] { system }.Concat(ScreenRecorderLib.Recorder.GetSystemAudioLoopbackDevices().Select(d => (d.FriendlyName, d.DeviceName))).ToList());
            Choice(quality, L("Микрофон", "Microphone"), "micdevice", "", new[] { system }.Concat(ScreenRecorderLib.Recorder.GetSystemAudioCaptureDevices().Select(d => (d.FriendlyName, d.DeviceName))).ToList());
        }
        catch (Exception e) { quality.Children.Add(Muted(L("Не удалось получить список аудиоустройств: ", "Could not list audio devices: ") + e.Message)); }
        var settings = Section(quality);
        settings.Visibility = Visibility.Collapsed;

        var galleryHeader = new DockPanel { Margin = new Thickness(0, 16, 0, 8) };
        var folderActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        folderActions.Children.Add(Make(L("Видео", "Videos"), () => { Directory.CreateDirectory(RecordingFolder()); Process.Start(new ProcessStartInfo(RecordingFolder()) { UseShellExecute = true }); }));
        folderActions.Children.Add(Make(L("Скриншоты", "Screenshots"), () => { Directory.CreateDirectory(ShotFolder()); Process.Start(new ProcessStartInfo(ShotFolder()) { UseShellExecute = true }); }));
        DockPanel.SetDock(folderActions, Dock.Right); galleryHeader.Children.Add(folderActions);
        var heading = Head(L("Последние материалы", "Recent captures")); heading.Margin = new Thickness(0, 8, 12, 4); galleryHeader.Children.Add(heading);
        panel.Children.Add(galleryHeader);
        captureCount = Muted(""); captureCount.Margin = new Thickness(0, 0, 0, 8); panel.Children.Add(captureCount);
        clipCards = new WrapPanel(); panel.Children.Add(clipCards);

        var settingsToggle = Make(L("⚙  Качество и звук", "⚙  Video and audio"), () =>
        {
            settings.Visibility = settings.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (settings.Visibility == Visibility.Visible) Appear(settings);
        });
        settingsToggle.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(settingsToggle);
        panel.Children.Add(settings);

        reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        reload.Tick += (_, _) => { reload.Stop(); if (recorder == null && IsVisible) _ = RefreshClips(); };
        WatchCaptures();
        IsVisibleChanged += (_, _) => { if (IsVisible && watchers.Count > 0) _ = RefreshClips(); };
        UpdateRecordButton();

        var checking = false;
        var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        watch.Tick += async (sender, e) =>
        {
            if (checking) return;
            checking = true;
            try { await CheckProfiles(); }
            catch (Exception x) { ClipStatus(x.Message); }
            checking = false;
        };
        watch.Start();
        var page = Page(L("Клипы", "Clips"), "\uE8B2", panel);
        Tabs.Items.Add(page);
        Tabs.SelectionChanged += (sender, e) => { if (e.Source == Tabs && Tabs.SelectedItem == page) _ = RefreshClips(); };
    }

    async Task SaveAndRefresh()
    {
        await SaveReplay();
        await RefreshClips();
    }
}
