using System.Text.Json;
using System.Text.Json.Serialization;
using AudioMix.Core;

namespace AudioMix.Application;

public enum MixerExitBehavior { RemoveMixEffects, RestoreOriginal, LeaveOutput }
public enum TrayRightClickAction { QuickMixer, ContextMenu }

public sealed record StoredLevel(float Volume, bool Muted)
{
    internal MixControls ToControls() => new(new MixLevel(Volume), Muted);
    internal static StoredLevel FromControls(MixControls value) => new(value.Volume.Value, value.IsMuted);
}

public sealed record StoredMixer
{
    public float Balance { get; init; } = 0.5f;
    public Dictionary<string, StoredLevel> Applications { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<ApplicationCategory, StoredLevel> Categories { get; init; } = [];
}

public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);

public sealed record DesktopSettings
{
    public const int CurrentVersion = 1;
    public int Version { get; init; } = CurrentVersion;
    public bool StartWithWindows { get; init; }
    public bool StartMinimized { get; init; }
    public bool MinimizeToTray { get; init; }
    public bool CloseToTray { get; init; }
    public TrayRightClickAction TrayRightClick { get; init; }
    public bool ActivateExistingInstance { get; init; } = true;
    public bool ConfirmExit { get; init; }
    public MixerExitBehavior ExitBehavior { get; init; }
    public bool FollowDefault { get; init; } = true;
    public string? PreferredEndpointId { get; init; }
    public int MeterRate { get; init; } = 25;
    public bool Compact { get; init; }
    public bool ShowInactive { get; init; } = true;
    public bool ShowTechnicalDetails { get; init; }
    public WindowPlacement? Window { get; init; }
    public StoredMixer Mixer { get; init; } = new();
    public HotkeyPreferences Hotkeys { get; init; } = new();

    public DesktopSettings Validate()
    {
        var mixer = Mixer ?? new StoredMixer();
        static bool ValidVolume(float value) => float.IsFinite(value) && value is >= 0 and <= 1;
        static bool ValidLevel(StoredLevel? value) => value is not null && ValidVolume(value.Volume);
        var endpoint = string.IsNullOrWhiteSpace(PreferredEndpointId) ? null : PreferredEndpointId;
        var placement = Window;
        if (placement is not null &&
            (!double.IsFinite(placement.Left) || !double.IsFinite(placement.Top) ||
             !double.IsFinite(placement.Width) || !double.IsFinite(placement.Height) ||
             placement.Width is < 560 or > 10000 || placement.Height is < 300 or > 10000))
            placement = null;

        return this with
        {
            MeterRate = MeterRate is >= 5 and <= 30 ? MeterRate : 25,
            PreferredEndpointId = endpoint,
            FollowDefault = FollowDefault || endpoint is null,
            ExitBehavior = Enum.IsDefined(ExitBehavior) ? ExitBehavior : MixerExitBehavior.RemoveMixEffects,
            TrayRightClick = Enum.IsDefined(TrayRightClick) ? TrayRightClick : TrayRightClickAction.QuickMixer,
            Window = placement,
            Hotkeys = (Hotkeys ?? new HotkeyPreferences()).Validate(),
            Mixer = mixer with
            {
                Balance = ValidVolume(mixer.Balance) ? mixer.Balance : 0.5f,
                Applications = (mixer.Applications ?? []).Where(pair =>
                    MixApplicationId.IsPersistentKey(pair.Key) && ValidLevel(pair.Value)).ToDictionary(),
                Categories = (mixer.Categories ?? []).Where(pair =>
                    Enum.IsDefined(pair.Key) && ValidLevel(pair.Value)).ToDictionary()
            }
        };
    }
}

public sealed record DesktopSettingsLoad(DesktopSettings Settings, bool CanSave, string? Warning);

public sealed class JsonDesktopSettings(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioMix");
    public static string DefaultPath => Path.Combine(DirectoryPath, "settings.json");
    public string FilePath { get; } = Path.GetFullPath(path);

    public async Task<DesktopSettingsLoad> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, bufferSize: 4096, useAsync: true);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("Settings must be an object.");
            if (!document.RootElement.TryGetProperty(nameof(DesktopSettings.Version), out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number < 1)
                throw new JsonException("Settings version is invalid.");
            if (number > DesktopSettings.CurrentVersion)
                return new(new(), false, "Settings were created by a newer AudioMix version. The file is preserved.");
            var settings = document.RootElement.Deserialize<DesktopSettings>(Options)
                ?? throw new JsonException("Settings are missing.");
            return new(settings.Validate(), true, null);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(new(), true, null);
        }
        catch (JsonException)
        {
            var backup = FilePath + ".corrupt-" + Guid.NewGuid().ToString("N");
            try
            {
                File.Move(FilePath, backup);
                return new(new(), true, $"Invalid settings were preserved at {backup}. Defaults are in use.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new(new(), false, $"Invalid settings could not be backed up. Defaults are in use. {ex.Message}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(new(), false, $"Settings could not be read. Defaults are in use. {ex.Message}");
        }
    }

    public async Task SaveAsync(DesktopSettings settings, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        using var writeLock = new FileStream(FilePath + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            await using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, bufferSize: 4096, useAsync: true);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(nameof(DesktopSettings.Version), out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) ||
                number != DesktopSettings.CurrentVersion)
                throw new JsonException("The existing settings version is unsupported. The file was preserved.");
        }
        catch (FileNotFoundException) { }

        await AtomicJson.WriteAsync(FilePath, settings.Validate() with { Version = DesktopSettings.CurrentVersion },
            Options, cancellationToken).ConfigureAwait(false);
    }
}
