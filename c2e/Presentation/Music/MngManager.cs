using System;
using System.Collections.Generic;

namespace Anima.C2E.Presentation{
    /// <summary>
    /// MusicManager state machine (0052D630). Requests (play, pause,
    /// begin/interrupt track, fade) are applied at the next <see cref="Update"/>, as the engine does (+0x3c/+0x40).
    /// A track name is "file\track", or a bare "track" in the default MNG. "Silence" does nothing: Activate* turns it
    /// into a fade request (+0x40 = 3), which Update then clears with the request it just ran (0052E6E0).
    /// </summary>
    public sealed class MngManager
    {
        readonly Func<string, MngFile> loader;
        readonly string defaultMng;
        MngFile? file; string fileName = "";
        int pendingPlay;                 // +0x3c: 1 play, 2 pause
        int pendingTrack; string pendingName = "";   // +0x40: 1 begin, 2 interrupt, 3 fade; +0x48
        string? queued;       // +0x98 with no player: a track of the loaded file, not begun (behind a fade, or paused)
        string desired = "";  // +0x78: "file\track" of another MNG, waiting to be loaded
        readonly Dictionary<string, double> vars = new Dictionary<string, double>(StringComparer.Ordinal);

        public bool Playing;
        /// <summary>At most one of the two is set: the next track begins once the fading one has stopped.</summary>
        public MngPlayer? Current, Fading;
        /// <summary>The loaded MNG file (+0x88).</summary>
        public string FileName => fileName;
        /// <summary>The "file\track" that is current or about to be, empty for silence.</summary>
        public string CurrentName
        {
            get
            {
                if (desired.Length != 0) return desired;
                var t = Current?.TrackName ?? queued;
                return t == null ? "" : fileName + "\\" + t;
            }
        }
        /// <summary>Sound starts not yet taken by the host, which clears it (time is that track's own clock).</summary>
        public readonly List<MngPlay> Plays = new List<MngPlay>();

        /// <param name="loader">file name (no path) -> parsed MNG</param>
        /// <param name="defaultMng">App::GetDefaultMNG</param>
        public MngManager(Func<string, MngFile> loader, string defaultMng)
        {
            this.loader = loader; this.defaultMng = defaultMng;
        }

        public void RequestPlay() => pendingPlay = 1;
        public void RequestPause() => pendingPlay = 2;
        public void RequestBeginTrack(string name) { pendingTrack = 1; pendingName = name; }
        public void RequestInterruptTrack(string name) { pendingTrack = 2; pendingName = name; }
        public void RequestFade() { pendingTrack = 3; pendingName = ""; }

        float moodTarget, threatTarget, mood, threat;   // +0x5c/+0x64 targets, +0x58/+0x60 smoothed
        /// <summary>The smoothed Mood/Threat the scripts read (GetVariable 0052EC70: "Mood" +0x58, "Threat" +0x60).</summary>
        public float Mood => mood; public float Threat => threat;

        /// <summary>MusicManager::UpdateSettings (0052E660): targets clamped to 0..1; Update approaches them.</summary>
        public void UpdateSettings(double moodIn, double threatIn)
        {
            moodTarget = (float)Math.Min(1, Math.Max(0, moodIn)); threatTarget = (float)Math.Min(1, Math.Max(0, threatIn));
        }

        /// <summary>World::TriggerTrack (0051FE50): begin the track only when its name differs from the current one.</summary>
        public void TriggerTrack(string name)
        {
            if (CurrentName != name) RequestBeginTrack(name);
        }

        // MusicManager::Approach 0052E600: the target when within `rate`, else one step of `rate` toward it
        static float Approach(float v, float target, float rate) =>
            Math.Abs(target - v) <= rate ? target : target > v ? v + rate : v - rate;

        /// <summary>Faculty inputs (mood/threat): set on the file's variables and the running tracks.</summary>
        public void SetVar(string name, double v)
        {
            vars[name] = v; Current?.SetManagerVar(name, v); Fading?.SetManagerVar(name, v);
        }

        void Begin(string track)
        {
            queued = null;
            if (file!.Track(track) == null) { Current = null; return; }
            Current = new MngPlayer(file, track);
            foreach (var kv in vars) Current.SetManagerVar(kv.Key, kv.Value);
        }

        void BeginDesired()
        {
            Split(desired, defaultMng, out var f, out var t);
            desired = "";
            if (file == null || !f.Equals(fileName, StringComparison.OrdinalIgnoreCase)) { file = loader(f); fileName = f; }
            Begin(t);
        }

        void FadeCurrent(double? time)
        {
            Fading = Current; Current = null;
            Fading?.BeginFadingOut(time);
        }

        static void Split(string name, string dflt, out string file, out string track)
        {
            int i = name.IndexOf('\\');
            if (i < 0) { file = dflt; track = name; } else { file = name.Substring(0, i); track = name.Substring(i + 1); }
        }

        /// <summary>ActivateBeginTrack 0052ED10 (1), ActivateInteruptTrack 0052F2B0 (2: the old track fades in 1 s),
        /// ActivateFade 0052F850 (3).</summary>
        void ApplyTrack(int kind, string name)
        {
            if (kind == 3)
            {
                if (!Playing) return;
                if (Fading == null) FadeCurrent(null);
                Current = null; queued = null;
                return;
            }
            if (name == "Silence") return;
            double? time = kind == 2 ? 1.0 : (double?)null;
            Split(name, defaultMng, out var f, out var t);
            if (!f.Equals(fileName, StringComparison.OrdinalIgnoreCase))   // another MNG
            {
                desired = name;
                if (!Playing || Fading != null) return;
                if (Current != null) FadeCurrent(time); else BeginDesired();
                return;
            }
            if (!Playing) { queued = file!.Track(t) == null ? null : t; return; }
            if (file!.Track(t) == null) return;
            if (Fading != null)
            {
                if (Fading.TrackName == t) { Fading = null; Begin(t); }   // asked back while fading: restart it
                else queued = t;
            }
            else if (Current == null) Begin(t);
            else if (Current.TrackName != t) { FadeCurrent(time); queued = t; }
        }

        void FlushPlays()
        {
            var p = Current ?? Fading;
            if (p != null) { Plays.AddRange(p.Plays); p.Plays.Clear(); }
        }

        /// <summary>MusicManager::Update (0052E6E0): apply requests, then step the tracks by 0.05 s while playing.
        /// ActivatePlay 0052EBF0 starts the current track again; ActivatePause 0052EC30 keeps it and drops the fading one.</summary>
        public void Update()
        {
            if (pendingPlay == 1 && !Playing) { Playing = true; if (queued != null) Begin(queued); }
            else if (pendingPlay == 2 && Playing)
            {
                Playing = false;
                queued = Current?.TrackName ?? queued; Current = null; Fading = null;
            }
            pendingPlay = 0;
            if (pendingTrack != 0) { var k = pendingTrack; pendingTrack = 0; ApplyTrack(k, pendingName); }
            if (!Playing) return;
            mood = Approach(mood, moodTarget, 0.05f); threat = Approach(threat, threatTarget, 0.1f);
            SetVar("Mood", mood); SetVar("Threat", threat);
            if (Fading == null)
            {
                if (desired.Length != 0) BeginDesired();
                Current?.Update();
                FlushPlays();
                return;
            }
            Fading.Update();
            FlushPlays();
            if (Fading.State != 3) return;
            Fading = null;
            if (desired.Length != 0) BeginDesired();
            else if (queued != null) Begin(queued);
        }
    }
}
