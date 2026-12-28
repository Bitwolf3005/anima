using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    /// <summary>A lobe: a grid of neurons that run the same rules (Lobe.obj).</summary>
    public sealed class Lobe : BrainComponent
    {
        public uint Token;
        public string Name = "";
        public int Tissue;
        public int X, Y, Width, Height;
        public byte[] Colour = new byte[3];
        public int Winner;
        /// <summary>The lobe gene's winner-takes-all codon. The engine reads past it; used only
        /// with the WinnerTakesAllCodon quirk fixed (then every neuron but the winner ends the
        /// update with state 0 = 0; our reading of what the codon means).</summary>
        public bool WinnerTakesAll;
        public readonly List<Neuron> Neurons = new List<Neuron>();
        /// <summary>Inputs summed by SetNeuronInput between updates.</summary>
        public float[] Inputs = new float[0];

        /// <summary>The "spare neuron" (+24C): the states array of the last neuron that
        /// registered as spare, or of neuron 0. During an update it starts as a cleared
        /// array on the stack.</summary>
        public float[] Spare = new float[8];

        internal float[] Chemicals = new float[256];

        /// <summary>The cleared stack array DoUpdate starts the spare as; reused.</summary>
        readonly float[] _dummy = new float[8];

        /// <summary>Lobe::DoUpdate @00408B80.</summary>
        public override void Update(EngineState g)
        {
            if (UpdateTime == 0) return;
            float[] dummy = _dummy;
            System.Array.Clear(dummy, 0, 8);
            Winner = 0;
            Spare = dummy;
            float[] inv = g.InvalidVariables;
            for (int i = 0; i < Neurons.Count; i++)
            {
                Neuron n = Neurons[i];
                inv[0] = Inputs[i];
                Inputs[i] = 0f;
                bool won = RunInitEveryUpdate &&
                           InitRule.Run(inv, inv, n.States, Spare, n.Id, n.Id, null, Chemicals, g);
                if (UpdateRule.Run(inv, inv, n.States, Spare, n.Id, n.Id, null, Chemicals, g) || won)
                {
                    Spare = n.States;
                    Winner = i;
                }
            }
            if (ReferenceEquals(Spare, dummy))
            {
                Winner = 0;
                Spare = Neurons[0].States;
            }
            if (WinnerTakesAll && g.Quirks.Fixed(Quirk.WinnerTakesAllCodon))
                for (int i = 0; i < Neurons.Count; i++)
                    if (i != Winner) Neurons[i].States[0] = 0f;
        }

        /// <summary>Lobe::SetNeuronInput @00408D60: inputs accumulate; out of range is
        /// ignored.</summary>
        public void SetNeuronInput(int i, float v)
        {
            if (i >= 0 && i < Neurons.Count)
                Inputs[i] = (float)((double)v + Inputs[i]);
        }

        /// <summary>Lobe::Initialise @00408A90: once; run the init rule on every neuron
        /// unless it runs on every update, in which case clear the states.</summary>
        public void Initialise(EngineState g)
        {
            if (Initialised) return;
            Initialised = true;
            float[] inv = g.InvalidVariables;
            foreach (Neuron n in Neurons)
            {
                if (!RunInitEveryUpdate)
                    InitRule.Run(inv, inv, n.States, inv, n.Id, n.Id, null, Chemicals, g);
                else
                    System.Array.Clear(n.States, 0, 8);
            }
        }

        public int IndexOfSpare()
        {
            for (int i = 0; i < Neurons.Count; i++)
                if (ReferenceEquals(Neurons[i].States, Spare)) return i;
            return -1;
        }
    }
}
