using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace SlipiControl;

public partial class MainWindow
{
    static string ClipFile(string name) => Path.Combine(App.DataDir, "clip-" + name + ".txt");
    static string ReadSetting(string name, string fallback = "") => File.Exists(ClipFile(name)) ? File.ReadAllText(ClipFile(name)) : fallback;
    static int ReplayLength
    {
        get
        {
            return int.TryParse(ReadSetting("length", "30"), out var seconds)
                ? Math.Clamp(seconds, 15, 300) : 30;
        }
    }
    static string ReplayDir => Directory.CreateDirectory(Path.Combine(App.DataDir, "replay")).FullName;

    static ScreenRecorderLib.RecorderOptions ClipOptions(bool microphone)
    {
        var speaker = ReadSetting("speaker");
        var mic = ReadSetting("micdevice");
        var sources = new List<ScreenRecorderLib.AudioSourceBase>();
        // Existing installations keep system audio enabled by default.
        if (ReadSetting("speaker-enabled", "1") != "0")
            sources.Add(speaker == "" ? ScreenRecorderLib.LoopbackAudioSource.Default : new ScreenRecorderLib.LoopbackAudioSource(speaker));
        if (microphone) sources.Add(mic == "" ? ScreenRecorderLib.CaptureAudioSource.Default : new ScreenRecorderLib.CaptureAudioSource(mic));
        return new ScreenRecorderLib.RecorderOptions
        {
            AudioOptions = new ScreenRecorderLib.AudioOptions { IsAudioEnabled = sources.Count > 0, AudioSources = sources },
            VideoEncoderOptions = new ScreenRecorderLib.VideoEncoderOptions
            {
                Framerate = int.Parse(ReadSetting("fps", "60")),
                Bitrate = int.Parse(ReadSetting("mbit", "12")) * 1_000_000
            }
        };
    }

    // Буфер пишется короткими фиксированными сегментами. Длительность выбранного клипа
    // применяется при финальном сохранении, а не задаёт период ротации сегментов.
    object replay;
    TaskCompletionSource<string> replayDone;
    DispatcherTimer replayTimer;
    bool replayBusy;
    const int ReplaySegmentSeconds = 5;
    readonly List<string> segments = [];
    TextBlock clipStatus;
    CheckBox replayBox;

    void ClipStatus(string text) { if (clipStatus != null) clipStatus.Text = text; Status(text); }

    void StartSegment()
    {
        var active = ScreenRecorderLib.Recorder.CreateRecorder(ClipOptions(File.Exists(Path.Combine(App.DataDir, "mic.txt"))));
        var done = new TaskCompletionSource<string>();
        active.OnRecordingComplete += (sender, e) => done.TrySetResult(e.FilePath);
        active.OnRecordingFailed += (sender, e) => done.TrySetResult(null);
        active.Record(Path.Combine(ReplayDir, $"{DateTime.Now.Ticks}.mp4"));
        replay = active;
        replayDone = done;
    }

    async Task<string> EndSegment()
    {
        var done = replayDone;
        ((ScreenRecorderLib.Recorder)replay).Stop();
        replay = null;
        await Task.WhenAny(done.Task, Task.Delay(15000));
        return done.Task.IsCompletedSuccessfully ? done.Task.Result : null;
    }

    async Task Rotate()
    {
        var finishing = EndSegment();
        StartSegment();
        var file = await finishing;
        if (file != null) segments.Add(file);
        var keep = Math.Max(2, (int)Math.Ceiling(ReplayLength / (double)ReplaySegmentSeconds) + 2);
        while (segments.Count > keep)
        {
            try { File.Delete(segments[0]); } catch { }
            segments.RemoveAt(0);
        }
    }

    async Task SetReplay(bool on)
    {
        if (replayBusy || on == (replay != null)) return;
        replayBusy = true;
        try
        {
            if (!on)
            {
                replayTimer.Stop();
                await EndSegment();
                ClipStatus(L("Повтор выключен.", "Replay is off."));
            }
            else if (recorder != null) ClipStatus(L("Сначала остановите обычную запись.", "Stop the normal recording first."));
            else if (await EnsureFfmpeg() != null)
            {
                foreach (var old in Directory.GetFiles(ReplayDir)) File.Delete(old);
                segments.Clear();
                StartSegment();
                replayTimer.Interval = TimeSpan.FromSeconds(ReplaySegmentSeconds);
                replayTimer.Start();
                ClipStatus(L("Повтор включён. Нажмите клавишу сохранения, чтобы оставить последние секунды.", "Replay is on. Press the save key to keep the last seconds."));
            }
        }
        catch (Exception e) { ClipStatus(L("Повтор не запустился: ", "Replay failed: ") + e.Message); }
        replayBusy = false;
        if (replayBox != null) replayBox.IsChecked = replay != null;
    }

