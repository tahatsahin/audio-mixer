using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using AudioMix.Application;
using AudioMix.Core;
using AudioMix.Infrastructure.Windows;

var preferences = new JsonClassificationPreferences(JsonClassificationPreferences.DefaultPath);
var classification = new SessionClassification(preferences, [new SteamGameProvider(WindowsSteamInstallation.FindRoots)]);

if (args is not ["devices" or "list" or "watch" or "control" or "mix"] &&
    args is not ["classify" or "classify-path", _] &&
    args is not ["override", "set", _, _] &&
    args is not ["override", "remove", _])
{
    Console.Error.WriteLine("Usage: AudioMix.Diagnostics devices|list|watch|control|mix");
    Console.Error.WriteLine("       AudioMix.Diagnostics classify <executable>");
    Console.Error.WriteLine("       AudioMix.Diagnostics classify-path <absolute executable path>");
    Console.Error.WriteLine("       AudioMix.Diagnostics override set <executable> <Game|Chat|Media|System|Other>");
    Console.Error.WriteLine("       AudioMix.Diagnostics override remove <executable>");
    return 2;
}

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    if (args is ["classify", var executable])
    {
        var classifier = await classification.LoadClassifierAsync(cancellation.Token);
        Console.WriteLine(classifier.Classify(executable));
        return 0;
    }

    if (args is ["classify-path", var path])
    {
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Provide an absolute .exe path.");
            return 2;
        }
        var identity = ApplicationIdentityResolver.Resolve(0, executablePath: Path.GetFullPath(path));
        var classifier = await classification.LoadClassifierAsync(cancellation.Token);
        Console.WriteLine(DescribeClassification(identity, classifier.Explain(identity.ExecutableName, identity: identity)));
        return 0;
    }

    if (args is ["override", "set", var name, var categoryName])
    {
        if (!Enum.TryParse<ApplicationCategory>(categoryName, ignoreCase: true, out var category) ||
            !string.Equals(Enum.GetName(category), categoryName, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Choose Game, Chat, Media, System, or Other.");
            return 2;
        }
        await preferences.SetOverrideAsync(name, category, cancellation.Token);
        return 0;
    }

    if (args is ["override", "remove", var removedName])
    {
        await preferences.SetOverrideAsync(removedName, null, cancellation.Token);
        return 0;
    }

    using var mixerHost = args[0] == "mix" ? MixerHost.TryAcquire() : null;
    if (args[0] == "mix" && mixerHost is null)
    {
        Console.Error.WriteLine("AudioMix is already mixing in this Windows session.");
        return 1;
    }

    await using var engine = new WindowsAudioEngine();
    switch (args[0])
    {
        case "devices":
            var snapshot = await engine.GetSnapshotAsync();
            PrintDevices(snapshot);
            foreach (var error in snapshot.Errors)
                Console.Error.WriteLine(error);
            break;
        case "list":
            await PrintAsync(await engine.GetSnapshotAsync(), showClassificationDetails: true);
            break;
        case "watch":
            await WatchAsync(engine, cancellation.Token);
            break;
        case "control":
            await ControlAsync(engine, cancellation.Token);
            break;
        case "mix":
            await MixConsole.RunAsync(engine, classification, cancellation.Token);
            break;
    }
    return 0;
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    return 0;
}
catch (COMException ex)
{
    Console.Error.WriteLine($"Core Audio error 0x{ex.HResult:X8}: {ex.Message}");
    return 1;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
finally
{
    Console.CancelKeyPress -= cancel;
}

async Task WatchAsync(IAudioEngine engine, CancellationToken cancellation)
{
    var previous = await engine.GetSnapshotAsync();
    await PrintAsync(previous);
    while (await engine.Changes.WaitToReadAsync(cancellation))
    {
        engine.Changes.TryRead(out _);
        var current = await engine.GetSnapshotAsync();
        var before = previous.Sessions.Select(s => s.Key).ToHashSet();
        var after = current.Sessions.Select(s => s.Key).ToHashSet();
        foreach (var session in current.Sessions.Where(s => !before.Contains(s.Key)))
            Console.WriteLine($"Session added: {Describe(session)}");
        foreach (var session in previous.Sessions.Where(s => !after.Contains(s.Key)))
            Console.WriteLine($"Session removed: {Describe(session)}");
        Console.WriteLine($"--- {DateTimeOffset.Now:HH:mm:ss} ---");
        await PrintAsync(current);
        previous = current;
    }
}

async Task ControlAsync(IAudioEngine engine, CancellationToken cancellation)
{
    var snapshot = await engine.GetSnapshotAsync();
    await PrintAsync(snapshot);
    Console.WriteLine("Commands: list | volume <session-number> <0..1> | mute <session-number> on|off | quit");
    while (true)
    {
        Console.Write("> ");
        var line = await Console.In.ReadLineAsync(cancellation);
        if (line is null)
            return;
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words is ["quit"])
            return;
        if (words is ["list"])
        {
            snapshot = await engine.GetSnapshotAsync();
            await PrintAsync(snapshot);
            continue;
        }

        if (words is not [var command, var number, var value] ||
            !int.TryParse(number, out var index) || index < 1 || index > snapshot.Sessions.Count)
        {
            Console.WriteLine("Enter a command and a session number from the last list.");
            continue;
        }

        var key = snapshot.Sessions[index - 1].Key;
        try
        {
            if (command == "volume" &&
                float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume))
                await engine.SetVolumeAsync(key, new SessionVolume(volume));
            else if (command == "mute" && value is "on" or "off")
                await engine.SetMuteAsync(key, value == "on");
            else
            {
                Console.WriteLine("Use volume <session-number> <0..1> or mute <session-number> on|off.");
                continue;
            }

            snapshot = await engine.GetSnapshotAsync();
            await PrintAsync(snapshot);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or
            KeyNotFoundException or ArgumentOutOfRangeException)
        {
            Console.WriteLine(ex.Message);
        }
    }
}

