using Anima.Engine;

namespace Anima.C2E.Presentation;

/// <summary>The host's music:a <see cref="MngManager"/> fed from the world's TaskMusic results and stepped
/// 20 times a second of wall time, whatever the world speed (the engine steps it once a tick, paused or not). Its sound
/// starts are collected by <see cref="Take"/>; the host plays the waves. Presentation only: nothing here reaches the
/// world.</summary>
sealed class MusicHost
{
    readonly string[] dirs;
    readonly string defaultMng;
    readonly Dictionary<string, MngFile> files = new(StringComparer.OrdinalIgnoreCase);
    MngManager manager = null!;
    MngPlayer? player;
    int playerNo;
    string sent = "";
    readonly List<(int Wave, double Delay, double Volume, double Pan)> plays = new();

    public MusicHost(string game)
    {
        dirs = new[] { InstallDirs.For(GameInstall.InstallDir(game))[InstallDirs.Sounds], Path.Combine(game, "Sounds") };
        defaultMng = GameInstall.UserSettings(GameInstall.InstallDir(game)).Get("Default Munge") ?? "Music.mng";   // App::GetDefaultMNG
        Reset();
    }

    /// <summary>A new world: silence, then the play request App::SetUpSound makes (nothing else writes it).</summary>
    public void Reset()
    {
        manager = new MngManager(Load, defaultMng);
        manager.RequestPlay();
        player = null; sent = ""; plays.Clear();
    }

    /// <summary>A missing or unreadable file is an empty one: its tracks are not found.</summary>
    MngFile Load(string name)
    {
        lock (files)
        {
            if (files.TryGetValue(name, out var f)) return f;
            f = new MngFile();
            if (Path.GetFileName(name) == name && dirs.Select(d => FileCase.File(d, name)).FirstOrDefault(p => p != null) is string path)
                try { f = MngFile.Load(path); }
                catch (Exception e) { Console.WriteLine($"music: {path}: {e.Message}"); }
            return files[name] = f;
        }
    }

    public void Step(string track, float mood, float threat)
    {
        manager.UpdateSettings(mood, threat);
        if (track.Length != 0 && track != sent) { sent = track; manager.TriggerTrack(track); }
        manager.Update();
        var p = manager.Current ?? manager.Fading;
        if (p != player) { player = p; playerNo++; plays.Clear(); }
        if (p != null)
            foreach (var s in manager.Plays)
                if (!s.Loop) plays.Add((Wave(s.Wave), Math.Round(s.Time - p.Clock, 3), s.Volume, s.Pan));
        manager.Plays.Clear();
    }

    int Wave(string name) =>
        files[manager.FileName].WaveNames.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What to play now: the track (its number changes with it: the player then drops every sound), its fade,
    /// the running loops (layer, wave, volume, pan) and the new sounds since the last call.</summary>
    public (int Track, MngFile File, double Fade, (string Layer, int Wave, double Volume, double Pan)[] Loops,
            (int Wave, double Delay, double Volume, double Pan)[] Plays) Take()
    {
        var batch = plays.ToArray();
        plays.Clear();
        return (playerNo, Load(manager.FileName), player?.FadeScale ?? 0,
                player?.Loops.Select(l => (l.Layer, Wave(l.Wave), l.Volume, l.Pan)).ToArray() ?? new (string, int, double, double)[0],
                batch);
    }
}
