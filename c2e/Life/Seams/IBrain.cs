using Anima.C2E.Life.Genetics;

namespace Anima.C2E.Life{
    /// <summary>
    /// The brain as the creature and its other faculties see it. The classic
    /// <see cref="Anima.C2E.Life.Brain.Brain"/> is the default; a <see cref="CreatureDesign"/> gives a creature another one.
    /// Tools that need lobes, tracts or instincts (BRN: ops, the brain inspector, saves and save export) use
    /// <see cref="Creature.ClassicBrain"/> and don't work with another brain.
    /// </summary>
    public interface IBrain
    {
        /// <summary>The faculty runs in <see cref="Creature.OwnUpdate"/> (CAOS can switch it off).</summary>
        bool Active { get; set; }
        /// <summary>The creature's chemical concentrations, shared with its biochemistry.</summary>
        float[] Chemicals { get; set; }

        /// <summary>One expression pass of the brain genes for the genome's life stage.</summary>
        void ReadFromGenome(Genome g, EngineState engine);
        /// <summary>One brain step (every fourth world tick).</summary>
        void Update(EngineState engine);

        /// <summary>Add to a neuron's input (inputs accumulate between updates).</summary>
        void SetInput(string lobe, int neuron, float value);
        /// <summary>The lobe's winning neuron (0 for a missing lobe).</summary>
        int GetWinningId(string lobe);
        /// <summary>A neuron state, 0 for a missing lobe, neuron or state.</summary>
        float GetNeuronState(string lobe, int neuron, int state);
        /// <summary>Set a neuron state; ignored unless the lobe and neuron exist, the state is 0-7 and the value in [-1, 1].</summary>
        void SetNeuronState(string lobe, int neuron, int state, float value);
        /// <summary>Neurons in the lobe, 0 for a missing lobe (the sensory faculty sizes its friend-or-foe slots from "forf").</summary>
        int GetLobeSize(string lobe);

        /// <summary>Dreaming on/off: instincts and the knowledge pass.</summary>
        void SetWhetherToProcessInstincts(bool on, EngineState engine);
        /// <summary>A biochemistry locus in the brain (organ 0): tissue picks the lobe, locus the neuron and state.</summary>
        bool TryGetLocus(int tissue, int locus, out LocusRef target);
        /// <summary>What the creature knows about a drive (CAOS speech "what do you know about").</summary>
        Anima.C2E.Life.Brain.Knowledge GetKnowledge(int drive);
    }
}
