using AudioMix.Application;
using Xunit;

namespace AudioMix.Tests;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("alt + control + g", "Ctrl+Alt+G")]
    [InlineData("Ctrl+Shift+PageUp", "Ctrl+Shift+PageUp")]
    [InlineData("Alt+F11", "Alt+F11")]
    [InlineData("Ctrl+Left", "Ctrl+Left")]
    public void NormalizesShortcutText(string text, string expected)
    {
        Assert.True(HotkeyChord.TryParse(text, out var chord));
        Assert.Equal(expected, chord.ToString());
    }

    [Theory]
    [InlineData("Win+G")]
    [InlineData("Ctrl+Ctrl+G")]
    [InlineData("Shift+G")]
    [InlineData("Ctrl+F12")]
    [InlineData("Ctrl++A")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Banana")]
    public void RejectsUnsupportedOrAmbiguousChords(string text) =>
        Assert.False(HotkeyChord.TryParse(text, out _));

    [Fact]
    public void InvalidSavedValuesAndDuplicateChordsAreMadeSafe()
    {
        var settings = new HotkeyPreferences
        {
            BalanceStepPercent = 0,
            Bindings = new()
            {
                [HotkeyAction.IncreaseGame] = "ctrl+g",
                [HotkeyAction.IncreaseChat] = "CONTROL+G",
                [HotkeyAction.ResetChatMix] = "Win+A",
                [(HotkeyAction)999] = "Alt+G"
            }
        }.Validate();

        Assert.Equal(5, settings.BalanceStepPercent);
        Assert.Equal("Ctrl+G", settings.Bindings[HotkeyAction.IncreaseGame]);
        Assert.Single(settings.Bindings);
    }

    [Theory]
    [InlineData(50, 7, true, 57)]
    [InlineData(50, 7, false, 43)]
    [InlineData(97, 7, true, 100)]
    [InlineData(3, 7, false, 0)]
    public void BalanceStepMovesAndClamps(int position, int step, bool favorGame, int expected) =>
        Assert.Equal(expected, HotkeyPreferences.NudgeBalance(position, step, favorGame));

    [Fact]
    public void RefreshReleasesChangedShortcutsBeforeRebindingASwap()
    {
        var native = new Dictionary<HotkeyAction, HotkeyChord>();
        var removed = new List<HotkeyAction>();
        using var registrations = new HotkeyRegistrations((action, chord) =>
        {
            if (native.ContainsValue(chord))
                return "In use";
            native.Add(action, chord);
            return null;
        }, action => { removed.Add(action); native.Remove(action); });

        Assert.Empty(registrations.Apply(Shortcuts("Ctrl+G", "Ctrl+H")));
        Assert.Empty(registrations.Apply(Shortcuts("Ctrl+H", "Ctrl+G")));
        Assert.Equal(2, removed.Count);
        Assert.True(registrations.Matches(HotkeyAction.IncreaseGame, Parse("Ctrl+H")));
        Assert.False(registrations.Matches(HotkeyAction.IncreaseGame, Parse("Ctrl+G")));

        registrations.Dispose();
        Assert.Empty(native);
    }

    [Fact]
    public void ReportsExternalConflictAndRetriesWithoutRebindingAnUnchangedShortcut()
    {
        var calls = new List<HotkeyAction>();
        var inUse = true;
        using var registrations = new HotkeyRegistrations((action, _) =>
        {
            calls.Add(action);
            return inUse && action == HotkeyAction.IncreaseGame ? "Already in use" : null;
        }, _ => { });

        var settings = Shortcuts("Ctrl+G", "Ctrl+H");
        Assert.Contains("Already in use", Assert.Single(registrations.Apply(settings)));
        Assert.False(registrations.Matches(HotkeyAction.IncreaseGame, Parse("Ctrl+G")));
        Assert.True(registrations.Matches(HotkeyAction.IncreaseChat, Parse("Ctrl+H")));

        inUse = false;
        Assert.Empty(registrations.Apply(settings));
        Assert.Equal([HotkeyAction.IncreaseGame, HotkeyAction.IncreaseChat, HotkeyAction.IncreaseGame], calls);
        Assert.True(registrations.Matches(HotkeyAction.IncreaseGame, Parse("Ctrl+G")));
    }

    private static HotkeyPreferences Shortcuts(string game, string chat) => new()
    {
        Bindings = new() { [HotkeyAction.IncreaseGame] = game, [HotkeyAction.IncreaseChat] = chat }
    };

    private static HotkeyChord Parse(string text)
    {
        Assert.True(HotkeyChord.TryParse(text, out var chord));
        return chord;
    }
}
