using System.Globalization;

namespace AudioMix.Application;

public enum HotkeyAction
{
    IncreaseGame,
    IncreaseChat,
    ResetChatMix,
    ToggleGameMute,
    ToggleChatMute,
    IncreaseMaster,
    DecreaseMaster,
    ToggleWindow
}

[Flags]
public enum HotkeyModifiers : uint { None = 0, Alt = 1, Control = 2, Shift = 4 }

public readonly record struct HotkeyChord(HotkeyModifiers Modifiers, uint VirtualKey)
{
    private static readonly Dictionary<string, uint> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23,
        ["Home"] = 0x24, ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27,
        ["Down"] = 0x28, ["Insert"] = 0x2d, ["Delete"] = 0x2e
    };

    public static bool TryParse(string text, out HotkeyChord chord)
    {
        chord = default;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
            return false;

        var modifiers = HotkeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            var modifier = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "ALT" => HotkeyModifiers.Alt,
                "SHIFT" => HotkeyModifiers.Shift,
                _ => HotkeyModifiers.None
            };
            if (modifier == HotkeyModifiers.None || (modifiers & modifier) != 0)
                return false;
            modifiers |= modifier;
        }

        if ((modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt)) == 0)
            return false;

        var key = parts[^1].ToUpperInvariant();
        uint vk;
        if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9'))
            vk = key[0];
        else if (key.StartsWith('F') && int.TryParse(key.AsSpan(1), NumberStyles.None,
                     CultureInfo.InvariantCulture, out var function) && function is >= 1 and <= 11)
            vk = (uint)(0x6f + function);
        else if (!NamedKeys.TryGetValue(key, out vk))
            return false;

        chord = new(modifiers, vk);
        return true;
    }

    public override string ToString()
    {
        var virtualKey = VirtualKey;
        var key = virtualKey switch
        {
            >= 0x70 and <= 0x7a => $"F{VirtualKey - 0x6f}",
            >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)VirtualKey).ToString(),
            _ => NamedKeys.FirstOrDefault(pair => pair.Value == virtualKey).Key
        };
        return ((Modifiers & HotkeyModifiers.Control) != 0 ? "Ctrl+" : "") +
            ((Modifiers & HotkeyModifiers.Alt) != 0 ? "Alt+" : "") +
            ((Modifiers & HotkeyModifiers.Shift) != 0 ? "Shift+" : "") + key;
    }
}

public sealed record HotkeyPreferences
{
    public int BalanceStepPercent { get; init; } = 5;
    public bool ShowChatMixFeedback { get; init; }
    public Dictionary<HotkeyAction, string> Bindings { get; init; } = [];

    public HotkeyPreferences Validate()
    {
        var bindings = new Dictionary<HotkeyAction, string>();
        var used = new HashSet<HotkeyChord>();
        foreach (var (action, text) in (Bindings ?? []).OrderBy(pair => pair.Key))
        {
            if (Enum.IsDefined(action) && text is not null && HotkeyChord.TryParse(text, out var chord) && used.Add(chord))
                bindings.Add(action, chord.ToString());
        }
        return this with
        {
            Bindings = bindings,
            BalanceStepPercent = BalanceStepPercent is >= 1 and <= 50 ? BalanceStepPercent : 5
        };
    }

    public static int NudgeBalance(int percent, int step, bool favorGame) =>
        Math.Clamp(percent + (favorGame ? step : -step), 0, 100);

    public static string ActionName(HotkeyAction action) => action switch
    {
        HotkeyAction.IncreaseGame => "Increase Game balance",
        HotkeyAction.IncreaseChat => "Increase Chat balance",
        HotkeyAction.ResetChatMix => "Reset ChatMix",
        HotkeyAction.ToggleGameMute => "Toggle Game mute",
        HotkeyAction.ToggleChatMute => "Toggle Chat mute",
        HotkeyAction.IncreaseMaster => "Increase master volume",
        HotkeyAction.DecreaseMaster => "Decrease master volume",
        HotkeyAction.ToggleWindow => "Show or hide AudioMix",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
}

// The native adapter owns the window and calls this on its dispatcher.
public sealed class HotkeyRegistrations(Func<HotkeyAction, HotkeyChord, string?> register,
    Action<HotkeyAction> unregister) : IDisposable
{
    private readonly Dictionary<HotkeyAction, HotkeyChord> active = [];

    public IReadOnlyList<string> Apply(HotkeyPreferences settings)
    {
        var desired = new Dictionary<HotkeyAction, HotkeyChord>();
        foreach (var (action, text) in settings.Validate().Bindings)
        {
            if (HotkeyChord.TryParse(text, out var chord))
                desired.Add(action, chord);
        }

        // Release changed IDs first so two existing actions can swap their keys.
        foreach (var (action, chord) in active.ToArray())
        {
            if (desired.TryGetValue(action, out var next) && next == chord)
                continue;
            unregister(action);
            active.Remove(action);
        }

        var errors = new List<string>();
        foreach (var (action, chord) in desired)
        {
            if (active.ContainsKey(action))
                continue;
            if (register(action, chord) is { } error)
                errors.Add($"{HotkeyPreferences.ActionName(action)} ({chord}): {error}");
            else
                active.Add(action, chord);
        }
        return errors;
    }

    public bool Matches(HotkeyAction action, HotkeyChord chord) =>
        active.TryGetValue(action, out var registered) && registered == chord;

    public void Dispose()
    {
        foreach (var action in active.Keys)
            unregister(action);
        active.Clear();
    }
}
