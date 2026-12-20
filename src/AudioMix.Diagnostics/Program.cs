using System.Globalization;
using System.Runtime.InteropServices;
using AudioMix.Application;
using AudioMix.Infrastructure.Windows;

if (args.Length != 1 || args[0] is not ("list" or "watch" or "control"))
{
    Console.Error.WriteLine("Usage: AudioMix.Diagnostics list|watch|control");
    return 2;
}

await using var engine = new WindowsAudioEngine();
using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    switch (args[0])
    {
        case "list":
            Print(await engine.GetSnapshotAsync());
            break;
        case "watch":
            await WatchAsync(engine, cancellation.Token);
            break;
        case "control":
            await ControlAsync(engine, cancellation.Token);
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
finally
{
    Console.CancelKeyPress -= cancel;
}

static async Task WatchAsync(IAudioEngine engine, CancellationToken cancellation)
{
    var previous = await engine.GetSnapshotAsync();
    Print(previous);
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
        Print(current);
        previous = current;
    }
}

static async Task ControlAsync(IAudioEngine engine, CancellationToken cancellation)
{
    var snapshot = await engine.GetSnapshotAsync();
    Print(snapshot);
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
            Print(snapshot);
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
            Print(snapshot);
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
    return $"{executable} (PID {session.ProcessId}) [{session.Key.InstanceId}]";
}

static void Print(AudioSnapshot snapshot)
{
    Console.WriteLine($"Playback devices ({snapshot.Devices.Count})");
    foreach (var device in snapshot.Devices)
    {
        var marker = device.IsDefault ? " [default multimedia]" : "";
        Console.WriteLine($"  {device.Name}{marker} [{device.Id}]");
    }

    Console.WriteLine($"Sessions ({snapshot.Sessions.Count})");
    for (var index = 0; index < snapshot.Sessions.Count; index++)
    {
        var session = snapshot.Sessions[index];
        Console.WriteLine(FormattableString.Invariant(
            $"  {index + 1}. {Describe(session)} {session.State} volume={session.Volume:0.######} mute={session.IsMuted} endpoint={session.Key.DeviceId}"));
    }

    foreach (var error in snapshot.Errors)
        Console.Error.WriteLine(error);
}
