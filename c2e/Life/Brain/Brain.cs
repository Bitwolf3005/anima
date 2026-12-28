using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    /// <summary>
    /// The brain faculty: lobes and tracts updated in update-time order, instincts while
    /// dreaming, and the knowledge pass (Brain.obj). <see cref="Update"/> is Brain::Update
    /// @00401F50.
    /// </summary>
    public sealed class Brain : IBrain
    {
        bool IBrain.Active { get => Active; set => Active = value; }

        /// <summary>Brain::ReadFromGenome @00401790 (in <see cref="Genetics.Expression.ReadBrain"/>).</summary>
        public void ReadFromGenome(Genetics.Genome g, EngineState engine) => Genetics.Expression.ReadBrain(this, g, engine);

        /// <summary>Brain::SetNeuronState @004022C0 / Lobe::SetNeuronState @00409210: ignored
        /// unless the lobe and neuron exist, the state is 0-7 and the value is in [-1, 1].</summary>
        public void SetNeuronState(string lobe, int neuron, int state, float v)
        {
            Lobe? l = GetLobe(lobe);
            if (l != null && neuron >= 0 && neuron < l.Neurons.Count && state >= 0 && state < 8
                && v >= -1f && v <= 1f)
                l.Neurons[neuron].States[state] = v;
        }

        public int GetLobeSize(string lobe) => GetLobe(lobe)?.Neurons.Count ?? 0;

        /// <summary>Brain::GetLocusAddress @004021F0: the last lobe with this tissue; locus / 4 is the neuron,
        /// locus % 4 the state.</summary>
        public bool TryGetLocus(int tissue, int locus, out LocusRef target)
        {
            Lobe? lobe = null;
            foreach (var l in Lobes) if (l.Tissue == tissue) lobe = l;
            if (lobe != null)
            {
                int n = locus / 4, v = locus % 4;
                if (n >= 0 && n < lobe.Neurons.Count && v >= 0) { target = new LocusRef(lobe.Neurons[n].States, v); return true; }
            }
            target = default;
            return false;
        }

        public Knowledge GetKnowledge(int drive) =>
            drive >= 0 && drive < KnowledgeList.Count ? KnowledgeList[drive]
                : new Knowledge { AttentionWinner = -1, DecisionWinner = -1, DecisionState = 0f };

        public readonly List<Lobe> Lobes = new List<Lobe>();
        public readonly List<Tract> Tracts = new List<Tract>();
        /// <summary>All lobes and tracts in update order (std::sort by update time, not
        /// stable: the order of equal times is the one the engine's sort produced).</summary>
        public readonly List<BrainComponent> Components = new List<BrainComponent>();
        public readonly List<Instinct> Instincts = new List<Instinct>();
        public readonly List<Knowledge> KnowledgeList = new List<Knowledge>();

        /// <summary>+14: true while dreaming (instincts, then the knowledge pass).</summary>
        public bool ProcessingInstincts;
        /// <summary>+74: the drive the knowledge pass looks at next.</summary>
        public int KnowledgeDrive;
        /// <summary>+2C and +30: the chemicals SetWhetherToProcessInstincts sets ("Brain
        /// Parameters" in Brain.catalogue: 213 and 212).</summary>
        public int ChemAwake = 213, ChemAsleep = 212;
        public bool Active = true;

        float[] _chemicals = new float[256];

        /// <summary>The creature's chemical concentrations (shared with its biochemistry).</summary>
        public float[] Chemicals
        {
            get => _chemicals;
            set
            {
                _chemicals = value;
                foreach (Lobe l in Lobes) l.Chemicals = value;
                foreach (Tract t in Tracts) t.Chemicals = value;
            }
        }

        public void AddLobe(Lobe l) { l.Chemicals = _chemicals; Lobes.Add(l); }
        public void AddTract(Tract t) { t.Chemicals = _chemicals; Tracts.Add(t); }

        /// <summary>GetLobeFromTokenString @004022F0: the lobe whose name matches the first 4
        /// characters; null stands for the static dummy lobe (no neurons, winner 0).</summary>
        public Lobe? GetLobe(string token)
        {
            if (token.Length < 4) return null;
            string t = token.Substring(0, 4);
            foreach (Lobe l in Lobes)
                if (l.Name == t) return l;
            return null;
        }

        /// <summary>Brain::SetInput: lobe inputs accumulate between updates.</summary>
        public void SetInput(string lobe, int neuron, float v) => GetLobe(lobe)?.SetNeuronInput(neuron, v);

        public int GetWinningId(string lobe) => GetLobe(lobe)?.Winner ?? 0;

        /// <summary>Brain::GetNeuronState: 0 for a missing lobe or neuron.</summary>
        public float GetNeuronState(string lobe, int neuron, int state)
        {
            Lobe? l = GetLobe(lobe);
            if (l == null || neuron < 0 || neuron >= l.Neurons.Count || state < 0 || state > 7)
                return 0f;
            return l.Neurons[neuron].States[state];
        }

        /// <summary>Brain::ClearActivity @00401EF0.</summary>
        public void ClearActivity()
        {
            foreach (Lobe l in Lobes)
                foreach (Neuron n in l.Neurons) n.States[0] = 0f;
        }

        /// <summary>Brain::UpdateComponents @00401F20.</summary>
        public void UpdateComponents(EngineState g)
        {
            foreach (BrainComponent c in Components) c.Update(g);
        }

        /// <summary>Brain::Update @00401F50.</summary>
        public void Update(EngineState g)
        {
            if (!ProcessingInstincts)
            {
                UpdateComponents(g);
                return;
            }
            if (Instincts.Count > 0)
            {
                ProcessInstinct(Instincts[Instincts.Count - 1], g);   // always returns true
                Instincts.RemoveAt(Instincts.Count - 1);
                return;
            }
            Lobe? drives = GetLobe("driv");
            int n = drives?.Neurons.Count ?? 0;
            if (KnowledgeDrive < 0 || KnowledgeDrive >= n) return;
            // what would the creature attend to and decide for this drive alone?
            ClearActivity();
            int nouns = GetLobe("noun")?.Neurons.Count ?? 0;
            for (int i = 0; i < nouns; i++) SetInput("noun", i, 0.5f);
            int visn = GetLobe("visn")?.Neurons.Count ?? 0;
            for (int i = 0; i < visn; i++) SetInput("visn", i, 0.1f);
            SetInput("driv", KnowledgeDrive, 1f);
            UpdateComponents(g);
            var k = new Knowledge
            {
                AttentionWinner = GetWinningId("attn"),
                DecisionWinner = GetWinningId("decn"),
            };
            Lobe? decn = GetLobe("decn");
            k.DecisionState = decn != null && k.DecisionWinner >= 0 && k.DecisionWinner < decn.Neurons.Count
                ? decn.Neurons[k.DecisionWinner].States[0] : 0f;
            KnowledgeList[KnowledgeDrive] = k;
            KnowledgeDrive++;
            bool done = KnowledgeDrive == n;
            if (done)
            {
                ProcessingInstincts = false;
                KnowledgeDrive = 0;
            }
            ClearActivity();
            if (done) RestoreDreamOpinions();
        }

        // Quirk.DreamWipesOpinions, fixed. HACK, a stopgap: forf state 0 is saved when the
        // dream starts and put back when it ends. Opinions written during the dream are lost on restore, and the
        // buffer is not saved with the world. The proper fix (the sensory faculty owns opinions and feeds them to
        // forf each tick) waits for a redesign of the creature's layers. Not CE's way (CE copies around every update).
        float[]? _dreamOpinions;

        void SaveDreamOpinions(EngineState g)
        {
            if (!g.Quirks.Fixed(Quirk.DreamWipesOpinions) || _dreamOpinions != null) return;
            Lobe? forf = GetLobe("forf");
            if (forf == null) return;
            _dreamOpinions = new float[forf.Neurons.Count];
            for (int i = 0; i < _dreamOpinions.Length; i++) _dreamOpinions[i] = forf.Neurons[i].States[0];
        }

        void RestoreDreamOpinions()
        {
            if (_dreamOpinions == null) return;
            Lobe? forf = GetLobe("forf");
            if (forf != null)
                for (int i = 0; i < _dreamOpinions.Length && i < forf.Neurons.Count; i++)
                    forf.Neurons[i].States[0] = _dreamOpinions[i];
            _dreamOpinions = null;
        }

        /// <summary>Instinct::Process @00408190. For a "verb" input the engine calls
        /// GetNeuronIdFromScriptOffset but drops the result, so the raw neuron is used.</summary>
        void ProcessInstinct(Instinct inst, EngineState g)
        {
            ClearActivity();
            foreach (var (neuron, token) in inst.Inputs)
            {
                if (token == "noun")
                {
                    SetInput("visn", neuron, 0.1f);
                    SetInput("smel", neuron, 1f);
                }
                if (token == "verb" && g.Quirks.Fixed(Quirk.InstinctVerbRawNeuron))
                    SetInput(token, Genetics.Expression.NeuronOfScriptOffset(neuron), 1f);   // fixed: mapped
                else SetInput(token, neuron, 1f);
            }
            SetInput("verb", inst.Action, 1f);
            UpdateComponents(g);
            if (GetWinningId("decn") == inst.Action)
            {
                SetInput("resp", inst.Drive, (float)(0.5 * inst.Reinforcement));
                UpdateComponents(g);
            }
        }

        /// <summary>Brain::AddInstinct @00401170 (CAOS ADIN; Instinct::Instinct(int,int,float,int,Brain*) @00407B80): at most
        /// 255 instincts; the new one has "noun" neuron <paramref name="noun"/> as its first input, "****" for the other two.</summary>
        public void AddInstinct(int action, int noun, float reinforcement, int drive)
        {
            if (Instincts.Count >= 0xFF) return;
            var inst = new Instinct { Action = action, Drive = drive, Reinforcement = reinforcement };
            inst.Inputs[0] = (noun, "noun");
            inst.Inputs[1] = (0, "****");
            inst.Inputs[2] = (0, "****");
            Instincts.Add(inst);
        }

        /// <summary>Brain::SetWhetherToProcessInstincts @00401E80 (LifeFaculty::SetState
        /// calls it when the creature starts and stops dreaming).</summary>
        public void SetWhetherToProcessInstincts(bool on, EngineState g)
        {
            if (on) SaveDreamOpinions(g);
            ProcessingInstincts = on;
            if (on)
            {
                _chemicals[ChemAsleep] = 1f;
                _chemicals[ChemAwake] = 0f;
                UpdateComponents(g);
                _chemicals[ChemAsleep] = 0f;
                _chemicals[ChemAwake] = 1f;
            }
            else
            {
                _chemicals[ChemAsleep] = 0f;
                _chemicals[ChemAwake] = 0f;
                RestoreDreamOpinions();   // cut short (woken, or DOIN)
            }
        }
    }
}
