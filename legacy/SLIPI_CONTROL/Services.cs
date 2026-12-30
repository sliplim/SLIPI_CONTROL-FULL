using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;
namespace SlipiControl;

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [DllImport("shell32.dll")] public static extern void SHChangeNotify(int id, uint flags, nint a, nint b);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX s);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool SystemParametersInfo(uint action, uint param, string value, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfo")]
    public static extern bool ReadParameter(uint action, uint param, [Out] char[] value, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint SendMessageTimeout(nint hwnd, uint msg, nint w, string l, uint flags, uint timeout, out nint result);
}

static class SystemService
{
    public static Native.MEMORYSTATUSEX Memory()
    {
        var m = new Native.MEMORYSTATUSEX { Length = 64 };
        Native.GlobalMemoryStatusEx(ref m);
        return m;
    }

    public static (long idle, long total) CpuTimes()
    {
        Native.GetSystemTimes(out var i, out var k, out var u);
        return (i, k + u);
    }

    public static (long rx, long tx) NetworkBytes()
    {
        long r = 0, t = 0;
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.GetIPProperties().GatewayAddresses.Count == 0) continue;
            var s = n.GetIPStatistics();
            r += s.BytesReceived;
            t += s.BytesSent;
        }
        return (r, t);
    }

    static string Reg(string key, string name) =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, name, null)?.ToString()?.Trim() ?? "нет данных";

    public static string Hardware()
    {
        var gpus = new List<string>();
        using var video = Registry.LocalMachine.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var n in video?.GetSubKeyNames() ?? Array.Empty<string>())
        {
            if (!int.TryParse(n, out _)) continue;
            using var k = video.OpenSubKey(n);
            if (k?.GetValue("DriverDesc") is string d) gpus.Add(d);
        }
        const string bios = @"HARDWARE\DESCRIPTION\System\BIOS";
        var cpu = Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        var gpu = gpus.Count > 0 ? string.Join(", ", gpus.Distinct().Where(g => !g.Contains("Virtual"))) : "нет данных";
        return Tr.English
            ? $"CPU: {cpu}\\nGPU: {gpu}\\nRAM available: {Memory().TotalPhys / 1073741824.0:0.0} GB\\nMotherboard: {Reg(bios, "BaseBoardManufacturer")} {Reg(bios, "BaseBoardProduct")}"
            : $"Процессор: {cpu}\\nВидеокарта: {gpu}\\nОЗУ, доступно системе: {Memory().TotalPhys / 1073741824.0:0.0} ГБ\\nМатеринская плата: {Reg(bios, "BaseBoardManufacturer")} {Reg(bios, "BaseBoardProduct")}";
    }
}

public class TempFile(string fullName, long size)
{
    public string FullName => fullName;
    public long Size => size;
    public bool Selected { get; set; } = true;
    public string Label => Tr.English ? $"{size / 1048576.0:0.00} MB   {fullName}" : $"{size / 1048576.0:0.00} МБ   {fullName}";
}

static class CleanupService
{
    static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");

    public static List<TempFile> Scan()
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint   // не переходим по ссылкам за пределы Temp
        };
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] roots = [Root, Path.Combine(local, @"Google\Chrome\User Data\Default\Cache"), Path.Combine(local, @"Microsoft\Edge\User Data\Default\Cache")];
        return roots.Where(Directory.Exists).SelectMany(r => new DirectoryInfo(r).EnumerateFiles("*", options))
            .Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1))
            .Select(f => new TempFile(f.FullName, f.Length)).ToList();
    }

    public static int Delete(List<TempFile> files)
    {
        var count = 0;
        foreach (var f in files)
        {
            try { File.Delete(f.FullName); count++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return count;
    }
}

public class StartupItem(string name, string command, string location, string kind, bool canToggle, bool enabled)
{
    public string Name => name;
    public System.Windows.Media.ImageSource Icon => Icons.Get(StartupService.ExePath(command));
    public string Kind => kind;
    public bool CanToggle => canToggle;
    public bool Enabled
    {
        get => enabled;
        set { StartupService.Set(this, value); enabled = value; }
    }
    public string Label => $"{name}, {StartupService.Publisher(command)}\n{location}: {command}";
}

static class StartupService
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<StartupItem> Load()
    {
        var list = new List<StartupItem>();
        Add(Registry.CurrentUser, Run, "Run", "Реестр, текущий пользователь", true);
        Add(Registry.LocalMachine, Run, "Run", "Все пользователи, только просмотр", false);
        Add(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32",
            "Все пользователи (32 бит), только просмотр", false);
        var folder = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
        foreach (var f in folder.EnumerateFiles().Where(f => f.Name != "desktop.ini"))
            list.Add(new StartupItem(f.Name, f.FullName, "Папка автозагрузки", "StartupFolder", true,
                IsEnabled(Registry.CurrentUser, "StartupFolder", f.Name)));
        return list;

        void Add(RegistryKey hive, string path, string kind, string where, bool canToggle)
        {
            using var key = hive.OpenSubKey(path);
            if (key == null) return;
            foreach (var n in key.GetValueNames())
                list.Add(new StartupItem(n, key.GetValue(n)?.ToString() ?? "", where, kind, canToggle,
                    IsEnabled(hive, kind, n)));
        }
    }

    static bool IsEnabled(RegistryKey hive, string kind, string name)
    {
        using var key = hive.OpenSubKey(Approved + kind);
        return key?.GetValue(name) is not byte[] { Length: > 0 } data || (data[0] & 1) == 0;
    }

    // Тот же обратимый механизм, что использует Диспетчер задач: запись не удаляется.
    public static void Set(StartupItem item, bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Approved + item.Kind);
        var data = new byte[12];
        data[0] = (byte)(on ? 2 : 3);
        if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        key.SetValue(item.Name, data, RegistryValueKind.Binary);
    }

    public static string ExePath(string command)
    {
        var s = Environment.ExpandEnvironmentVariables(command);
        if (s.StartsWith('"')) return s.Split('"')[1];
        var end = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return end < 0 ? s : s[..(end + 4)];
    }

    public static string Publisher(string command)
    {
        var s = Environment.ExpandEnvironmentVariables(command);
        var quoted = s.StartsWith('"');
        var end = quoted ? s.IndexOf('"', 1) : s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        var path = end <= 0 ? s : quoted ? s[1..end] : s[..(end + 4)];
        var company = File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).CompanyName : null;
        return string.IsNullOrWhiteSpace(company) ? "издатель неизвестен" : company;
    }
}

static class WallpaperService
{
    public static string Get()
    {
        var buffer = new char[260];
        Native.ReadParameter(0x73, (uint)buffer.Length, buffer, 0);
        return new string(buffer).Split('\0')[0];
    }
    public static bool Set(string path) => Native.SystemParametersInfo(0x14, 0, path, 3);
}

static class ThemeService
{
    public static bool Toggle()
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var light = key.GetValue("AppsUseLightTheme") is int v && v == 0 ? 1 : 0;
        key.SetValue("AppsUseLightTheme", light, RegistryValueKind.DWord);
        key.SetValue("SystemUsesLightTheme", light, RegistryValueKind.DWord);
        Native.SendMessageTimeout(0xFFFF, 0x1A, 0, "ImmersiveColorSet", 2, 200, out _);
        return light == 1;
    }
}
