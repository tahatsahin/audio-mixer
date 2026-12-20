using System.Globalization;
using AudioMix.Application;
using AudioMix.Core;

internal static class MixConsole
{
    public static async Task RunAsync(IAudioEngine engine, SessionClassification classification,
        CancellationToken cancellationToken)
    {
        using var mixer = new AudioMixer(engine, classification);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var monitor = mixer.RunAsync(stop.Token);
        var commands = ReadCommandsAsync(mixer, stop.Token);
        try
        {
            await await Task.WhenAny(monitor, commands);
        }
        finally
        {
            stop.Cancel();
            try
            {
                await Task.WhenAll(monitor, commands);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
            }
            finally
            {
                await mixer.RestoreApplicationLevelsAsync();
            }
        }
    }

    private static async Task ReadCommandsAsync(AudioMixer mixer, CancellationToken cancellationToken)
    {
        var snapshot = await mixer.RefreshAsync(cancellationToken);
        Print(snapshot);
        Console.WriteLine("list | app <row> <volume> | app-mute <row> on|off | category <name> <volume>");
        Console.WriteLine("category-mute <name> on|off | balance <0..1> | quit");
        while (true)
        {
            Console.Write("mix> ");
            var line = await Task.Run(Console.ReadLine, cancellationToken).WaitAsync(cancellationToken);
            if (line is null)
                return;
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            try
            {
                switch (words)
                {
                    case ["quit"]:
                        return;
                    case ["list"]:
                        snapshot = await mixer.RefreshAsync(cancellationToken);
                        break;
                    case ["balance", var value]:
                        snapshot = await mixer.SetBalanceAsync(ParseLevel(value), cancellationToken);
                        break;
                    case ["app", var row, var value]:
                        snapshot = await mixer.SetApplicationAsync(FindApplication(snapshot, row),
                            volume: ParseLevel(value), cancellationToken: cancellationToken);
                        break;
                    case ["app-mute", var row, var value]:
                        snapshot = await mixer.SetApplicationAsync(FindApplication(snapshot, row),
                            muted: ParseMute(value), cancellationToken: cancellationToken);
                        break;
                    case ["category", var name, var value]:
                        snapshot = await mixer.SetCategoryAsync(ParseCategory(name),
                            volume: ParseLevel(value), cancellationToken: cancellationToken);
                        break;
                    case ["category-mute", var name, var value]:
                        snapshot = await mixer.SetCategoryAsync(ParseCategory(name),
                            muted: ParseMute(value), cancellationToken: cancellationToken);
                        break;
                    default:
                        Console.WriteLine("Unknown mix command.");
                        continue;
                }
                Print(snapshot);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or KeyNotFoundException)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }

    private static MixApplicationId FindApplication(MixSnapshot snapshot, string row)
    {
        if (!int.TryParse(row, out var index) || index < 1 || index > snapshot.Sessions.Count)
            throw new ArgumentException("Choose a session row from the last list.");
        return snapshot.Sessions[index - 1].ApplicationId;
    }

    private static MixLevel ParseLevel(string value) =>
        new(float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture));

    private static bool ParseMute(string value) => value switch
    {
        "on" => true,
        "off" => false,
        _ => throw new ArgumentException("Use on or off.")
    };

    private static ApplicationCategory ParseCategory(string name)
    {
        if (Enum.TryParse<ApplicationCategory>(name, ignoreCase: true, out var category) &&
            string.Equals(Enum.GetName(category), name, StringComparison.OrdinalIgnoreCase))
            return category;
        throw new ArgumentException("Choose Game, Chat, Media, System, or Other.");
    }

    private static void Print(MixSnapshot snapshot)
    {
        foreach (var error in snapshot.Errors)
            Console.Error.WriteLine(error);

        Console.WriteLine(FormattableString.Invariant($"Balance {snapshot.Balance.Value:0.######}"));
        for (var index = 0; index < snapshot.Sessions.Count; index++)
        {
            var item = snapshot.Sessions[index];
            var name = item.Session.IsSystemSounds ? "System Sounds" : item.Session.ExecutableName ?? "Unknown";
            Console.WriteLine(FormattableString.Invariant(
                $"  {index + 1}. {name} [{item.Session.Key.InstanceId}] {item.Category} base={item.Application.Volume.Value:0.######} categoryVolume={item.CategoryControls.Volume.Value:0.######} effective={item.Effective.Volume.Value:0.######} appMute={item.Application.IsMuted} categoryMute={item.CategoryControls.IsMuted} effectiveMute={item.Effective.IsMuted}"));
        }
    }
}
