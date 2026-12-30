using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace SlipiControl;

public partial class MainWindow
{
    TaskCompletionSource recordingDone;

    // Перед обновлением: остановить запись и дождаться сохранения файла.
    public async Task PrepareExit()
    {
        if (replay != null) await EndSegment();
        if (recorder != null) StopRecording();
        if (recordingDone != null) await Task.WhenAny(recordingDone.Task, Task.Delay(15000));
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static bool Autostart
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return run?.GetValue("SLIPI CONTROL") != null
                && (approved?.GetValue("SLIPI CONTROL") is not byte[] { Length: > 0 } data || (data[0] & 1) == 0);
        }
        set
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            using var approved = Registry.CurrentUser.CreateSubKey(ApprovedKey);
            approved.DeleteValue("SLIPI CONTROL", false);
            if (value) run.SetValue("SLIPI CONTROL", $"\"{Environment.ProcessPath}\" --tray");
            else run.DeleteValue("SLIPI CONTROL", false);
        }
    }

    static string WidgetFile(string name) => Path.Combine(App.DataDir, "widget-" + name + ".txt");
    static bool Shows(string name) => !File.Exists(WidgetFile(name)) || File.ReadAllText(WidgetFile(name)) != "0";
    static double Number(string name, double fallback) =>
        File.Exists(WidgetFile(name)) && double.TryParse(File.ReadAllText(WidgetFile(name)), out var v) ? v : fallback;

    static string WidgetLine(MainViewModel vm)
    {
        var parts = new List<string>();
        if (Shows("cpu")) parts.Add($"CPU {vm.CpuRing}");
        if (Shows("gpu")) parts.Add($"GPU {vm.GpuRing}");
        if (Shows("ram")) parts.Add($"{L("ОЗУ", "RAM")} {vm.RamLoad:0}%");
        if (Shows("ping")) parts.Add(vm.PingText);
        return string.Join("   ", parts);
    }

    void AddExtraSettings(StackPanel panel)
    {
        panel.Children.Add(Head(L("Запуск", "Startup")));
        var auto = new CheckBox { Content = L("Запускать вместе с Windows (сразу в трей)", "Start with Windows (in the tray)"), IsChecked = Autostart };
        auto.Click += (sender, e) => Autostart = auto.IsChecked == true;
        panel.Children.Add(auto);

        panel.Children.Add(Head(L("Виджет", "Widget")));
        foreach (var (id, name) in new[] { ("cpu", "CPU"), ("gpu", "GPU"), ("ram", L("Память", "Memory")), ("ping", L("Пинг и потери", "Ping and loss")) })
        {
            var box = new CheckBox { Content = name, IsChecked = Shows(id) };
            box.Click += (sender, e) => File.WriteAllText(WidgetFile(id), box.IsChecked == true ? "1" : "0");
            panel.Children.Add(box);
        }
        foreach (var (id, name, min, max, start) in new[] { ("size", L("Размер текста", "Text size"), 10.0, 20.0, 12.0),
            ("alpha", L("Непрозрачность фона", "Background opacity"), 30.0, 255.0, 150.0) })
        {
            panel.Children.Add(new TextBlock { Text = name, Margin = new Thickness(0, 8, 0, 4) });
            var slider = new Slider { Minimum = min, Maximum = max, Value = Number(id, start), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            slider.ValueChanged += (sender, e) => File.WriteAllText(WidgetFile(id), Math.Round(slider.Value).ToString());
            panel.Children.Add(slider);
        }

        panel.Children.Add(Head(L("Журнал", "Log")));
        panel.Children.Add(Make(L("Открыть журнал ошибок", "Open error log"), () =>
        {
            var log = Path.Combine(App.DataDir, "log.txt");
            if (!File.Exists(log)) File.WriteAllText(log, "");
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{log}\""));
        }));
    }
}