static string Describe(PlaybackSession session)
{
    var executable = session.IsSystemSounds ? "System Sounds" : session.ExecutableName ?? "Unknown executable";
    var friendly = session.Identity?.DisplayName;
    var display = friendly is null || friendly.Equals(executable, StringComparison.OrdinalIgnoreCase)
        ? executable : $"{friendly} ({executable})";
    return $"{display} (PID {session.ProcessId}) [{session.Key.InstanceId}]";
}

static string DescribeClassification(ApplicationMetadata? identity, ClassificationDecision decision) =>
    $"category={decision.Category} reason={JsonSerializer.Serialize(decision.Reason)} " +
    $"name={JsonSerializer.Serialize(decision.DisplayName ?? identity?.DisplayName)} " +
    $"identity={JsonSerializer.Serialize(identity?.StableId)} path={JsonSerializer.Serialize(identity?.ExecutablePath)} " +
    $"provider={decision.Provider ?? "none"} appid={decision.ProviderApplicationId ?? "none"}";

async Task PrintAsync(AudioSnapshot snapshot, bool showClassificationDetails = false)
{
    IReadOnlyList<ClassifiedSession>? classifications = null;
    try
    {
        classifications = await classification.ClassifyAsync(snapshot.Sessions, cancellation.Token);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        Console.Error.WriteLine($"Classification preferences unavailable: {ex.Message}");
    }

    PrintDevices(snapshot);

    Console.WriteLine($"Sessions ({snapshot.Sessions.Count})");
    for (var index = 0; index < snapshot.Sessions.Count; index++)
    {
        var session = snapshot.Sessions[index];
        var category = classifications?[index].Category.ToString() ?? "Unavailable";
        Console.WriteLine(FormattableString.Invariant(
            $"  {index + 1}. {Describe(session)} category={category} {session.State} volume={session.Volume:0.######} mute={session.IsMuted} endpoint={session.Key.DeviceId}"));
        if (showClassificationDetails && classifications is not null)
            Console.WriteLine($"     {DescribeClassification(session.Identity, classifications[index].Decision)}");
    }

    foreach (var error in snapshot.Errors)
        Console.Error.WriteLine(error);
}

static void PrintDevices(AudioSnapshot snapshot)
{
    var activeCount = PlaybackEndpointChoices.Available(snapshot.Devices).Count();
    Console.WriteLine($"Playback inventory: {snapshot.Devices.Count} render endpoints, {activeCount} active choices (+ Follow Windows default)");
    foreach (var device in snapshot.Devices)
    {
        var roles = new List<string>();
        if (device.IsDefaultConsole) roles.Add("Console");
        if (device.IsDefault) roles.Add("Multimedia");
        if (device.IsDefaultCommunications) roles.Add("Communications");
        var master = device.MasterVolume is { } level ? $" master={level:P0}" : "";
        var mute = device.MasterMuted is { } muted ? $" masterMuted={muted}" : "";
        Console.WriteLine($"  {device.Name} | id={device.Id} flow=Render state={device.NativeState ?? "Unknown"} " +
            $"roles={(roles.Count == 0 ? "None" : string.Join(",", roles))} container={device.ContainerId?.ToString() ?? "Unavailable"}{master}{mute}");
    }
}
