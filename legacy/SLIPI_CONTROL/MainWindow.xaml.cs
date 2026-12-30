using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
namespace SlipiControl;

public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        InitTray();
        SourceInitialized += (_, _) =>
        {
            var round = 2;   // скруглённые углы Windows 11
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, 4);
        };
    }
    void Minimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Toggle(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Go(object s, RoutedEventArgs e)
    {
        if (FindTab((string)((FrameworkElement)s).Tag) is { } target) Tabs.SelectedItem = target;
    }
    void Info(object s, RoutedEventArgs e) => MessageBox.Show(((MainViewModel)DataContext).Hardware, "SLIPI CONTROL");
    void Run(object s, RoutedEventArgs e)
    {
        var part = ((string)((FrameworkElement)s).Tag).Split(';');   // файл; аргументы; runas
        if (MessageBox.Show(Tr.T("Выполнить действие?"), "SLIPI CONTROL", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Process.Start(new ProcessStartInfo(part[0], part[1]) { UseShellExecute = true, Verb = part[2] });
    }
    void Shut(object s, RoutedEventArgs e) => Close();
    void Open(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo((string)((FrameworkElement)s).Tag) { UseShellExecute = true });
}
