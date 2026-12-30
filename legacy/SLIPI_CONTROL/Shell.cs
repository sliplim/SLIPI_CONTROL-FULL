using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
namespace SlipiControl;

public partial class MainWindow
{

    void InitTray()
    {
        var tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath),
            Text = "SLIPI CONTROL", Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        void Restore() { Show(); WindowState = WindowState.Normal; Activate(); }
        tray.DoubleClick += (_, _) => Restore();
        tray.ContextMenuStrip.Opening += (_, _) => { foreach (Forms.ToolStripItem item in tray.ContextMenuStrip.Items) item.Text = Tr.T(item.Text); };
        tray.ContextMenuStrip.Items.Add("Открыть", null, (_, _) => Restore());
        tray.ContextMenuStrip.Items.Add("Мини-виджет", null, (_, _) => ToggleWidget());
        tray.ContextMenuStrip.Items.Add("Выход", null, (_, _) => Close());
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
        Closed += (_, _) => tray.Dispose();

        string last = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timer.Tick += (_, _) =>
        {
            var vm = (MainViewModel)DataContext;
            vm.Record();
            vm.CheckGame();
            if (vm.QuietTime()) tray.ShowBalloonTip(5000, "SLIPI CONTROL", "Вы отошли: хорошее время для очистки и обновлений.", Forms.ToolTipIcon.Info);
            var alert = vm.Alert();
            if (alert != null && alert != last) AddNotice(alert);
            if (alert != null && alert != last) tray.ShowBalloonTip(5000, "SLIPI CONTROL", alert, Forms.ToolTipIcon.Warning);
            last = alert;
        };
        timer.Start();
        _ = Task.Run(MainViewModel.SaveState);
        InitStudio();
        Redesign();
        if (Environment.GetCommandLineArgs().Contains("--tray")) Loaded += (_, _) => Hide();
        Loaded += async (_, _) => await ((MainViewModel)DataContext).CheckUpdate(false);
    }

    async void Act(object s, RoutedEventArgs e)
    {
        var action = (string)((FrameworkElement)s).Tag;
        if (action == "widget") ToggleWidget();
        else if (action == "update") await ((MainViewModel)DataContext).CheckUpdate(true);
        else await ((MainViewModel)DataContext).Do(action);
    }
}
