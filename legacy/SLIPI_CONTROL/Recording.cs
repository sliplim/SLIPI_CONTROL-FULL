using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace SlipiControl;

public partial class MainWindow
{
    static string L(string ru, string en) => Tr.English ? en : ru;
    static Brush Hex(string c) => (Brush)new BrushConverter().ConvertFromString(c);
    static TextBlock Muted(string text) => new() { Text = text, Opacity = 0.55, TextWrapping = TextWrapping.Wrap };
    static Border CardOf(UIElement child) => new() { Style = (Style)Application.Current.FindResource("Card"), Child = child };
    static string ShotFolderFile => Path.Combine(App.DataDir, "shot-folder.txt");
    static string ShotFolder()
    {
        var saved = File.Exists(ShotFolderFile) ? File.ReadAllText(ShotFolderFile).Trim() : "";
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SLIPI");
        try { return Directory.CreateDirectory(saved == "" ? fallback : saved).FullName; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Directory.CreateDirectory(fallback).FullName; }   // диск отключён или нет доступа
    }

    readonly List<FileSystemWatcher> watchers = [];
    DispatcherTimer reload;
    Button recordButton;

    void UpdateRecordButton()
    {
        if (recordButton != null) recordButton.Content = recorder == null ? L("●  Начать запись", "●  Start recording") : L("■  Остановить запись", "■  Stop recording");
    }

    static void Explore(string args) => Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });

    void WatchCaptures()
    {
        watchers.ForEach(w => w.Dispose());
        watchers.Clear();
        foreach (var path in new[] { RecordingFolder(), ShotFolder() }.Distinct())
        {
            var watcher = new FileSystemWatcher(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite };
            void Changed(object s, FileSystemEventArgs e) => Dispatcher.BeginInvoke(() => { reload.Stop(); reload.Start(); });
            watcher.Created += Changed;
            watcher.Changed += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += (s, e) => Changed(s, e);
            watcher.EnableRaisingEvents = true;
            watchers.Add(watcher);
        }
        LoadRecent();
    }

    void LoadRecent() => _ = RefreshClips();

    // ── Бинды: одна клавиша ──
    readonly List<Action> hotkeyLabels = [];

    void RegisterAll() => hotkeysPaused = false;
    void UnregisterAll() => hotkeysPaused = true;
    static void SaveBind(int i, int key) { File.WriteAllText(BindFile(Binds[i].Id), $"0,{key}"); bindCache[i] = (0, key); }

    static bool Forbidden(Key k) => k is Key.Tab or Key.Enter or Key.Space or Key.CapsLock or Key.NumLock or Key.Scroll or Key.LWin or Key.RWin or Key.Apps
        or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.F12 or Key.PrintScreen
        or Key.Sleep or Key.ImeProcessed or Key.DeadCharProcessed or Key.None;

    FrameworkElement HotkeyField(int index)
    {
        var box = new Button { MinWidth = 160, Margin = new Thickness(0) };
        var note = Muted("");
        var capturing = false;
        void Show() => box.Content = Describe(Bind(index));
        void End() { if (!capturing) return; capturing = false; Show(); RegisterAll(); }
        hotkeyLabels.Add(Show);
        Show();
        box.Click += (_, _) =>
        {
            capturing = true;
            UnregisterAll();
            box.Focus();
            box.Content = L("Нажмите клавишу…", "Press a key…");
            note.Text = L("Esc — отмена, Delete — сброс", "Esc to cancel, Delete to clear");
        };
        box.LostKeyboardFocus += (_, _) => End();
        box.PreviewKeyDown += (_, e) =>
        {
            if (!capturing) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { note.Text = ""; End(); return; }
            if (Forbidden(key)) { note.Text = L("Эту клавишу назначить нельзя", "This key can’t be assigned"); return; }
            var code = key is Key.Delete or Key.Back ? 0 : KeyInterop.VirtualKeyFromKey(key);
            var previous = Bind(index).Key;
            var other = code == 0 ? -1 : Enumerable.Range(0, Binds.Length).FirstOrDefault(j => j != index && Bind(j).Key == code, -1);
            SaveBind(index, code);
            if (code != 0 && !Register(index))
            {
                SaveBind(index, previous);
                note.Text = L("Клавиша занята другой программой", "Key is taken by another app");
            }
            else
            {
                if (other >= 0) SaveBind(other, 0);
                note.Text = other < 0 ? "" : L("Клавиша снята с действия: ", "Key removed from: ") + Tr.T(Binds[other].Name);
            }
            End();
            hotkeyLabels.ForEach(update => update());
        };
        var clear = Make("✕", () => { SaveBind(index, 0); note.Text = ""; RegisterAll(); hotkeyLabels.ForEach(update => update()); });
        clear.ToolTip = L("Сбросить", "Clear");
        clear.Margin = new Thickness(8, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(box);
        row.Children.Add(clear);
        var panel = new StackPanel();
        panel.Children.Add(row);
        panel.Children.Add(note);
        return panel;
    }
}
