using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>The engine as the CAOS layer sees it: extension members, so the engine declares nothing of
/// CAOS and the CAOS layer can build as its own project.</summary>
public static class CaosOnEngine
{
    extension(Agent a)
    {
        /// <summary>Its CAOS side (<see cref="Agent.Script"/> as CAOS sees it).</summary>
        public ScriptedAgent? Caos { get => a.Script as ScriptedAgent; set => a.Script = value; }
    }

    extension(C2EWorld w)
    {
        /// <summary>The CAOS VM that runs the shipped scripts; setting it plugs CAOS into the engine's seams.</summary>
        public C2ECaos? Caos
        {
            get => (w.Scripting as CaosScripting)?.Host;
            set
            {
                var s = value == null ? null : new CaosScripting(value);
                (w.Scripting, w.Settings) = (s, s);   // the game files stay the engine's
                w.Voices.Kept = value == null ? null : a => value.Of(a).SaveKept;   // a C2E save's kept voice (C2E layer)
            }
        }

        /// <summary>DBG: TACK / PLAY (SetSingleStepAgent @00478EE0); PLAY clears it. Kept by the VM.</summary>
        public ICaosAgent? SingleStepAgent { get => w.Caos!.SingleStepAgent; set => w.Caos!.SingleStepAgent = value; }
    }
}
