namespace AudioMix.Application;

public static class MixerHost
{
    // Keep the named object open while mixing. No thread owns the mutex, so
    // an async host may dispose it on another thread after restoring levels.
    public static Mutex? TryAcquire(string name = "AudioMix.LiveMixer")
    {
        var handle = new Mutex(initiallyOwned: false, name, out var created);
        if (created)
            return handle;

        handle.Dispose();
        return null;
    }
}
