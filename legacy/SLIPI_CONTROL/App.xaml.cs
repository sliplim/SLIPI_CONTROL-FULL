using System.IO;
using System.Windows;
namespace SlipiControl;

public partial class App : Application
{
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SLIPI CONTROL");
    static Mutex single;
    static EventWaitHandle showSignal;

    static void Log(object error)
    {
        try { File.AppendAllText(Path.Combine(DataDir, "log.txt"), $"{DateTime.Now:s} {error}\n"); }
        catch (IOException) { }
    }

    // Только одна копия: вторая показывает окно первой и закрывается.
    void EnsureSingle()
    {
        bool owned;
        try
        {
            single = new Mutex(false, "SLIPI_CONTROL_single");
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "SLIPI_CONTROL_show");
            // ждём: при перезапуске от администратора старая копия ещё закрывается
            try { owned = single.WaitOne(4000); }
            catch (AbandonedMutexException) { owned = true; }
        }
        catch (UnauthorizedAccessException) { Environment.Exit(0); return; }
        if (!owned) { showSignal.Set(); Environment.Exit(0); }
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (MainWindow is not Window window) return;
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }), null, Timeout.Infinite, false);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        Directory.CreateDirectory(DataDir);
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log(a.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, a) => Log(a.Exception);
        DispatcherUnhandledException += (_, a) =>
        {
            Log(a.Exception);
            MessageBox.Show(a.Exception.Message, "SLIPI CONTROL");
            a.Handled = true;
        };
        EnsureSingle();
        base.OnStartup(e);
    }
}
