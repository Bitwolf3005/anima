using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    /// <summary>What lobes and tracts have in common (BrainComponent).</summary>
    public abstract class BrainComponent
    {
        public int Id;
        public int UpdateTime;              // 0 = never updates
        public bool RunInitEveryUpdate;     // +8
        public bool Initialised;
        public SVRule InitRule = new SVRule(), UpdateRule = new SVRule();

        public abstract void Update(EngineState g);
    }
}