    async Task SaveReplay()
    {
        if (replay == null) { ClipStatus(L("Сначала включите повтор на вкладке «Клипы».", "Turn replay on in the Clips tab first.")); System.Media.SystemSounds.Hand.Play(); return; }
        if (replayBusy) return;
        replayBusy = true;
        try
        {
            replayTimer.Stop();
            await Rotate();
            var tool = await EnsureFfmpeg();
            if (tool == null) return;
            var list = Path.Combine(ReplayDir, "list.txt");
            var joined = Path.Combine(ReplayDir, "joined.mp4");
            File.WriteAllLines(list, segments.Where(File.Exists).Select(s => $"file '{s.Replace("'", "'\\''")}'"));
            if (segments.Count == 0) throw new InvalidOperationException(L("Буфер ещё заполняется. Подождите и попробуйте снова.", "The replay buffer is still warming up. Please wait and try again."));
            await Ffmpeg(tool, "-y", "-f", "concat", "-safe", "0", "-i", list, "-c", "copy", joined);
            var durationLog = await Ffmpeg(tool, "-i", joined);
            var match = Regex.Match(durationLog, @"Duration: (\d+):(\d+):([\d.]+)");
            var available = match.Success
                ? int.Parse(match.Groups[1].Value) * 3600 + int.Parse(match.Groups[2].Value) * 60 + double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture)
                : 0;
            if (available + 0.25 < ReplayLength)
            {
                var missing = Math.Ceiling(ReplayLength - available);
                ClipStatus(L($"Буфер ещё заполняется. Подождите примерно {missing:0} сек.", $"Replay buffer is warming up. Wait about {missing:0} sec."));
                return;
            }
            var output = Path.Combine(RecordingFolder(), $"SLIPI_replay_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.mp4");
            // Calculate the start offset from the measured concatenated duration.
            // Accurate seeking is intentionally performed after -i and the video is re-encoded:
            // stream-copy seeking can snap to keyframes and produce clips much shorter than selected.
            var startAt = Math.Max(0, available - ReplayLength);
            await Ffmpeg(tool, "-y", "-i", joined,
                "-ss", startAt.ToString("0.###", CultureInfo.InvariantCulture),
                "-t", ReplayLength.ToString(CultureInfo.InvariantCulture),
                "-map", "0:v:0", "-map", "0:a?", "-c:v", "libx264", "-preset", "veryfast", "-crf", "20",
                "-c:a", "aac", "-b:a", "160k", "-avoid_negative_ts", "make_zero",
                "-movflags", "+faststart", output);
            ClipStatus(File.Exists(output) ? L("Повтор сохранён: ", "Replay saved: ") + output : L("Не удалось сохранить повтор.", "Could not save the replay."));
            System.Media.SystemSounds.Asterisk.Play();
        }
        catch (Exception e) { ClipStatus(L("Ошибка повтора: ", "Replay error: ") + e.Message); }
        finally { replayBusy = false; if (replay != null) replayTimer.Start(); }
    }

    static async Task<string> Ffmpeg(string tool, params string[] args)
    {
        var info = new ProcessStartInfo(tool) { CreateNoWindow = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info);
        var log = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return log;
    }

    async Task<string> EnsureFfmpeg()
    {
        var tool = Path.Combine(App.DataDir, "ffmpeg.exe");
        if (File.Exists(tool)) return tool;
        if (MessageBox.Show(L("Скачать FFmpeg (большой файл, больше 100 МБ) с GitHub? Он нужен для повтора, обрезки и сжатия.",
            "Download FFmpeg (over 100 MB) from GitHub? It is needed for replay, trimming and compression."), "SLIPI CONTROL", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return null;
        ClipStatus(L("Скачиваю FFmpeg, подождите…", "Downloading FFmpeg…"));
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SLIPI-CONTROL");
        using var json = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/tags/latest"));
        var asset = json.RootElement.GetProperty("assets").EnumerateArray().First(a => a.GetProperty("name").GetString() == "ffmpeg-master-latest-win64-gpl.zip");
        var zip = Path.Combine(App.DataDir, "ffmpeg.zip");
        await using (var source = await http.GetStreamAsync(asset.GetProperty("browser_download_url").GetString()))
        await using (var target = File.Create(zip)) await source.CopyToAsync(target);
        if (asset.TryGetProperty("digest", out var digest) && digest.GetString() is { } expected)
        {
            using var check = File.OpenRead(zip);
            if (!expected.Equals("sha256:" + Convert.ToHexString(SHA256.HashData(check)), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("FFmpeg: checksum mismatch");
        }
        using (var archive = ZipFile.OpenRead(zip)) archive.Entries.First(x => x.FullName.EndsWith("bin/ffmpeg.exe")).ExtractToFile(tool, true);
        File.Delete(zip);
        return tool;
    }

    async Task EditClip(string source, double from, double to, double megabytes)
    {
        var tool = await EnsureFfmpeg();
        if (tool == null) return;
                var output = Path.Combine(Path.GetDirectoryName(source), Path.GetFileNameWithoutExtension(source) + $"_{(megabytes > 0 ? "small" : "cut")}_{DateTime.Now:HHmmss}.mp4");
        string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        ClipStatus(L("Обрабатываю…", "Working…"));
        if (megabytes <= 0)
        {
            if (to <= from) { ClipStatus(L("Конец должен быть больше начала.", "End must be after start.")); return; }
            await Ffmpeg(tool, "-y", "-ss", N(from), "-to", N(to), "-i", source, "-c", "copy", output);
        }
        else
        {
            var match = Regex.Match(await Ffmpeg(tool, "-i", source), @"Duration: (\d+):(\d+):([\d.]+)");
            if (!match.Success) { ClipStatus(L("Не удалось узнать длину видео.", "Could not read the video length.")); return; }
            var seconds = int.Parse(match.Groups[1].Value) * 3600 + int.Parse(match.Groups[2].Value) * 60 + double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            var kbit = (int)(megabytes * 0.95 * 8192 / seconds) - 128;
            if (kbit < 100) { ClipStatus(L("Видео слишком длинное для такого размера: сначала обрежьте.", "Too long for this size: trim it first.")); return; }
            await Ffmpeg(tool, "-y", "-i", source, "-c:v", "libx264", "-preset", "veryfast", "-b:v", $"{kbit}k", "-maxrate", $"{kbit}k",
                "-bufsize", $"{kbit * 2}k", "-c:a", "aac", "-b:a", "128k", output);
        }
        ClipStatus(File.Exists(output) ? L("Готово: ", "Done: ") + output : L("FFmpeg не смог обработать файл.", "FFmpeg failed."));
    }

    record GameProfile(string Game, bool Crosshair, bool Widget, bool Replay, bool Performance, string Title = null, string Exe = null);
    static string ProfilesFile => Path.Combine(App.DataDir, "game-profiles.json");
    static List<GameProfile> Profiles() => File.Exists(ProfilesFile) ? JsonSerializer.Deserialize<List<GameProfile>>(File.ReadAllText(ProfilesFile)) : [];
    GameProfile activeProfile;
    bool addedCross, addedWidget, addedReplay;

    static void Power(string plan) => Process.Start(new ProcessStartInfo("powercfg", "/setactive " + plan) { CreateNoWindow = true });

    async Task CheckProfiles()
    {
        if (activeProfile != null)
        {
            if (Process.GetProcessesByName(activeProfile.Game).Length > 0) return;
            if (addedCross && crosshairs.Overlay.IsOn) ToggleCrosshairOverlay();
            if (addedWidget && widget != null) ToggleWidget();
            if (addedReplay) await SetReplay(false);
            if (activeProfile.Performance) Power("SCHEME_BALANCED");
            activeProfile = null;
            RefreshGames();
            return;
        }
        var p = Profiles().FirstOrDefault(x => Process.GetProcessesByName(x.Game).Length > 0);
        if (p == null) return;
        activeProfile = p;
        ((MainViewModel)DataContext).Game = p.Game;   // для отчётов и карточек игр
        RefreshGames();
        addedCross = p.Crosshair && !crosshairs.Overlay.IsOn;
        addedWidget = p.Widget && widget == null;
        addedReplay = p.Replay && replay == null;
        if (addedCross) ToggleCrosshairOverlay();
        if (addedWidget) ToggleWidget();
        if (p.Performance) Power("SCHEME_MIN");
        if (addedReplay) await SetReplay(true);
    }

    static TextBox Input(string text, double width) => new() { Text = text, Width = width, Margin = new Thickness(0, 0, 10, 6), Padding = new Thickness(6, 4, 6, 4),
        Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(39, 35, 47)), BorderThickness = new Thickness(0) };
}
