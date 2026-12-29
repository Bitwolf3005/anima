
namespace Anima.C2E.Presentation;

/// <summary>The engine's SoundManager (Soundlib.obj) over a <see cref="Mixer"/>: 32 channels, the delayed queue,
/// fades and the master volume ramp. Presentation only: nothing here changes the world. A sound is the first four
/// characters of its name + ".wav" (EnsureInCache @00534AD0). No instance = no sound (theSoundManager 0). Not thread
/// safe: the world thread. <c>soundPath</c> finds a .wav (GameFiles.SoundPath: auxiliary folders, then the main one).</summary>
public sealed class SoundManager(Func<string, string?> soundPath, Mixer mixer)
{
    struct Slot
    {
        public Voice? Voice;
        public int Volume, Pan, Fade;      // +0x54, the pan, +0x4C
        public bool Held;                  // +0x48: a controlled sound, its agent frees it
    }

    readonly Slot[] slots = new Slot[32];
    readonly List<(string Name, int Delay, int Volume, int Pan)> queue = new();
    readonly Dictionary<string, Sample?> cache = new(StringComparer.OrdinalIgnoreCase);
    int master;                            // +0x360, moves 200 an update towards the target +0x35C (VOLM 0)

    Sample? Load(string name)
    {
        string key = name.Length > 4 ? name[..4] : name;
        if (cache.TryGetValue(key, out var s)) return s;
        string? path = soundPath(key + ".wav");
        return cache[key] = path != null ? Sample.FromWav(File.ReadAllBytes(path)) : null;
    }

    int Total(int volume) => Math.Max(-10000, volume + master);

    /// <summary>PlayCachedSound @00533FF0: the first free channel, else -1 (the sound is dropped).</summary>
    int Start(string name, int volume, int pan, bool loop)
    {
        if (Load(name) is not { } s) return -1;
        for (int i = 0; i < slots.Length; i++)
            if (slots[i].Voice == null)
            {
                slots[i] = new Slot { Voice = mixer.Play(s, Total(volume), pan, loop), Volume = volume, Pan = pan };
                return i;
            }
        return -1;
    }

    void Stop(int i)
    {
        if (slots[i].Voice is { } v) mixer.Stop(v);
        slots[i] = default;
    }

    /// <summary>PlaySoundEffect @00534C40: now, or after <paramref name="delay"/> updates.</summary>
    public void PlayEffect(string name, int delay, int volume, int pan)
    {
        if (delay == 0) Start(name, volume, pan, false);
        else if (Load(name) != null) queue.Add((name, delay, volume, pan));
    }

    /// <summary>StartControlledSound @00534EA0: the channel, or -1.</summary>
    public int StartControlled(string name, int volume, int pan, bool loop)
    {
        int i = Start(name, volume, pan, loop);
        if (i >= 0) slots[i].Held = true;
        return i;
    }

    public void UpdateControlled(int i, int volume, int pan)
    {
        slots[i].Volume = volume;
        slots[i].Pan = pan;
        slots[i].Voice?.Set(Total(volume), pan);
    }

    public bool Finished(int i) => slots[i].Voice is not { Done: false };

    /// <summary>StopControlledSound @00534FD0: at once, or a fifteenth of the way to -5000 each update until
    /// below -9999.</summary>
    public void StopControlled(int i, bool fade)
    {
        slots[i].Held = false;
        if (fade && (slots[i].Fade = (-5000 - slots[i].Volume) / 15) < 0) return;
        Stop(i);
    }

    /// <summary>SoundManager::Update @00534260, once a world tick (not while the world is paused).</summary>
    public void Update(int target)
    {
        for (int k = 0; k < queue.Count; k++)
        {
            var q = queue[k];
            if (q.Delay < 1) { Start(q.Name, q.Volume, q.Pan, false); queue.RemoveAt(k--); }
            else queue[k] = q with { Delay = q.Delay - 1 };
        }
        master = master < target ? Math.Min(target, master + 200) : Math.Max(target, master - 200);
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].Voice is not { } v) continue;
            if (v.Done) { if (!slots[i].Held) Stop(i); continue; }
            if (slots[i].Fade != 0)
            {
                slots[i].Volume += slots[i].Fade;
                if (slots[i].Volume + master < -9999) { Stop(i); continue; }
            }
            v.Set(Total(slots[i].Volume), slots[i].Pan);
        }
    }

    public void StopAll()
    {
        for (int i = 0; i < slots.Length; i++) Stop(i);
        queue.Clear();
    }
}
