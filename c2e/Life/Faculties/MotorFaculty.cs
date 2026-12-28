namespace Anima.C2E.Life.Faculties{
    /// <summary>MotorFaculty: attention picks "it", involuntary actions, and the decision
    /// becomes a script (MotorFaculty.obj).</summary>
    public sealed class MotorFaculty : IFaculty
    {
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) => Update(c.Services, c.State, c.Life, c.Sensory, c.Engine);

        /// <summary>Decision neuron to script offset (@0060D608).</summary>
        public static readonly int[] ScriptMappings = { 0, 1, 6, 7, 12, 2, 4, 13, 5, 8, 9, 10, 11, 3 };
        public const int InvoluntaryActions = 8;

        public bool Active = true;
        public int LastAttention = -1;              // +14: attention id last acted on
        public int Decision = -1;                   // +18: running decision (script offset)
        public int Involuntary = -1;                // +1C: running involuntary action
        public int ForcedAttention = -1;            // +20: -1 = the brain decides (CAOS sets it)
        public int ForcedDecision = -1;             // +24
        /// <summary>+28: involuntary actions (sensorimotor receptors 0-7, emitters 14-21).</summary>
        public readonly Locus[] Actions = CreatureState.NewLoci(InvoluntaryActions);
        /// <summary>Updates left before each involuntary action can fire again (LTCY).</summary>
        public readonly byte[] Latency = new byte[InvoluntaryActions];
        /// <summary>The category each of the 20 smells belongs to (AgentManager @0060F74C,
        /// from the catalogue).</summary>
        public int[] SmellCategories = new int[20];

        static bool NeedsAnIt(int decn) =>
            decn == 1 || decn == 2 || decn == 3 || decn == 4 || decn == 5 || decn == 6 || decn == 12 || decn == 13;

        /// <summary>MotorFaculty::Update @00440CA0.</summary>
        public void Update(IFacultyServices s, CreatureState c, LifeFaculty life, SensoryFaculty sensory,
                           EngineState g)
        {
            if (life.State == LifeState.Unconscious || life.State == LifeState.Zombie) return;
            long oldIt = Live(s, c.It);
            int attn = ForcedAttention;
            if (attn < 0) attn = s.GetWinningId("attn");
            long known = attn >= 0 && attn < sensory.Known.Length ? Live(s, sensory.Known[attn]) : 0;
            if (known != oldIt)
            {
                if (!c.Introspective && attn != LastAttention) s.StopAllScripts();
                if (s.GetNeuronState("visn", attn, 0) == 0.0) known = 0;
                c.It = Live(s, known);                           // SetItAgent: assign, then TrackIt
                s.TrackIt();
                if (known == 0) c.Introspective = true;
                LastAttention = attn;
            }
            long it = Live(s, c.It);
            if (s.HighlightAttention && it != 0) s.SetWhetherHighlighted(it, true, 0xFF, 0x28, 0x28);
            if (!s.VmIsRunning()) Involuntary = -1;
            if (Involuntary > -1) return;                        // an involuntary action is running
            int best = -1;
            double bestV = 0.0;
            for (int k = 0; k < InvoluntaryActions; k++)
            {
                if (Latency[k] == 0)
                {
                    int r = g.Next15();
                    double rnd = ((r * 0x10001) >> 15) * (double)Brain.SVRule.RandScale;
                    double v = Actions[k].Value;
                    if (rnd < v && bestV < v) { best = k; bestV = v; }
                }
                else Latency[k]--;
            }
            if (bestV > 0.0 && life.State == LifeState.Alive && best != Involuntary)
            {
                Involuntary = best;
                if (s.ExecuteScriptForClassifier(c.Family, c.Genus, c.Species, best + 0x40) == 0)
                {
                    Decision = -1;
                    c.Introspective = true;
                    return;
                }
                Involuntary = -1;
            }
            if (life.State != LifeState.Alive) return;
            int decn = ForcedDecision;
            if (decn < 0)
            {
                int n = s.GetWinningId("decn");
                decn = n >= 0 && n < ScriptMappings.Length ? ScriptMappings[n] : -1;   // GetScriptOffsetFromNeuronId @00406750
            }
            if (decn != Decision || (it != oldIt && !c.Introspective) || !s.VmIsRunning())
            {
                Decision = decn;
                Involuntary = -1;
                c.Introspective = !NeedsAnIt(decn);       // SetIntrospective @0041B480 (+0x2C), DoesThisScriptRequireAnItObject
                int eventNo = (s.IsCreature(it) ? 0x20 : 0x10) + decn;
                if (it == 0 && !c.Introspective)
                {
                    int smell = -1;
                    for (int k = 0; k < 20; k++)
                        if (SmellCategories[k] == LastAttention) { smell = k; break; }
                    if (smell == -1)
                    {
                        // nothing to do it to
                        s.ResetAnimationString(c);        // ResetAnimationString @0042F650 (one site in DS: 0044104A jumps to it)
                        s.StopAllScripts();
                        return;
                    }
                    // "it" is out of sight: follow the smell
                }
                if (s.ExecuteScriptForClassifier(c.Family, c.Genus, c.Species, eventNo) != 0)
                {
                    // fall back to the agent script
                    if (s.ExecuteScriptForClassifier(c.Family, c.Genus, c.Species, decn + 0x10) != 0)
                    {
                        c.Animation = "";
                        s.StopAllScripts();
                    }
                }
            }
        }

        /// <summary>Copying an AgentHandle: a handle to a killed agent becomes no agent.</summary>
        internal static long Live(IFacultyServices s, long h) => h == 0 || s.IsGarbage(h) ? 0 : h;
    }
}
