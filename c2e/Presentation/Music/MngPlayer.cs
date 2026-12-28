using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Presentation{
    /// <summary>
    /// Interpreter for one track: aleotoric and loop layers, effects, fades (MusicTrack/MusicLayer).
    /// Time advances in 0.05 s steps (the manager's clock step per Update, 005ae844). Output is a list of <see cref="MngPlay"/>.
    /// </summary>
    public sealed class MngPlayer
    {
        public const double Step = 0.05;
        readonly MngFile file; readonly MngNode track; readonly Func<double> rand01;
        readonly Dictionary<string, double> manager = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly Dictionary<string, double> trackVars = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly List<Layer> layers = new List<Layer>();
        readonly List<MngPlay> queued = new List<MngPlay>();
        public readonly List<MngPlay> Plays = new List<MngPlay>();
        public double Clock;
        double fadeIn = 2, fadeOut = 2, beatLength;   // MusicTrack constructor defaults (+0x54, +0x58 = 2.0; +0x68 = 0)
        /// <summary>MusicTrack state +0x5c: 0 fading in, 1 playing, 2 fading out, 3 stopped.</summary>
        public int State;
        double fadeEnd, fadeDur;
        public string TrackName => track.ArgName(0);

        sealed class Layer
        {
            public MngNode Node = null!; public string Name = "", Kind = "";
            public Dictionary<string, double> Vars = new Dictionary<string, double>(StringComparer.Ordinal);
            public double Next; public MngNode? Last; public bool Started;
        }

        /// <param name="f">Parsed MNG file.</param>
        /// <param name="trackName">Track to play.</param>
        /// <param name="rand01">uniform [0,1) source; default a fixed-seed System.Random (the engine uses C rand()/32768)</param>
        public MngPlayer(MngFile f, string trackName, Func<double>? rand01 = null)
        {
            file = f; track = f.Track(trackName) ?? throw new ArgumentException("no track " + trackName);
            this.rand01 = rand01 ?? new Random(1).NextDouble;
            foreach (var n in f.Items) if (n.Name == "Variable") manager[n.ArgName(0)] = n.ArgNum(1);
            foreach (var n in track.Items("Variable")) trackVars[n.ArgName(0)] = n.ArgNum(1);
            if (track.Item("FadeIn") is MngNode fi) { fadeIn = fi.ArgNum(0); if (fadeIn == 0) fadeIn = 0.1; }
            if (track.Item("FadeOut") is MngNode fo) fadeOut = fo.ArgNum(0);
            if (track.Item("BeatLength") is MngNode bl && bl.Args.Count > 0) beatLength = bl.Args[0].Const;
            if (fadeIn <= 0) State = 1; else { State = 0; fadeDur = fadeIn; fadeEnd = fadeIn; }   // BeginPlaying at clock 0
            foreach (var n in track.Body ?? new List<MngNode>())
            {
                if (n.Name != "AleotoricLayer" && n.Name != "LoopLayer") continue;
                var l = new Layer { Node = n, Name = n.ArgName(0), Kind = n.Name };
                l.Vars["Volume"] = n.Item("Volume")?.ArgNum(0, 1) ?? 1;
                l.Vars["Interval"] = n.Item("Interval")?.ArgNum(0) ?? 0;
                foreach (var v in n.Items("Variable")) l.Vars[v.ArgName(0)] = v.ArgNum(1);
                layers.Add(l);
            }
        }

        /// <summary>Set a manager variable (the music faculty's mood/threat inputs).</summary>
        public void SetManagerVar(string name, double v) => manager[name] = v;

        double Eval(MngExpr e, Layer? scope)
        {
            switch (e.Op)
            {
                case MngOp.None:
                    if (e.Ref == null) return e.Const;
                    return Lookup(e.Ref, scope);
                case MngOp.Random: { double a = Eval(e.A!, scope), b = Eval(e.B!, scope); return a + (b - a) * rand01(); }
            }
            double x = Eval(e.A!, scope), y = Eval(e.B!, scope);
            switch (e.Op)
            {
                case MngOp.Add: return x + y;
                case MngOp.Subtract: return x - y;
                case MngOp.Multiply: return x * y;
                case MngOp.Divide: return y == 0 ? 0 : x / y;
                case MngOp.Mod: return y == 0 ? 0 : (x / y - Math.Floor(x / y)) * y;
                case MngOp.Div: return y == 0 ? 0 : Math.Floor(x / y);
                case MngOp.SineWave: return y == 0 ? 0 : Math.Sin(2 * Math.PI * x / y);
                case MngOp.CosineWave: return y == 0 ? 0 : Math.Cos(2 * Math.PI * x / y);
                case MngOp.Less: return x < y ? 1 : 0;
                case MngOp.LessEquals: return x <= y ? 1 : 0;
                case MngOp.Greater: return x > y ? 1 : 0;
                case MngOp.GreaterEquals: return x >= y ? 1 : 0;
                case MngOp.Equals: return x == y ? 1 : 0;
            }
            return 0;
        }

        double Lookup(string name, Layer? scope)
        {
            int u = name.IndexOf('_');
            if (u > 0)   // Layer_Variable
            {
                var l = layers.Find(q => q.Name == name.Substring(0, u));
                if (l != null && l.Vars.TryGetValue(name.Substring(u + 1), out double lv)) return lv;
                return 0;
            }
            if (scope != null && scope.Vars.TryGetValue(name, out double v)) return v;
            if (trackVars.TryGetValue(name, out v)) return v;
            return manager.TryGetValue(name, out v) ? v : 0;
        }

        void Assign(string name, double v, Layer? scope)
        {
            if (scope != null && scope.Vars.ContainsKey(name)) scope.Vars[name] = v;
            else if (trackVars.ContainsKey(name)) trackVars[name] = v;
            else if (manager.ContainsKey(name)) manager[name] = v;
            else if (scope != null) scope.Vars[name] = v;
            else trackVars[name] = v;
        }

        void Run(MngNode? action, Layer? scope)
        {
            if (action?.Body == null) return;
            foreach (var c in action.Body) if (c.Assign != null) Assign(c.Name, Eval(c.Assign, scope), scope);
        }

        /// <summary>Track volume scale from the fades (MusicTrack::Update: state 0 rises, state 2 falls, 005317xx).</summary>
        public double FadeScale => State == 0 ? 1 - (fadeEnd - Clock) / fadeDur : State == 2 ? Math.Max(0, (fadeEnd - Clock) / fadeDur) : State == 3 ? 0 : 1;

        /// <summary>The running loop layers, with the layer's volume as it is now.</summary>
        public IEnumerable<(string Layer, string Wave, double Volume, double Pan)> Loops
        {
            get
            {
                if (State == 3) yield break;
                foreach (var l in layers)
                    if (l.Kind == "LoopLayer" && l.Started && l.Node.Item("Wave")?.ArgName(0) is string w)
                        yield return (l.Name, w, l.Vars["Volume"], l.Node.Item("Pan")?.ArgNum(0) ?? 0);
            }
        }

        /// <summary>MusicTrack::BeginFadingOut(now[, time]) 005316f0/00531770; time null = the track's FadeOut.</summary>
        public void BeginFadingOut(double? time = null)
        {
            if (State >= 2) return;
            double t = time ?? fadeOut;
            if (t <= 0) { Stop(); return; }
            fadeEnd = State == 0 ? (1 - (fadeEnd - Clock) / fadeDur) * t + Clock : Clock + t;   // no volume jump when leaving a fade-in
            fadeDur = t; State = 2;
        }

        /// <summary>MusicTrack::StopPlaying: layers drop their queued and controlled sounds, state 3.</summary>
        public void Stop() { queued.Clear(); State = 3; }

        /// <summary>Advance one manager update (0.05 s).</summary>
        public void Update()
        {
            if (State == 3) { Clock += Step; return; }
            if (State == 0 && Clock >= fadeEnd) State = 1;
            else if (State == 2 && Clock >= fadeEnd) { Stop(); Clock += Step; return; }
            Run(track.Item("Update"), null);
            foreach (var l in layers)
            {
                Run(l.Node.Item("Update"), l);
                if (l.Kind == "AleotoricLayer") UpdateAleotoric(l);
                else if (!l.Started) { l.Started = true; Emit(l, l.Node.Item("Wave")?.ArgName(0) ?? "", 1, l.Node.Item("Pan")?.ArgNum(0) ?? 0); }
            }
            Clock += Step;
            for (int i = 0; i < queued.Count;)
                if (queued[i].Time <= Clock + Step) { Plays.Add(queued[i]); queued.RemoveAt(i); } else i++;
        }

        void UpdateAleotoric(Layer l)
        {
            if (l.Next > Clock + Step) return;   // 00528E60: next <= now + 0.05 (005ae73c)
            double advance = Step;
            var voices = new List<MngNode>();
            foreach (var v in l.Node.Items("Voice"))
            {
                bool ok = true;
                foreach (var c in v.Items("Condition"))
                {
                    double x = Eval(c.Args[0], l);
                    if (!(c.ArgNum(1) <= x && x < c.ArgNum(2))) ok = false;
                }
                if (ok) voices.Add(v);
            }
            if (voices.Count > 0)
            {
                var voice = voices[(int)(rand01() * voices.Count)];
                if (voices.Count > 1) while (voice == l.Last) voice = voices[(int)(rand01() * voices.Count)];   // the voice, not its place (+0x84)
                l.Last = voice;
                advance = l.Vars["Interval"];   // read before the voice's action runs
                Run(voice.Item("Update"), l);   // CalculateDetails: action, then Effect/Interval/Volume overrides
                if (voice.Item("Interval") is MngNode vi && vi.Args.Count > 0) advance = Eval(vi.Args[0], l);
                double scale = voice.Item("Volume") is MngNode vv && vv.Args.Count > 0 ? Eval(vv.Args[0], l) : 1;
                Emit(l, voice.Item("Wave")?.ArgName(0) ?? "", scale, 0, voice.Item("Effect"));
            }
            l.Next += advance;
        }

        void Emit(Layer l, string wave, double scale, double pan, MngNode? own = null)
        {
            if (wave == "") return;
            double vol = scale * l.Vars["Volume"];
            var effect = (own ?? l.Node.Item("Effect")) is MngNode en ? file.Effect(en.ArgName(0)) : null;
            if (l.Kind == "LoopLayer") { Plays.Add(new MngPlay(Clock, TrackName, l.Name, wave, vol, pan, loop: true)); return; }
            if (effect == null) { Plays.Add(new MngPlay(Clock, TrackName, l.Name, wave, vol, pan)); return; }
            double t = Clock;
            foreach (var st in effect.Items("Stage"))
            {
                // MusicEffect::Stage::ReadSettings 0052a690: random parts drawn in the order volume, pan, delay.
                // Volume/Pan default 1/0; Delay default 1.0 x beat length (tempo flag set); TempoDelay = value x beat length.
                double sv = StageVal(st, "Volume", 1), sp = StageVal(st, "Pan", 0);
                double delay;
                if (st.Item("Delay") != null) delay = StageVal(st, "Delay", 1);
                else delay = StageVal(st, "TempoDelay", 1) * beatLength;
                var play = new MngPlay(t, TrackName, l.Name, wave, vol * sv, sp);
                if (t <= Clock) Plays.Add(play); else queued.Add(play);
                t += delay;
            }
        }

        /// <summary>Stage value: literal, or Random(a,b) = a + rand * (b - a) (Stage parse: base a, range b-a).</summary>
        double StageVal(MngNode st, string key, double dflt)
        {
            if (!(st.Item(key) is MngNode n) || n.Args.Count == 0) return dflt;
            var e = n.Args[0];
            if (e.Op == MngOp.Random) { double a = e.A!.Const, b = e.B!.Const; return b == a ? a : a + rand01() * (b - a); }
            return e.Const;
        }
    }
}
