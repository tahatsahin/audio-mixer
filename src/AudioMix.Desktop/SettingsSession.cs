using System.IO;
using System.Windows.Threading;
using System.Text.Json;
using AudioMix.Application;

namespace AudioMix.Desktop;

internal sealed class SettingsSession(JsonDesktopSettings store, DesktopSettingsLoad loaded)
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(850) };
    private readonly SemaphoreSlim writer = new(1, 1);
    private long revision;
    private long savedRevision;

    public DesktopSettings Value { get; private set; } = loaded.Settings;
    public string ConfigurationPath => store.FilePath;
    public bool CanSave => loaded.CanSave;
    public string LogPath { get; } = Path.Combine(Path.GetDirectoryName(store.FilePath)!, "AudioMix.log");
    public string? Warning { get; private set; } = loaded.Warning;
    public IReadOnlyList<string> HotkeyWarnings { get; private set; } = [];
    public event Action? Changed;

    public void ReportHotkeyWarnings(IReadOnlyList<string> warnings)
    {
        if (HotkeyWarnings.SequenceEqual(warnings))
            return;

        HotkeyWarnings = warnings;
        if (warnings.Count > 0)
            Log(string.Join(" ", warnings));
        Changed?.Invoke();
    }

    public void Start()
    {
        timer.Tick += SaveTick;
        Log("AudioMix started.");
        if (Warning is not null)
            Log(Warning);
    }

    public void Change(Func<DesktopSettings, DesktopSettings> update) => Change(update, notify: true);

    public void UpdateWindow(WindowPlacement placement) =>
        Change(settings => settings with { Window = placement }, notify: false);

    private void Change(Func<DesktopSettings, DesktopSettings> update, bool notify)
    {
        var changed = update(Value);
        if (changed == Value)
            return;

        Value = changed;
        revision++;
        if (notify)
            Changed?.Invoke();
        timer.Stop();
        if (loaded.CanSave)
            timer.Start();
    }

    public void UpdateMixer(StoredMixer mixer)
    {
        var current = Value.Mixer;
        if (current.Balance == mixer.Balance && Equivalent(current.Applications, mixer.Applications) &&
            Equivalent(current.Categories, mixer.Categories))
            return;

        Change(settings => settings with { Mixer = mixer }, notify: false);
    }

    private static bool Equivalent<TKey>(Dictionary<TKey, StoredLevel> a, Dictionary<TKey, StoredLevel> b)
        where TKey : notnull =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && other == pair.Value);

    private async void SaveTick(object? sender, EventArgs e) => await FlushAsync();

    public async Task FlushAsync()
    {
        timer.Stop();
        if (!loaded.CanSave)
            return;

        await writer.WaitAsync();
        var previousWarning = Warning;
        try
        {
            if (savedRevision == revision)
                return;
            var saving = revision;
            await store.SaveAsync(Value);
            savedRevision = saving;
            Warning = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Warning = $"Settings could not be saved. {ex.Message}";
            Log(Warning);
        }
        finally
        {
            writer.Release();
            if (previousWarning != Warning)
                Changed?.Invoke();
        }
    }

    public void Log(string message)
    {
        var path = LogPath;
        _ = Task.Run(() =>
        {
            try
            {
                lock (LogLock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    if (File.Exists(path) && new FileInfo(path).Length >= 128 * 1024)
                        File.Move(path, path + ".previous", overwrite: true);
                    File.AppendAllText(path, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        });
    }

    private static readonly object LogLock = new();
}
