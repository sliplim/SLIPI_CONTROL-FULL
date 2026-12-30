using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace SlipiControl;

// Все переводы лежат в lang/en.json («русский»: «перевод»). Новый язык — ещё один такой файл.
public class Tr : IValueConverter
{
    static string LangFile => Path.Combine(App.DataDir, "lang.txt");
    public static bool English { get; private set; } = File.Exists(LangFile) && File.ReadAllText(LangFile) == "en";
    static readonly Dictionary<string, string> Words = Load("en");
    static readonly Dictionary<string, string> Back = Words.GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.First().Key);
    static DispatcherTimer timer;
    static readonly KeyValuePair<string, string>[] WordPrefixes = Words.Where(p => p.Key.EndsWith(": ") || p.Key.EndsWith(" ")).OrderByDescending(p => p.Key.Length).ToArray();
    static readonly KeyValuePair<string, string>[] BackPrefixes = Back.Where(p => p.Key.EndsWith(": ") || p.Key.EndsWith(" ")).OrderByDescending(p => p.Key.Length).ToArray();
    static bool needed = English;   // на русском без переключений переводить нечего

    static Dictionary<string, string> Load(string code)
    {
        using var stream = typeof(Tr).Assembly.GetManifestResourceStream($"lang.{code}.json");
        if (stream == null) return [];   // файл не попал в сборку: остаёмся на русском
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
    }

    public static string T(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var map = English ? Words : Back;
        if (map.TryGetValue(text, out var word)) return word;
        var split = text.IndexOf("  ", StringComparison.Ordinal);   // «значок  текст»
        if (split > 0 && map.TryGetValue(text[(split + 2)..], out var tail)) return text[..(split + 2)] + tail;
        foreach (var p in English ? WordPrefixes : BackPrefixes)   // «Скриншот сохранён: » + путь
            if (text.StartsWith(p.Key, StringComparison.Ordinal)) return p.Value + text[p.Key.Length..];
        return text;
    }

    public static void Save(string code)
    {
        File.WriteAllText(LangFile, code);
        English = code == "en";
        needed = true;
        ApplyAll();
    }

    public static void Start()
    {
        if (timer != null) return;
        // Ловит и те тексты, что появляются позже: сообщения, списки, виджет, диалоги.
        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000), DispatcherPriority.Background, (_, _) => { if (Application.Current.MainWindow is { IsActive: true }) ApplyAll(); }, Application.Current.Dispatcher);
        ApplyAll();
    }

    static void ApplyAll()
    {
        if (!needed) return;
        var seen = new HashSet<DependencyObject>();
        foreach (Window window in Application.Current.Windows)
            if (window.IsVisible) Walk(window, seen);
    }

    static void Walk(DependencyObject node, HashSet<DependencyObject> seen)
    {
        if (!seen.Add(node)) return;
        if (node is TextBlock text) Set(text, TextBlock.TextProperty);
        if (node is ContentControl { Content: string } content) Set(content, ContentControl.ContentProperty);
        if (node is HeaderedContentControl { Header: string } headed && headed is not TabItem { Parent: TabControl { Name: "Tabs" } })
            Set(headed, HeaderedContentControl.HeaderProperty);
        if (node is FrameworkElement { ToolTip: string } element) Set(element, FrameworkElement.ToolTipProperty);
        foreach (var child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject d) Walk(d, seen);
        if (node is Visual)
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i), seen);
    }

    static void Set(DependencyObject target, DependencyProperty property)
    {
        var binding = BindingOperations.GetBinding(target, property);
        if (binding != null)
        {
            if (binding.Converter is Tr) BindingOperations.GetBindingExpression(target, property).UpdateTarget();
            else if (binding.Converter == null && binding.StringFormat == null)
            {
                var copy = new Binding { Path = binding.Path, Converter = new Tr(), Mode = BindingMode.OneWay };
                if (binding.ElementName != null) copy.ElementName = binding.ElementName;
                if (binding.RelativeSource != null) copy.RelativeSource = binding.RelativeSource;
                if (binding.Source != null) copy.Source = binding.Source;
                BindingOperations.SetBinding(target, property, copy);
            }
        }
        else if (target.GetValue(property) is string old && T(old) is var now && now != old) target.SetCurrentValue(property, now);
    }

    public object Convert(object value, Type type, object p, System.Globalization.CultureInfo c) => value is string s ? T(s) : value;
    public object ConvertBack(object value, Type type, object p, System.Globalization.CultureInfo c) => value;
}

// Бинды только «слушают» клавиатуру: нажатие всегда уходит дальше, в игру или другую программу.
public partial class MainWindow
{
    delegate nint KeyHook(int code, nint message, nint data);
    [DllImport("user32.dll")] static extern nint SetWindowsHookEx(int id, KeyHook hook, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string name);

    KeyHook keyHook;   // ссылка нужна, чтобы делегат не удалил сборщик мусора
    bool hotkeysPaused;
    readonly HashSet<int> held = [];

    void StartHotkeys()
    {
        keyHook = (code, message, data) =>
        {
            if (code >= 0)
            {
                var key = Marshal.ReadInt32(data);
                if (message == 0x101 || message == 0x105) held.Remove(key);
                else if (held.Add(key) && message == 0x100 && !hotkeysPaused
                    && !new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(m => GetAsyncKeyState(m) < 0)   // Ctrl+S и т. п. не наши
                    )
                    for (var i = 0; i < Binds.Length; i++)
                        if (Bind(i).Key == key)
                        {
                            var id = Binds[i].Id;
                            Dispatcher.BeginInvoke(() => { if (!(IsActive && Keyboard.FocusedElement is TextBox { IsReadOnly: false })) Do(id); });
                        }
            }
            return CallNextHookEx(0, code, message, data);
        };
        for (var i = 0; i < Binds.Length; i++) Bind(i);
        var thread = new Thread(() =>
        {
            var hook = SetWindowsHookEx(13, keyHook, GetModuleHandle(null), 0);
            Dispatcher.Run();
            UnhookWindowsHookEx(hook);
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }
}
