using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SlipiControl;

// Вкладка «Прицелы»: связывает библиотеку, конструктор и оверлей с главным окном.
public partial class MainWindow
{
    CrosshairManager crosshairs;
    CrosshairLibraryView crosshairLibrary;
    CrosshairEditor crosshairEditor;
    readonly Grid crosshairHost = new();

    TabItem CreateCrosshairPage()
    {
        crosshairs = new CrosshairManager();
        crosshairLibrary = new CrosshairLibraryView(crosshairs, OpenCrosshairEditor, CrosshairHotkeyField);
        crosshairHost.Children.Add(crosshairLibrary);
        Closing += (_, e) => { if (crosshairEditor != null && !crosshairEditor.CanLeave()) e.Cancel = true; };
        Closed += (_, _) => crosshairs.Overlay.Hide();
        return new TabItem { Header = "Прицелы", Tag = "\uE7F4", Content = crosshairHost };
    }

    void OpenCrosshairEditor(CrosshairDoc doc)
    {
        crosshairEditor = new CrosshairEditor(crosshairs, doc, () =>
        {
            crosshairHost.Children.Clear();
            crosshairEditor = null;
            crosshairLibrary.Reload();
            crosshairHost.Children.Add(crosshairLibrary);
            Ui.FadeIn(crosshairLibrary);
        });
        crosshairHost.Children.Clear();
        crosshairHost.Children.Add(crosshairEditor);
    }

    // та же клавиша, что и в «Настройках»
    FrameworkElement CrosshairHotkeyField() => HotkeyField(2);

    void ToggleCrosshairOverlay()
    {
        if (crosshairs.Overlay.IsOn)
        {
            crosshairs.Overlay.Hide();
            Status("Прицел выключен.");
        }
        else if (crosshairs.Active is { } doc)
        {
            crosshairs.Apply(doc);
            Status("Прицел включён: " + doc.Name);
        }
        crosshairLibrary.RefreshState();
    }

    void AddDiagnosticTools()
    {
        var diagnostic = Tabs.Items.OfType<TabItem>().FirstOrDefault(t => (t.Header as string) == "Диагностика");
        if (diagnostic?.Content is not DockPanel outer) return;
        var inner = outer.Children.OfType<TabControl>().FirstOrDefault();
        var tools = inner?.Items.OfType<TabItem>().FirstOrDefault(t => (t.Header as string) == "Инструменты");
        if (tools?.Content is not DockPanel panel) return;
        var wrap = panel.Children.OfType<WrapPanel>().FirstOrDefault();
        if (wrap == null) return;
        wrap.Children.Add(Make("Проверка мыши и клавиатуры", Tester));
        wrap.Children.Add(Make("Что держит файл?", WhoHolds));
    }
}
