namespace Anima.C2E.Presentation;

/// <summary>World::TaskMusic @0051F970 and the MusicManager's settings: which music track, mood and
/// threat it is told, its volume and master fade. App state, not saved; no audio here (the MusicManager itself is
/// <c>Anima.C2E.Presentation.MngManager</c>). Cut out of <see cref="C2EWorld"/>.</summary>
public sealed class MusicState(C2EWorld w)
{
    /// <summary>MusicManager::UpdateSettings @0052E660's targets, as last sent by <see cref="Update"/>.</summary>
    public float Mood, Threat;

    /// <summary>CAOS STRK latency track (@00462E60 → World::TriggerTrack @0051FE50): when the track differs from the
    /// MusicManager's current one, World+4 = latency and MusicManager+0x40 = 1, +0x44 = track. No CAOS reads it. The
    /// terrarium plays no music, so the requested track stands in for the current one. <see cref="Update"/> counts the
    /// latency down and picks the room's track when it is 0.</summary>
    public string Track = "";
    public int Latency;

    /// <summary>CAOS VOLM 2: MusicManager+0x54 (SetVolume @0052F890 stores it as is; ctor @0052D8E0: 1.0).</summary>
    public float Volume = 1f;
    /// <summary>MUTE 2: the music manager's master volume, moving 200 a tick like <see cref="SoundManager"/>'s.</summary>
    public int Master;

    /// <summary>World::TriggerTrack @0051FE50 (STRK).</summary>
    public void TriggerTrack(int latency, string track)
    {
        if (track != Track) { Latency = latency; Track = track; }
    }

    /// <summary>The music half of MuteSoundManagers' fade: <paramref name="muted"/> fades out, else in.</summary>
    internal void Fade(bool muted) => Master = Math.Clamp(Master + (muted ? -200 : 200), -10000, 0);

    /// <summary>World::TaskMusic @0051F970. TaskSwitcher @0051F630 runs it when tick % 20 == 19, after the messages,
    /// paused or not. approx: the App+0xA8 branch (MIDI from the view centre's room) is left out.</summary>
    internal void Update()
    {
        var (mood, threat, health) = w.MoodAndThreat();
        string track = "";
        // below 10 health (of 255) somewhere: the GAME var names a track, if a script made it a string
        if (health < 10 && Latency == 0)
        {
            var g = w.Settings!.Get("engine_near_death_track_name");
            if (g.Kind == ValueKind.String) { track = g.String; Latency = 15; }
        }
        if (Latency == 0)
        {
            // the selected creature's room (at its position, not its centre) while that point is on screen
            if (w.Cameras.Main is { } v && w.SelectedCreature != 0 && w.Get(w.SelectedCreature) is { Kind: Kind.Creature, Garbage: false } s
                && v.IsPointOnScreen((int)Math.Round(s.X), (int)Math.Round(s.Y)))
                track = RoomTrackAt(s.X, s.Y);
            if (track.Length == 0 && w.Cameras.Main is { } view) { var (x, y) = view.ViewCentre; track = RoomTrackAt(x, y); }
            if (track.Length == 0) track = w.MetaTrack.GetValueOrDefault(w.CurrentMetaroom, "");
        }
        else Latency--;
        if (track.Length != 0 && track != Track) { Track = track; Latency = 2; }
        Mood = Math.Clamp(mood, 0f, 1f);
        Threat = Math.Clamp(threat, 0f, 1f);
    }

    string RoomTrackAt(double x, double y) => w.Map.RoomAt(x, y) is Room r ? w.RoomTrack.GetValueOrDefault(r.MapId, "") : "";
}
