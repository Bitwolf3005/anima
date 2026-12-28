using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    /// <summary>A tract: dendrites from a range of one lobe's neurons to a range of
    /// another's (Tract.obj).</summary>
    public sealed class Tract : BrainComponent, IReinforcementTarget
    {
        public string Name = "";
        public Lobe SrcLobe = null!, DstLobe = null!;
        public int SrcMin, SrcMax, SrcDendrites, SrcVar;
        public int DstMin, DstMax, DstDendrites, DstVar;
        public bool Migrates, RandomWiring;
        /// <summary>+9: set by the constructor; only such tracts act on reinforcement
        /// opcodes.</summary>
        public bool Reinforces { get; set; }
        public float StToLtRate { get; set; }
        public ReinforcementDetails Reward { get; } = new ReinforcementDetails();
        public ReinforcementDetails Punish { get; } = new ReinforcementDetails();
        /// <summary>Weak-dendrite list size and the weight it sorts by ("Migration
        /// Parameters" in Brain.catalogue).</summary>
        public int WeakSize, WeakVar;

        public readonly List<Neuron> SrcNeurons = new List<Neuron>();
        public readonly List<Neuron> DstNeurons = new List<Neuron>();
        public readonly List<Dendrite> Dendrites = new List<Dendrite>();
        /// <summary>The weakest dendrites seen since the last migration, weakest first.</summary>
        public readonly List<Dendrite> Weak = new List<Dendrite>();

        internal float[] Chemicals = new float[256];

        /// <summary>Tract::DoUpdate @0040AF90.</summary>
        public override void Update(EngineState g)
        {
            if (UpdateTime == 0) return;
            if (Migrates) Migrate(g);
            foreach (Dendrite d in Dendrites)
            {
                float[] spare = SrcLobe.Spare;
                if (RunInitEveryUpdate)
                    InitRule.Run(d.Src.States, d.Weights, d.Dst.States, spare, d.Src.Id, d.Dst.Id,
                                 this, Chemicals, g);
                UpdateRule.Run(d.Src.States, d.Weights, d.Dst.States, spare, d.Src.Id, d.Dst.Id,
                               this, Chemicals, g);
                RewardAndPunish(d);
                if (Migrates) UpdateWeakList(d);
            }
        }

        /// <summary>Tract::Initialise @0040ACC0.</summary>
        public void Initialise(EngineState g)
        {
            if (Initialised) return;
            Initialised = true;
            float[] inv = g.InvalidVariables;
            foreach (Dendrite d in Dendrites)
            {
                if (!RunInitEveryUpdate)
                    InitRule.Run(inv, d.Weights, inv, inv, d.Src.Id, d.Dst.Id, this, Chemicals, g);
                else
                    System.Array.Clear(d.Weights, 0, 8);
            }
        }

        /// <summary>Tract::ProcessRewardAndPunishment @0040C290: only while the destination
        /// neuron's state 2 is non-zero.</summary>
        void RewardAndPunish(Dendrite d)
        {
            if ((Reward.Enabled || Punish.Enabled) && d.Dst.States[2] != 0f)
            {
                if (Reward.Enabled) Reward.Reinforce(Chemicals[Reward.Chemical], d.Weights);
                if (Punish.Enabled) Punish.Reinforce(Chemicals[Punish.Chemical], d.Weights);
            }
        }

        /// <summary>Tract::UpdateWeakDendritesList @0040B070.</summary>
        void UpdateWeakList(Dendrite d)
        {
            if (WeakSize == 0) return;
            int k = WeakVar;
            if (Weak.Count != WeakSize || d.Weights[k] < Weak[Weak.Count - 1].Weights[k])
            {
                int j = 0;
                for (; j < Weak.Count; j++)
                    if (d.Weights[k] < Weak[j].Weights[k]) break;
                Weak.Insert(j, d);
                if (Weak.Count > WeakSize) Weak.RemoveAt(Weak.Count - 1);
            }
        }

        /// <summary>Tract::MigrateWeakDendrites @0040B1E0.</summary>
        void Migrate(EngineState g)
        {
            if (Weak.Count == 0) return;
            Neuron? best = null;
            double bestV = -1.0;
            foreach (Neuron n in DstNeurons)
            {
                if (bestV < n.States[DstVar]) { bestV = n.States[DstVar]; best = n; }
            }
            if (0.0 < bestV)
            {
                foreach (Neuron n in FindNHighest(Weak.Count, SrcVar))
                    if (0.0 < n.States[SrcVar]) AttemptMigration(best!, n, SrcVar, g);
            }
            Weak.Clear();
        }

        /// <summary>Tract::FindNNeuronsWithHighestGivenState @0040B370.</summary>
        List<Neuron> FindNHighest(int count, int v)
        {
            var res = new List<Neuron>();
            if (count == 0) return res;
            res.Add(SrcNeurons[0]);
            for (int i = 1; i < SrcNeurons.Count; i++)
            {
                Neuron n = SrcNeurons[i];
                if (res.Count != count || res[res.Count - 1].States[v] < n.States[v])
                {
                    int j = 0;
                    for (; j < res.Count; j++)
                        if (res[j].States[v] < n.States[v]) break;
                    res.Insert(j, n);
                    if (res.Count > count) res.RemoveAt(res.Count - 1);
                }
            }
            return res;
        }

        /// <summary>Tract::AttemptMigration @0040B5C0: rewire the first weak dendrite weaker
        /// than the source neuron's state.</summary>
        bool AttemptMigration(Neuron dst, Neuron src, int v, EngineState g)
        {
            foreach (Dendrite d in Dendrites)
                if (d.Src == src && d.Dst == dst) return true;
            for (int j = 0; j < Weak.Count; j++)
            {
                Dendrite d = Weak[j];
                if (d.Weights[WeakVar] < src.States[v])
                {
                    d.Src = src;
                    d.Dst = dst;
                    Weak.RemoveAt(j);
                    if (RunInitEveryUpdate)
                        System.Array.Clear(d.Weights, 0, 8);
                    else
                    {
                        float[] inv = g.InvalidVariables;
                        InitRule.Run(inv, d.Weights, inv, inv, src.Id, dst.Id, this, Chemicals, g);
                    }
                    return true;
                }
            }
            return false;
        }

        public bool DendriteExists(Neuron src, Neuron dst)
        {
            foreach (Dendrite d in Dendrites)
                if (d.Src == src && d.Dst == dst) return true;
            return false;
        }
    }
}
